using System.Diagnostics;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;
using KtcZowiePanel.Core.Transport;
using static KtcZowiePanel.Core.Engine.DdcCommandScheduler;

namespace KtcZowiePanel.Core.Engine;

public sealed partial class MonitorController : IMonitorController
{
    private sealed record View(MonitorIdentity Monitor, MonitorFeatures Features, SyncTelemetry Telemetry);
    private readonly IDdcTransport _transport;
    private readonly IDisplayInfoProvider _display;
    private readonly DdcTimings _timings;
    private readonly DdcCommandScheduler _bus;
    private readonly OsdSyncService _poll;
    private readonly object _logGate = new(), _lifetimeGate = new();
    private readonly Queue<BusLogEntry> _logs = new(300);
    private long _logId;
    private double _latencySum;
    private Task? _disposeTask;

    // Only the bus thread mutates working state. Readers see a complete published snapshot.
    private DdcMonitor? _device;
    private MonitorIdentity _monitor = new();
    private MonitorFeatures _features = new();
    private SyncTelemetry _telemetry = new();
    private readonly HashSet<string> _known = [];
    private readonly Dictionary<byte, long> _lastWrites = [];
    private readonly Dictionary<byte, long> _lastObservedAt = [];
    private volatile View _view = new(new(), new(), new());
    private int _pollFailures;
    private long _lastDiscovery;
    private int _reconnectBackoffMs;
    private bool _overdriveUserUnsupported;
    private bool _capabilitiesAttempted;
    private volatile bool _needsRediscovery;
    private long _idleInvalidatedAt;
    private readonly Dictionary<string, string> _cachedCapabilities = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>When false, Discover skips segmented MCCS Capabilities AUX reads unless explicitly requested via ReadCapabilitiesAsync.</summary>
    public bool AutoReadCapabilities { get; set; } = true;

    /// <summary>When false, FullSync skips redundant telemetry registers already provided by DisplayConfig (0x22/0x32/0xBD/0xAE/0x7C/0xD6).</summary>
    public bool IncludeRedundantTelemetryInSync { get; set; } = true;

    /// <summary>Optional host hook returning true when an external 0xDC switch will be immediately taken over by a software profile sync.</summary>
    public Func<int, bool>? ShouldSuppressModeCascade { get; set; }

    public static MonitorController CreateDefault() => new(new Win32DdcTransport(), new WindowsDisplayInfoProvider());

    public static MonitorController CreateInteractiveDefault() => new(
        new Win32DdcTransport(),
        new WindowsDisplayInfoProvider(),
        new DdcTimings(ActiveMs: 400));

    public MonitorController(IDdcTransport transport, IDisplayInfoProvider displayInfoProvider)
        : this(transport, displayInfoProvider, new DdcTimings()) { }

    internal MonitorController(IDdcTransport transport, IDisplayInfoProvider displayInfoProvider, DdcTimings timings)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _display = displayInfoProvider ?? throw new ArgumentNullException(nameof(displayInfoProvider));
        _timings = timings;
        _bus = new(timings);
        _poll = new(this, timings);
    }

    public MonitorIdentity CurrentMonitor => _view.Monitor with { };
    public MonitorFeatures CurrentFeatures => _view.Features.DeepClone();
    public SyncTelemetry CurrentTelemetry => CopyTelemetry(_view.Telemetry);
    public event EventHandler<MonitorStateChangedEventArgs>? StateChanged;
    public event EventHandler<MonitorConnectionChangedEventArgs>? ConnectionChanged;
    public event EventHandler<BusLogEntry>? BusLogAdded;

    private SyncTelemetry CopyTelemetry(SyncTelemetry value)
    {
        double average;
        lock (_logGate) average = _logs.Count == 0 ? 0 : Math.Round(_latencySum / _logs.Count, 1);
        return value with
        {
            HardwareLocks = new(value.HardwareLocks),
            LastExternalChangedKeys = [.. value.LastExternalChangedKeys],
            QueueDepth = _bus.QueueDepth, PollingMode = _poll.Mode, AvgBusLatencyMs = average
        };
    }

    public IReadOnlyList<BusLogEntry> GetRecentLogs(int maxCount = 200)
    {
        lock (_logGate) return _logs.TakeLast(Math.Clamp(maxCount, 0, 300)).ToArray();
    }

    private void Log(byte code, string op, int? requested, VcpReading? reading, double ms, Exception? error)
    {
        bool mismatch = op == "VERIFY" && requested.HasValue && reading.HasValue && requested != reading.Value.Current;
        var entry = new BusLogEntry
        {
            Id = ++_logId, Timestamp = DateTimeOffset.UtcNow, Op = op, VcpHex = $"0x{code:X2}",
            FeatureKey = Ktc25M1VcpMap.ByCode.GetValueOrDefault(code)?.Key ?? $"0x{code:X2}",
            RequestedValue = requested, ActualValue = reading?.Current, MaxValue = reading?.Max,
            LatencyMs = Math.Round(ms, 1), Ok = error == null && !mismatch, Note = error?.Message ?? (mismatch ? "回读与目标值不同" : null)
        };
        lock (_logGate)
        {
            if (_logs.Count == 300) _latencySum -= _logs.Dequeue().LatencyMs;
            _logs.Enqueue(entry);
            _latencySum += ms;
        }
        Raise(BusLogAdded, entry);
    }

    private void Raise<T>(EventHandler<T>? handlers, T args)
    {
        if (handlers == null) return;
        foreach (EventHandler<T> handler in handlers.GetInvocationList())
        {
            try { handler(this, args); }
            catch (Exception ex) { Trace.TraceError("DDC event subscriber: {0}", ex); }
        }
    }

    private void Publish(string? source = null, IEnumerable<string>? changes = null)
    {
        var previous = _view;
        _view = new(_monitor with { }, _features.DeepClone(), CopyTelemetry(_telemetry));
        if (previous.Monitor != _monitor || (previous.Telemetry.SyncState != _telemetry.SyncState &&
            _telemetry.SyncState is "degraded" or "disconnected"))
            Raise(ConnectionChanged, new MonitorConnectionChangedEventArgs(CurrentMonitor, CurrentTelemetry));
        if (source != null)
            Raise(StateChanged, new MonitorStateChangedEventArgs(source, changes?.ToArray() ?? [], CurrentFeatures, CurrentTelemetry));
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        try { await SyncAllAsync(ct: ct).ConfigureAwait(false); }
        finally { _poll.Start(); }
    }

    public void SetPollingMode(string mode)
    {
        string prev = _poll.Mode;
        _poll.SetMode(mode);
        if (mode == "idle" && prev != "idle")
            Interlocked.Exchange(ref _idleInvalidatedAt, Stopwatch.GetTimestamp());
    }

    public void RequestRediscover() => _needsRediscovery = true;

    public void InvalidateFreshCache() =>
        Interlocked.Exchange(ref _idleInvalidatedAt, Stopwatch.GetTimestamp());

    public Task<MonitorTimingReport?> GetTimingReportAsync(CancellationToken ct = default) =>
        _bus.Enqueue(token =>
        {
            if (_device is not { HasPhysicalHandle: true }) return (MonitorTimingReport?)null;
            try
            {
                return _bus.Transfer(() => _transport.GetTimingReport(Device), token, maxAttempts: 1, isRead: true,
                    onRetryableFailure: ex => TryReopenHandleInPlace(ex, token));
            }
            catch (Exception ex) when (IsBusFailure(ex)) { return null; }
        }, ct);

    public Task<MonitorIdentity> RefreshDisplayInfoAsync(CancellationToken ct = default) =>
        _bus.Enqueue(_ =>
        {
            if (_device == null) return CurrentMonitor;
            var info = _display.GetDisplayInfo(_device);
            var updated = info with
            {
                DdcAvailable = _monitor.DdcAvailable,
                CapabilitiesRaw = _monitor.CapabilitiesRaw,
                UsageHours = _monitor.UsageHours,
                IsKtc25M1 = _monitor.IsKtc25M1,
                ModelName = _monitor.ModelName,
                DisplayTitle = _monitor.DisplayTitle,
                Manufacturer = _monitor.Manufacturer
            };
            if (updated != _monitor)
            {
                _monitor = updated;
                Publish();
            }
            return CurrentMonitor;
        }, ct);

    public void SeedCachedCapabilities(string monitorId, string? capabilitiesRaw)
    {
        if (string.IsNullOrWhiteSpace(monitorId) || string.IsNullOrWhiteSpace(capabilitiesRaw)) return;
        lock (_logGate) _cachedCapabilities[monitorId] = capabilitiesRaw;
    }

    public Task<string?> ReadCapabilitiesAsync(CancellationToken ct = default) =>
        _bus.Enqueue(token =>
        {
            var device = Device;
            _capabilitiesAttempted = true;
            uint length = _bus.Transfer(() => _transport.GetCapabilitiesLength(device), token, maxAttempts: 1, isRead: true);
            string raw = _bus.Transfer(() => _transport.ReadCapabilities(device, length), token, maxAttempts: 1, isRead: true);
            _monitor = _monitor with { CapabilitiesRaw = raw };
            if (!string.IsNullOrWhiteSpace(_monitor.Id))
            {
                lock (_logGate) _cachedCapabilities[_monitor.Id] = raw;
            }
            Publish();
            return (string?)raw;
        }, ct);

    private static bool IsHandleInvalidatedError(Exception ex) =>
        ex is System.ComponentModel.Win32Exception w32 &&
        w32.NativeErrorCode is 6 or unchecked((int)0xC0262583) or unchecked((int)0xC0262582);

    private void TryReopenHandleInPlace(Exception ex, CancellationToken ct)
    {
        if (!IsHandleInvalidatedError(ex) || ct.IsCancellationRequested) return;
        try { Discover(force: false, ct, allowCapabilities: false); }
        catch { /* Let the caller's normal retry/failure handling report the transport error. */ }
    }

    private void InvalidateNonModeFreshness()
    {
        foreach (byte code in _lastObservedAt.Keys.Where(c => c != 0xDC).ToArray())
            _lastObservedAt.Remove(code);
    }

    private bool IsFreshCache(byte code)
    {
        if (!_lastObservedAt.TryGetValue(code, out var ts)) return false;
        if (code != 0xDC && ts <= Interlocked.Read(ref _idleInvalidatedAt)) return false;
        return _timings.VerifyMs <= 0 || Stopwatch.GetElapsedTime(ts).TotalSeconds < 25;
    }

    public Task<(MonitorIdentity Monitor, MonitorFeatures Features, SyncTelemetry Telemetry)> SyncAllAsync(
        bool force = false, CancellationToken ct = default) =>
        _bus.Enqueue(token =>
        {
            FullSync(force, "manual_sync", token);
            return (CurrentMonitor, CurrentFeatures, CurrentTelemetry);
        }, ct);

    private RawVcpReadResult Read(DdcMonitor device, byte code, string op, CancellationToken ct, int? expected = null, int maxAttempts = 3)
    {
        double latency = 0;
        var currentDevice = device;
        var reading = _bus.Transfer(() => _transport.Read(ReferenceEquals(currentDevice, _device) ? Device : currentDevice, code), ct, (v, ms, error) =>
        {
            latency = ms;
            Log(code, op, expected, error == null ? v : null, ms, error);
        }, maxAttempts, isRead: true, onRetryableFailure: ex =>
        {
            if (ReferenceEquals(currentDevice, _device))
            {
                TryReopenHandleInPlace(ex, ct);
                if (_device != null) currentDevice = _device;
            }
        });
        return new(code, reading.Current, reading.Max, reading.Type, latency);
    }

    public Task<RawVcpReadResult> RawVcpGetAsync(byte vcpCode, CancellationToken ct = default) =>
        _bus.Enqueue(token => Read(Device, vcpCode, "GET", token), ct);

    private DdcMonitor Device => _device is { HasPhysicalHandle: true } device
        ? device : throw new IOException("未连接可通过 DDC/CI 访问的显示器。");

    private void Discover(bool force, CancellationToken ct, bool allowCapabilities = true)
    {
        _lastDiscovery = Stopwatch.GetTimestamp();
        _needsRediscovery = false;
        // Enumeration replaces the native handle groups even if a later probe is cancelled.
        _device = null;
        var devices = _transport.EnumerateMonitors()
            .Select(d => (Device: d, Info: _display.GetDisplayInfo(d)))
            .OrderByDescending(d => d.Info.IsKtc25M1).ThenByDescending(d => d.Device.HasPhysicalHandle).ToArray();
        var selected = devices.FirstOrDefault();
        if (selected.Device != null && (!selected.Info.IsKtc25M1 || !selected.Device.HasPhysicalHandle))
        {
            foreach (var candidate in devices.Where(d => d.Device.HasPhysicalHandle))
            {
                try
                {
                    var id = Read(candidate.Device, 0xBD, "GET", ct, maxAttempts: 1);
                    if (id.Current != Ktc25M1VcpMap.DeviceIdCurrent || id.Max != Ktc25M1VcpMap.DeviceIdMaximum) continue;
                    selected = (candidate.Device, candidate.Info with
                    {
                        IsKtc25M1 = true, ModelName = "25M1", Manufacturer = "SKG", DisplayTitle = "KTC 25M1 (400Hz Fast-TN)"
                    });
                    break;
                }
                catch (Exception ex) when (IsBusFailure(ex)) { /* Try the next physical monitor. */ }
            }
        }

        _device = selected.Device;
        var identity = selected.Info is { } info ? info with { } : new MonitorIdentity();
        if (_monitor.Id != identity.Id)
        {
            _known.Clear();
            _lastWrites.Clear();
            _lastObservedAt.Clear();
            _overdriveUserUnsupported = false;
            _capabilitiesAttempted = false;
            _features = new();
            _telemetry = new();
            lock (_logGate)
            {
                if (_cachedCapabilities.TryGetValue(identity.Id, out var cached))
                    identity.CapabilitiesRaw = cached;
            }
        }
        else
        {
            if (force) _overdriveUserUnsupported = false;
            identity.UsageHours = _monitor.UsageHours;
            // Never re-issue MCCS CapabilitiesRequest on the same monitor; repeated segmented AUX reads can blank MStar 400Hz panels.
            identity.CapabilitiesRaw = _monitor.CapabilitiesRaw;
            if (identity.CapabilitiesRaw == null)
            {
                lock (_logGate)
                {
                    if (_cachedCapabilities.TryGetValue(identity.Id, out var cached))
                        identity.CapabilitiesRaw = cached;
                }
            }
        }
        _monitor = identity;
        if (!allowCapabilities || !AutoReadCapabilities || _device is not { HasPhysicalHandle: true } device || identity.CapabilitiesRaw != null || _capabilitiesAttempted) return;
        _capabilitiesAttempted = true;
        try
        {
            uint length = _bus.Transfer(() => _transport.GetCapabilitiesLength(device), ct, maxAttempts: 1, isRead: true);
            identity.CapabilitiesRaw = _bus.Transfer(() => _transport.ReadCapabilities(device, length), ct, maxAttempts: 1, isRead: true);
            if (!string.IsNullOrWhiteSpace(identity.Id) && !string.IsNullOrWhiteSpace(identity.CapabilitiesRaw))
            {
                lock (_logGate) _cachedCapabilities[identity.Id] = identity.CapabilitiesRaw;
            }
        }
        catch (Exception ex) when (IsBusFailure(ex)) { /* Private VCPs can work without an MCCS capabilities reply. */ }
    }

    private void FullSync(bool force, string source, CancellationToken ct)
    {
        _telemetry = _telemetry with { SyncState = "syncing" };
        Publish();
        var changed = new HashSet<string>();
        try
        {
            Discover(force, ct);
            int successes = 0, failures = 0;
            if (_device?.HasPhysicalHandle == true)
            {
                foreach (var field in Ktc25M1VcpMap.Readable)
                {
                    if (!IncludeRedundantTelemetryInSync && ShouldSkipDuringFastSync(field, force)) continue;
                    bool ok = Refresh(field, source == "cascade" ? "CASCADE" : "GET", changed, ct, out _);
                    if (field.SetValue == null || field.Access == VcpAccess.Conditional) continue;
                    if (ok) successes++;
                    else failures++;
                }
            }
            _monitor.DdcAvailable = successes > 0;
            _pollFailures = successes > 0 ? 0 : Math.Max(_pollFailures, 3);
            _reconnectBackoffMs = successes > 0 ? 0 : NextBackoff(_timings.ReconnectMs);
            _telemetry = _telemetry with
            {
                SyncState = !_monitor.Connected ? "disconnected" : successes == 0 || failures > 0 ? "degraded" : "synced",
                LastFullSyncAt = successes > 0 ? DateTimeOffset.UtcNow : _telemetry.LastFullSyncAt
            };
        }
        catch (Exception ex) when (IsBusFailure(ex))
        {
            _device = null;
            _monitor = _monitor with { Connected = false, DdcAvailable = false };
            _reconnectBackoffMs = NextBackoff(_timings.ReconnectMs);
            _telemetry = _telemetry with { SyncState = "disconnected" };
        }
        catch (OperationCanceledException)
        {
            if (_device == null) _monitor.DdcAvailable = false;
            _telemetry = _telemetry with { SyncState = _monitor.Connected ? "degraded" : "disconnected" };
            throw;
        }
        catch (Exception ex)
        {
            Trace.TraceError("FullSync unexpected error: {0}", ex);
            _telemetry = _telemetry with { SyncState = _monitor.Connected ? "degraded" : "disconnected" };
        }
        finally { Publish(source, changed); }
    }

    private bool ShouldSkipDuringFastSync(VcpFeatureDescriptor field, bool force)
    {
        if (field.Code == 0xC0) return !force && _monitor.UsageHours.HasValue;
        // DisplayConfig already reports active resolution & refresh rate; skip slow redundant telemetry/unused OSD language reads.
        return field.Code is 0x22 or 0x32 or 0xBD or 0xAE or 0x7C or 0xD6 or 0xCB;
    }

    private bool LightRediscover(CancellationToken ct, int baseBackoffMs, bool publishOnSuccess = true)
    {
        var changed = new HashSet<string>();
        try
        {
            Discover(force: false, ct, allowCapabilities: false);
            if (_device?.HasPhysicalHandle != true)
            {
                _monitor = _monitor with { Connected = false, DdcAvailable = false };
                _reconnectBackoffMs = NextBackoff(baseBackoffMs);
                _telemetry = _telemetry with { SyncState = "disconnected" };
                Publish();
                return false;
            }
            var dcField = Ktc25M1VcpMap.ByCode[0xDC];
            var raw = Read(_device, dcField.Code, "OSD_POLL", ct, maxAttempts: 1);
            var normalized = Normalize(dcField, raw.Current);
            if (!normalized.HasValue)
            {
                _reconnectBackoffMs = NextBackoff(baseBackoffMs);
                return false;
            }
            Observe(dcField, normalized, changed);
            InvalidateNonModeFreshness();
            _pollFailures = 0;
            _reconnectBackoffMs = 0;
            if (publishOnSuccess)
            {
                _monitor = _monitor with { Connected = true, DdcAvailable = true };
                _telemetry = _telemetry with { SyncState = "synced" };
                Publish(changed.Count > 0 ? "manual_sync" : null, changed);
            }
            return true;
        }
        catch (Exception ex) when (IsBusFailure(ex))
        {
            _device = null;
            _monitor = _monitor with { Connected = false, DdcAvailable = false };
            _reconnectBackoffMs = NextBackoff(baseBackoffMs);
            _telemetry = _telemetry with { SyncState = "disconnected" };
            Publish();
            return false;
        }
    }

    private int NextBackoff(int baseMs) =>
        baseMs <= 0 ? 0 : Math.Min(60000, _reconnectBackoffMs <= 0 ? baseMs : Math.Max(baseMs, _reconnectBackoffMs * 2));

    private bool Refresh(VcpFeatureDescriptor field, string op, HashSet<string> changed, CancellationToken ct, out int? actual, int maxAttempts = 3)
    {
        ct.ThrowIfCancellationRequested();
        actual = null;
        if (IsInactiveOd(field))
        {
            Observe(field, null, changed);
            return true;
        }
        try
        {
            var raw = Read(Device, field.Code, op, ct, maxAttempts: maxAttempts);
            actual = Normalize(field, raw.Current);
            if (field.Code == 0xDC && !actual.HasValue) return false; // Ignore out-of-range 0xDC glitch readings.
            Observe(field, actual, changed);
            return true;
        }
        catch (Exception ex) when (IsBusFailure(ex))
        {
            if (field.Code == 0xBF) _overdriveUserUnsupported = true;
            if (field.Access == VcpAccess.Conditional) Observe(field, null, changed);
            _known.Remove(field.Key);
            _lastObservedAt.Remove(field.Code);
            return false;
        }
    }

    private bool IsInactiveOd(VcpFeatureDescriptor field) =>
        field.Code == 0xBF && (_overdriveUserUnsupported || !_known.Contains("overdrive") || _features.Overdrive != 6);

    private static int? Normalize(VcpFeatureDescriptor field, int raw) => field.Code switch
    {
        0x60 => raw is >= 15 and <= 18 ? raw : null,
        0xDC => raw is >= 1 and <= 8 ? raw : null,
        _ => raw
    };

    private void Observe(VcpFeatureDescriptor field, int? value, HashSet<string> changed)
    {
        if (field.Code == 0xC0) _monitor.UsageHours = value;
        if (field.SetValue == null) return;
        bool wasKnown = _known.Contains(field.Key);
        bool valueChanged = field.GetValue!(_features) != value;
        if (!wasKnown || valueChanged)
        {
            field.SetValue(_features, value);
            if (field.IsWritable) changed.Add(field.Key);
            _telemetry.HardwareLocks.Remove(field.Key);
            if (valueChanged && field.Code is 0xDC or 0xE1 or 0xCF or 0xE9 or 0xF3)
                _telemetry.HardwareLocks.Clear(); // These hints described the previous firmware configuration.
        }
        _known.Add(field.Key);
        _lastObservedAt[field.Code] = Stopwatch.GetTimestamp();
        if (field.Code == 0xE0 && value != 6)
            Observe(Ktc25M1VcpMap.ByCode[0xBF], null, changed);
    }

    public ValueTask DisposeAsync()
    {
        lock (_lifetimeGate) return new(_disposeTask ??= CloseAsync());
    }

    private async Task CloseAsync()
    {
        await _poll.DisposeAsync().ConfigureAwait(false);
        await _bus.DisposeAsync().ConfigureAwait(false);
        _transport.Dispose();
    }
}
