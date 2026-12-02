using System.Diagnostics;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;
using static KtcZowiePanel.Core.Engine.DdcCommandScheduler;
using static KtcZowiePanel.Core.Protocol.Ktc25M1VcpMap;

namespace KtcZowiePanel.Core.Engine;

public sealed partial class MonitorController
{
    private sealed class ChangeSet
    {
        internal HashSet<string> Written { get; } = [];
        internal HashSet<string> Cascaded { get; } = [];
        internal bool HadCascade { get; set; }
    }

    public async Task<SetFeatureResult> SetFeatureAsync(string featureKey, object value, CancellationToken ct = default)
    {
        if (!ByKey.TryGetValue(featureKey, out var field) || !field.IsWritable)
            throw new ArgumentException($"不支持写入 {featureKey}。", nameof(featureKey));
        int target = field.Validate(value);
        var result = await _bus.Enqueue(token => SetSingle(field, target, token), ct, coalesce: field.Code).ConfigureAwait(false);
        object requested = field.ToWire(target)!;
        return Equals(result.RequestedValue, requested) ? result :
            result with { Accepted = false, RequestedValue = requested, LockedReason = null, Superseded = true };
    }

    private SetFeatureResult SetSingle(VcpFeatureDescriptor field, int target, CancellationToken ct)
    {
        var changes = new ChangeSet();
        try
        {
            var (actual, reason) = WriteVerified(field, target, changes, true, ct);
            return new SetFeatureResult
            {
                Accepted = actual == target, Key = field.Key, RequestedValue = field.ToWire(target)!,
                ActualValue = field.ToWire(actual)!, LockedReason = reason, Features = CurrentFeatures
            };
        }
        catch (Exception ex) when (IsBusFailure(ex) || ex is OperationCanceledException)
        {
            _telemetry = _telemetry with { SyncState = _monitor.Connected ? "degraded" : "disconnected" };
            Publish("write_verify", changes.Written.Concat(changes.Cascaded).Distinct());
            throw;
        }
    }

    private (int Actual, string? Reason) WriteVerified(VcpFeatureDescriptor field, int target,
        ChangeSet changes, bool publish, CancellationToken ct)
    {
        _ = Device;
        if (field.Code == 0xBF)
        {
            if (!Refresh(ByCode[0xE0], "GET", changes.Written, ct, out int? od) || od != 6)
                throw new IOException("User OD 仅在 Overdrive 为 User (#6) 时可用。");
        }
        // On KTC 25M1, RGB gains (0x16/0x18/0x1A) are only writable when Color Temp (0x14) is User (#5).
        if (field.Code is 0x16 or 0x18 or 0x1A && _known.Contains("colorTemp") && _features.ColorTemp != 5)
        {
            var ctField = ByCode[0x14];
            Send(ctField, 5, () => _transport.Write(Device, ctField.Code, 5), ct);
            WaitSince(_lastWrites[ctField.Code], _timings.VerifyMs, _bus.Shutdown);
            Refresh(ctField, "VERIFY", changes.Written, _bus.Shutdown, out _);
        }
        if (field.Code == 0xE0 && target == 6) _overdriveUserUnsupported = false;
        int actual = 0;
        long writtenAt = 0;
        var transferToken = ct;
        // Input source (0x60) and Overclock (0xE3) trigger link retraining / source switch; never spam-retry them.
        bool singleShot = field.Code is 0x60 or 0xE3;
        int attempts = singleShot ? 1 : 2;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            Send(field, target, () => _transport.Write(Device, field.Code, (uint)target), transferToken, maxAttempts: singleShot ? 1 : 3);
            writtenAt = _lastWrites[field.Code];
            // Once SET succeeds, complete this register's readback even if its caller goes away.
            transferToken = _bus.Shutdown;
            try
            {
                int verifyWait = field.Code == 0xE3 && _timings.VerifyMs > 0 ? Math.Max(_timings.ResetMs, 1500)
                    : attempt == 0 || _timings.VerifyMs <= 0 ? _timings.VerifyMs : _timings.VerifyMs + 100;
                WaitSince(writtenAt, verifyWait, transferToken);
                actual = Read(Device, field.Code, "VERIFY", transferToken, target, maxAttempts: singleShot ? 1 : 3).Current;
            }
            catch (Exception ex) when (IsBusFailure(ex) || ex is OperationCanceledException)
            {
                if (field.Code == 0xBF) _overdriveUserUnsupported = true;
                if (field.Access == VcpAccess.Conditional) Observe(field, null, changes.Written);
                _known.Remove(field.Key);
                _lastObservedAt.Remove(field.Code);
                throw;
            }
            Observe(field, Normalize(field, actual), changes.Written);
            if (actual == target || Normalize(field, actual) == null) break;
        }

        string? reason = null;
        if (actual == target) _telemetry.HardwareLocks.Remove(field.Key);
        else if (Normalize(field, actual) is null)
            reason = "显示器未报告有效输入端口，无法核验切换结果。";
        else
        {
            reason = LockReason(field, actual, target, changes.Written, transferToken);
            _telemetry.HardwareLocks[field.Key] = new()
            {
                Key = field.Key, Reason = reason, DetectedAt = DateTimeOffset.UtcNow
            };
        }
        if (publish) Publish("write_verify", changes.Written);

        var related = CascadeMatrix.Get(field.Code, actual);
        if (related.Count != 0)
        {
            changes.HadCascade = true;
            WaitSince(writtenAt, CascadeDelay(field.Code), transferToken);
            foreach (var other in related)
                if (!Refresh(other, "CASCADE", changes.Cascaded, transferToken, out _) && other.Access != VcpAccess.Conditional)
                    _telemetry = _telemetry with { SyncState = "degraded" };
            if (publish) Publish("cascade", changes.Cascaded);
        }
        return (field.GetValue!(_features) ?? actual, reason);
    }

    private void Send(VcpFeatureDescriptor field, int value, Action write, CancellationToken ct, int maxAttempts = 3)
    {
        _bus.Transfer(() => { write(); return true; }, ct,
            (_, ms, error) => Log(field.Code, "SET", value, null, ms, error),
            maxAttempts, isRead: false, onRetryableFailure: ex => TryReopenHandleInPlace(ex, ct));
        _lastWrites[field.Code] = Stopwatch.GetTimestamp();
    }

    private int CascadeDelay(byte code) => CascadeMatrix.DelayMilliseconds(code) switch
    {
        0 => 0, 600 => _timings.HdrMs, 1000 => _timings.ResetMs, _ => _timings.CascadeMs
    };

    private string LockReason(VcpFeatureDescriptor field, int actual, int target, HashSet<string> changed, CancellationToken ct)
    {
        // Refresh possible blockers: a physical OSD change may precede the next poll.
        foreach (byte code in new byte[] { 0xDC, 0xE1, 0xCF, 0xE9, 0xF3 })
            if (code != field.Code) Refresh(ByCode[code], "GET", changed, ct, out _);
        var context = new List<string>();
        if (_known.Contains("mprt") && _features.Mprt) context.Add("MPRT 已开启");
        if (_known.Contains("hdr") && _features.Hdr != 0) context.Add("HDR 已开启");
        if (_known.Contains("dcr") && _features.Dcr) context.Add("DCR 已开启");
        if (field.Code == 0xE1 && _known.Contains("adaptiveSync") && _features.AdaptiveSync) context.Add("Adaptive Sync 已开启");
        if (_known.Contains("displayMode"))
        {
            var label = ByCode[0xDC].Labels.GetValueOrDefault(_features.DisplayMode);
            context.Add($"预设模式 #{_features.DisplayMode} {label}".TrimEnd());
        }
        string suffix = context.Count == 0 ? "" : $"（{string.Join("，", context)}）";
        return $"固件未接受 {target}，两次写后核验的最终值为 {actual}。当前设置可能限制此项{suffix}。";
    }

    public async Task<RawVcpWriteResult> RawVcpSetAsync(byte vcpCode, uint value, CancellationToken ct = default)
    {
        if (!ByCode.TryGetValue(vcpCode, out var field) || !field.IsWritable)
            return new() { Ok = false, Error = $"VCP 0x{vcpCode:X2} 不在诊断写入白名单。" };
        try
        {
            var result = await SetFeatureAsync(field.Key, value, ct).ConfigureAwait(false);
            return new() { Ok = result.Accepted, ReadbackCurrent = Convert.ToInt32(result.ActualValue), Error = result.LockedReason };
        }
        catch (Exception ex) when (IsBusFailure(ex) || ex is ArgumentException)
        {
            return new() { Ok = false, Error = ex.Message };
        }
    }

    public Task<MonitorFeatures> ResetCurrentModeAsync(CancellationToken ct = default) => Reset(false, ct);

    public Task<MonitorFeatures> FactoryResetAsync(bool confirmed, CancellationToken ct = default) =>
        confirmed ? Reset(true, ct) : Task.FromException<MonitorFeatures>(new ArgumentException("恢复出厂设置需要明确确认。", nameof(confirmed)));

    private Task<MonitorFeatures> Reset(bool factory, CancellationToken ct) => _bus.Enqueue(token =>
    {
        var device = Device;
        var field = ByKey[factory ? "factoryReset" : "resetCurrentMode"];
        Send(field, 1, () =>
        {
            if (factory) _transport.FactoryReset(device, confirmed: true);
            else _transport.ResetCurrentMode(device);
        }, token, maxAttempts: 1);
        _telemetry.HardwareLocks.Clear();
        _known.Clear();
        _lastObservedAt.Clear();
        WaitSince(_lastWrites[field.Code], _timings.ResetMs, _bus.Shutdown);
        FullSync(true, "cascade", _bus.Shutdown);
        return CurrentFeatures;
    }, ct);
}
