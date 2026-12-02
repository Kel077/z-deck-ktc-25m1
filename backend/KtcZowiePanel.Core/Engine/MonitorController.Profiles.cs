using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;
using static KtcZowiePanel.Core.Engine.DdcCommandScheduler;
using static KtcZowiePanel.Core.Protocol.Ktc25M1VcpMap;

namespace KtcZowiePanel.Core.Engine;

public sealed partial class MonitorController
{
    private readonly record struct Setting(VcpFeatureDescriptor Field, int? Value);

    public Task<ApplySnapshotResult> ApplySnapshotAsync(ProfileSnapshot snapshot, string source = "profile_apply", CancellationToken ct = default) =>
        ApplySnapshotAsync(snapshot, source, expectedDisplayMode: null, ct);

    public Task<ApplySnapshotResult> ApplySnapshotAsync(ProfileSnapshot snapshot, string source, int? expectedDisplayMode, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var settings = SnapshotSettings(snapshot); // Validate the entire profile before enqueueing any write.
        List<Setting> plan = [.. settings];
        if (snapshot.AdaptiveSync == true || snapshot.Mprt == true)
        {
            bool enableVrr = snapshot.AdaptiveSync == true;
            plan.RemoveAll(s => s.Field.Code is 0xCF or 0xE1);
            int index = plan.Count > 0 && plan[0].Field.Code == 0xDC ? 1 : 0;
            plan.InsertRange(index, [
                new(ByKey[enableVrr ? "mprt" : "adaptiveSync"], 0),
                new(ByKey[enableVrr ? "adaptiveSync" : "mprt"], 1)
            ]);
        }
        string eventSource = source is "manual_sync" or "write_verify" or "cascade" or "osd_external" ? source : "profile_apply";
        return _bus.Enqueue(token => Apply(plan, settings, eventSource, expectedDisplayMode, token), ct);
    }

    private static List<Setting> SnapshotSettings(ProfileSnapshot s)
    {
        List<Setting> settings = [];
        void Add(string key, object? value)
        {
            if (value == null) return;
            var field = ByKey[key];
            settings.Add(new(field, field.Validate(value)));
        }

        Add("displayMode", s.DisplayMode);
        Add("mprt", s.Mprt);
        Add("adaptiveSync", s.AdaptiveSync);
        Add("dcr", s.Dcr);
        Add("colorSpace", s.ColorSpace);
        Add("colorTemp", s.ColorTemp);
        Add("colorTempRed", s.ColorTempRed);
        Add("colorTempGreen", s.ColorTempGreen);
        Add("colorTempBlue", s.ColorTempBlue);
        Add("gamma", s.Gamma);
        Add("blueLightFilter", s.BlueLightFilter);
        Add("brightness", s.Brightness);
        Add("contrast", s.Contrast);
        Add("blackEqualizer", s.BlackEqualizer);
        Add("sharpness", s.Sharpness);
        Add("overdrive", s.Overdrive);
        if (s.HasOverdriveUser)
        {
            if (s.OverdriveUser.HasValue) Add("overdriveUser", s.OverdriveUser.Value);
            else settings.Add(new(ByKey["overdriveUser"], null));
        }
        Add("sixAxisHue.red", s.SixAxisHue?.Red);
        Add("sixAxisHue.yellow", s.SixAxisHue?.Yellow);
        Add("sixAxisHue.green", s.SixAxisHue?.Green);
        Add("sixAxisHue.cyan", s.SixAxisHue?.Cyan);
        Add("sixAxisHue.blue", s.SixAxisHue?.Blue);
        Add("sixAxisHue.magenta", s.SixAxisHue?.Magenta);
        Add("sixAxisSaturation.red", s.SixAxisSaturation?.Red);
        Add("sixAxisSaturation.yellow", s.SixAxisSaturation?.Yellow);
        Add("sixAxisSaturation.green", s.SixAxisSaturation?.Green);
        Add("sixAxisSaturation.cyan", s.SixAxisSaturation?.Cyan);
        Add("sixAxisSaturation.blue", s.SixAxisSaturation?.Blue);
        Add("sixAxisSaturation.magenta", s.SixAxisSaturation?.Magenta);
        Add("aspectRatio", s.AspectRatio);
        return settings;
    }

    private ApplySnapshotResult Apply(IReadOnlyList<Setting> plan, IReadOnlyList<Setting> requested, string source, int? expectedDisplayMode, CancellationToken ct)
    {
        var device = Device;
        var changes = new ChangeSet();
        var mismatches = new List<ProfileMismatch>();
        var writtenCodes = new HashSet<byte>();
        bool wroteAny = false;
        bool hadCascadeMaster = false;
        long lastWriteAt = 0;
        bool ModeStillMatches(CancellationToken token)
        {
            if (!expectedDisplayMode.HasValue) return true;
            return Refresh(ByCode[0xDC], "GET", changes.Written, token, out var dcNow, maxAttempts: 1) && dcNow == expectedDisplayMode.Value;
        }
        try
        {
            if (!ModeStillMatches(ct)) throw new OperationCanceledException("物理模式已切换，中止旧槽位写入。");
            int writesSinceModeCheck = 0;
            foreach (var (field, value) in plan)
            {
                ct.ThrowIfCancellationRequested();
                if (!value.HasValue) continue;
                if (expectedDisplayMode.HasValue && writesSinceModeCheck >= 4)
                {
                    if (!ModeStillMatches(ct)) throw new OperationCanceledException("物理模式已切换，中止旧槽位写入。");
                    writesSinceModeCheck = 0;
                }
                if (field.Code == 0xBF)
                {
                    if (!_known.Contains("overdrive") || _features.Overdrive != 6)
                    {
                        if (!Refresh(ByCode[0xE0], "GET", changes.Written, ct, out int? od) || od != 6)
                            continue;
                    }
                    if (_overdriveUserUnsupported) continue;
                }
                if (value == 1 && field.Code is 0xCF or 0xE1)
                {
                    var opposite = ByCode[field.Code == 0xCF ? (byte)0xE1 : (byte)0xCF];
                    if (!Refresh(opposite, "GET", changes.Written, ct, out var enabled) || enabled != 0)
                        continue;
                }
                // Check live value after a mode/master switch, or when cache is missing/stale (>10s on real hardware).
                int? current;
                if (hadCascadeMaster || !_known.Contains(field.Key) || !IsFreshCache(field.Code) || field.Code is 0xDC or 0xE1 or 0xCF)
                {
                    if (Refresh(field, "GET", changes.Written, ct, out current) && current == value) continue;
                }
                else
                {
                    current = field.GetValue!(_features);
                    if (current == value) continue;
                }
                try
                {
                    if (field.Code == 0xE0 && value.Value == 6) _overdriveUserUnsupported = false;
                    Send(field, value.Value, () => _transport.Write(device, field.Code, (uint)value.Value), ct);
                    wroteAny = true;
                    writesSinceModeCheck++;
                    writtenCodes.Add(field.Code);
                    lastWriteAt = _lastWrites[field.Code];
                    Observe(field, Normalize(field, value.Value), changes.Written);

                    // Let firmware settle only after master registers instead of running full 25-register cascades mid-batch.
                    var related = CascadeMatrix.Get(field.Code, value.Value);
                    if (related.Count != 0)
                    {
                        hadCascadeMaster = true;
                        changes.HadCascade = true;
                        int settleMs = field.Code == 0xDC ? _timings.CascadeMs
                            : field.Code is 0xE1 or 0xCF ? Math.Min(_timings.CascadeMs, 260)
                            : field.Code is 0x14 or 0xF1 ? Math.Min(_timings.CascadeMs, 220)
                            : _timings.VerifyMs;
                        if (settleMs > 0) WaitSince(lastWriteAt, settleMs, _bus.Shutdown);
                        // For single-register safety gates (MPRT/VRR disable before opposite enable), verify immediately.
                        if (field.Code is 0xE1 or 0xCF)
                            Refresh(field, "VERIFY", changes.Written, _bus.Shutdown, out _);
                    }
                    else if (field.Code is 0x16 or 0x18 or 0x1A or 0x72 or (>= 0x59 and <= 0x5E) or (>= 0x9B and <= 0xA0))
                    {
                        // KTC 25M1 MStar MCU needs ~95ms between consecutive RGB/Gamma/Six-Axis LUT writes.
                        int lutGap = Math.Min(_timings.VerifyMs, 95);
                        if (lutGap > 0) WaitSince(lastWriteAt, lutGap, _bus.Shutdown);
                    }
                }
                catch (Exception ex) when (IsBusFailure(ex))
                {
                    if (field.Code == 0xBF) _overdriveUserUnsupported = true;
                    else _telemetry = _telemetry with { SyncState = "degraded" };
                }
            }
            if (wroteAny) WaitSince(lastWriteAt, _timings.VerifyMs, ct);
            if (!ModeStillMatches(ct)) throw new OperationCanceledException("物理模式已切换，跳过旧槽位核验。");
            CompareFinalState(ct, allowRetry: true);
        }
        catch (OperationCanceledException) when (!_bus.Shutdown.IsCancellationRequested)
        {
            // A partially applied hardware transaction cannot be rolled back blindly; reconcile read-only if still on same slot.
            if (!expectedDisplayMode.HasValue) CompareFinalState(_bus.Shutdown, allowRetry: false);
            throw;
        }
        finally
        {
            if (changes.HadCascade) Publish("cascade", changes.Cascaded);
            Publish(source, changes.Written.Concat(changes.Cascaded).Distinct());
        }
        return new(mismatches, CurrentFeatures);

        void CompareFinalState(CancellationToken token, bool allowRetry)
        {
            // Later controls can change earlier ones; compare all fields after the last write.
            foreach (var (field, expected) in requested)
            {
                if (field.Code == 0xBF && (_overdriveUserUnsupported || _features.Overdrive != 6))
                {
                    Observe(field, null, changes.Written);
                    if (expected != null) mismatches.Add(new(field.Key, field.ToWire(expected), null));
                    continue;
                }
                bool readable = Refresh(field, "VERIFY", changes.Written, token, out var actual);
                // On real DDC/CI hardware (VerifyMs > 0), MStar MCU can occasionally drop one packet during a burst.
                // Retry once before declaring a hardware lock, while strictly preserving MPRT/VRR mutual exclusion.
                if (allowRetry && _timings.VerifyMs > 0 && expected.HasValue && (!readable || actual != expected)
                    && writtenCodes.Contains(field.Code) && !token.IsCancellationRequested)
                {
                    bool safeToRetry = true;
                    if (expected.Value == 1 && field.Code is 0xCF or 0xE1)
                    {
                        var opposite = ByCode[field.Code == 0xCF ? (byte)0xE1 : (byte)0xCF];
                        safeToRetry = Refresh(opposite, "GET", changes.Written, token, out var oppVal, maxAttempts: 1) && oppVal == 0;
                    }
                    if (safeToRetry)
                    {
                        try
                        {
                            Send(field, expected.Value, () => _transport.Write(device, field.Code, (uint)expected.Value), token);
                            WaitSince(_lastWrites[field.Code], _timings.VerifyMs, token);
                            readable = Refresh(field, "VERIFY", changes.Written, token, out actual);
                        }
                        catch (Exception ex) when (IsBusFailure(ex)) { }
                    }
                }
                if (!readable && field.Access != VcpAccess.Conditional) _telemetry = _telemetry with { SyncState = "degraded" };
                if (readable && actual == expected)
                {
                    _telemetry.HardwareLocks.Remove(field.Key);
                    continue;
                }
                if (readable && expected.HasValue && actual.HasValue && actual != expected)
                {
                    _telemetry.HardwareLocks[field.Key] = new()
                    {
                        Key = field.Key,
                        Reason = $"固件未接受 {expected.Value}，核验值为 {actual.Value}（可能受当前模式或功能互斥限制）。",
                        DetectedAt = DateTimeOffset.UtcNow
                    };
                }
                if (!readable || actual != expected)
                    mismatches.Add(new(field.Key, field.ToWire(expected), field.ToWire(actual)));
            }
        }
    }

    public Task<MonitorFeatures> SetColorVibranceAsync(int level, CancellationToken ct = default)
    {
        if (level is < 0 or > 20) throw new ArgumentOutOfRangeException(nameof(level));
        return SetAxes(Saturation, level * 5, ct);
    }

    public Task<MonitorFeatures> ResetSixAxisAsync(string target, CancellationToken ct = default) =>
        SetAxes(target switch
        {
            "hue" => Hue, "saturation" => Saturation, "both" => Hue.Concat(Saturation),
            _ => throw new ArgumentException("target 应为 hue、saturation 或 both。", nameof(target))
        }, 50, ct);

    private Task<MonitorFeatures> SetAxes(IEnumerable<VcpFeatureDescriptor> axes, int value, CancellationToken ct)
    {
        var settings = axes.Select(axis => new Setting(axis, value)).ToArray();
        return _bus.Enqueue(token => Apply(settings, settings, "write_verify", null, token).Features, ct);
    }
}
