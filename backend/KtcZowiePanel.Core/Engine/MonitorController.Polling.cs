using System.Diagnostics;
using KtcZowiePanel.Core.Protocol;
using static KtcZowiePanel.Core.Engine.DdcCommandScheduler;

namespace KtcZowiePanel.Core.Engine;

public sealed partial class MonitorController
{
    internal async Task PollAsync(VcpFeatureDescriptor field, CancellationToken ct, bool slotWatchOnly = false)
    {
        var related = await _bus.Enqueue(token => DetectChange(field, token, slotWatchOnly), ct, lowPriority: true).ConfigureAwait(false);
        if (related.Count == 0) return;

        await Task.Delay(CascadeDelay(field.Code), ct).ConfigureAwait(false);
        var changes = new HashSet<string>();
        // Each background transfer yields the bus to any pending user operation.
        try
        {
            for (int i = 0; i < related.Count; i++)
            {
                var next = related[i];
                bool last = i == related.Count - 1;
                await _bus.Enqueue(token =>
                {
                    if (_device?.HasPhysicalHandle == true) Refresh(next, "CASCADE", changes, token, out _);
                    if (last) { Publish("cascade", changes); changes.Clear(); }
                    return true;
                }, ct, lowPriority: true).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && !_bus.Shutdown.IsCancellationRequested)
        {
            // A pause can interrupt a group after some hardware values have already been observed.
            await _bus.Enqueue(_ =>
            {
                if (changes.Count > 0) Publish("cascade", changes);
                return true;
            }, CancellationToken.None, lowPriority: true).ConfigureAwait(false);
            throw;
        }
    }

    private IReadOnlyList<VcpFeatureDescriptor> DetectChange(VcpFeatureDescriptor field, CancellationToken ct, bool slotWatchOnly = false)
    {
        if (_device == null || !_monitor.DdcAvailable || _pollFailures >= 3 || _needsRediscovery)
        {
            int baseGap = slotWatchOnly ? _timings.IdleReconnectMs : _timings.ReconnectMs;
            int waitMs = _needsRediscovery ? 0 : Math.Max(baseGap, _reconnectBackoffMs);
            if (Stopwatch.GetElapsedTime(_lastDiscovery).TotalMilliseconds >= waitMs)
            {
                if (slotWatchOnly) LightRediscover(ct, _timings.IdleReconnectMs);
                else if (LightRediscover(ct, _timings.ReconnectMs, publishOnSuccess: false)) FullSync(false, "manual_sync", ct);
            }
            return [];
        }
        // Do not continuously poll vendor-private registers on non-KTC displays.
        if (!_monitor.IsKtc25M1) return [];
        // Windows can change refresh rate or HDR without changing a single VCP register.
        // Skip DisplayConfig re-enumeration during background/in-game slot watch to keep DP AUX minimal.
        if (!slotWatchOnly && Stopwatch.GetElapsedTime(_lastDiscovery).TotalMilliseconds >= _timings.ReconnectMs)
        {
            _lastDiscovery = Stopwatch.GetTimestamp();
            var info = _display.GetDisplayInfo(_device);
            if (!info.Connected || info.Id != _monitor.Id)
            {
                FullSync(true, "manual_sync", ct);
                return [];
            }
            var updated = info with
            {
                DdcAvailable = _monitor.DdcAvailable, CapabilitiesRaw = _monitor.CapabilitiesRaw,
                UsageHours = _monitor.UsageHours, IsKtc25M1 = _monitor.IsKtc25M1,
                ModelName = _monitor.ModelName, DisplayTitle = _monitor.DisplayTitle, Manufacturer = _monitor.Manufacturer
            };
            if (updated != _monitor) { _monitor = updated; Publish(); }
        }
        if (_lastWrites.TryGetValue(field.Code, out var written) &&
            Stopwatch.GetElapsedTime(written).TotalMilliseconds < _timings.GraceMs) return [];

        bool known = _known.Contains(field.Key);
        int? before = field.GetValue!(_features);
        var changed = new HashSet<string>();
        if (!Refresh(field, "OSD_POLL", changed, ct, out var now, maxAttempts: slotWatchOnly ? 1 : 3))
        {
            if (field.Access != VcpAccess.Conditional)
            {
                _pollFailures++;
                _telemetry = _telemetry with { SyncState = "degraded" };
            }
            Publish(changed.Count > 0 ? "cascade" : null, changed);
            return [];
        }
        if (field.Access != VcpAccess.Conditional) _pollFailures = 0;
        if (!known || before == now || !field.IsWritable)
        {
            if (changed.Count > 0 || before != now) Publish("cascade", changed);
            return [];
        }
        // Debounce 0xDC external changes with a second read 250ms later in both active and idle modes
        // so a single transient glitch never triggers a full profile write.
        if (field.Code == 0xDC && _timings.VerifyMs > 0)
        {
            WaitSince(Stopwatch.GetTimestamp(), 250, ct);
            if (!Refresh(field, "OSD_POLL", changed, ct, out var confirmed, maxAttempts: 1) || confirmed != now)
                return [];
        }
        var related = now.HasValue ? CascadeMatrix.Get(field.Code, now.Value) : [];
        // When physical OSD switches 0xDC (Player 1/2/3), firmware resets dependent registers in RAM.
        // Invalidate their cached _known state immediately so a follow-up ApplyToCurrentMode writes every changed value.
        if (field.Code == 0xDC)
        {
            foreach (var dep in related)
                if (dep.Code != 0xDC) { _known.Remove(dep.Key); _lastObservedAt.Remove(dep.Code); }
            _known.Remove("aspectRatio");
            _lastObservedAt.Remove(0xDB);
        }
        _telemetry = _telemetry with
        {
            LastExternalOsdChangeAt = DateTimeOffset.UtcNow,
            LastExternalChangedKeys = changed.ToArray()
        };
        Publish("osd_external", changed);
        if (slotWatchOnly) return [];
        if (field.Code == 0xDC && now.HasValue && ShouldSuppressModeCascade?.Invoke(now.Value) == true)
            return [];
        return related;
    }
}
