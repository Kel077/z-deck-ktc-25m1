using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Transport;

namespace KtcZowiePanel.Core.Engine;

public interface IMonitorController : IAsyncDisposable
{
    MonitorIdentity CurrentMonitor { get; }
    MonitorFeatures CurrentFeatures { get; }
    SyncTelemetry CurrentTelemetry { get; }
    IReadOnlyList<BusLogEntry> GetRecentLogs(int maxCount = 200);

    event EventHandler<MonitorStateChangedEventArgs>? StateChanged;
    event EventHandler<MonitorConnectionChangedEventArgs>? ConnectionChanged;
    event EventHandler<BusLogEntry>? BusLogAdded;

    Task InitializeAsync(CancellationToken ct = default);
    void SetPollingMode(string mode);
    Task<(MonitorIdentity Monitor, MonitorFeatures Features, SyncTelemetry Telemetry)> SyncAllAsync(bool force = false, CancellationToken ct = default);
    Task<SetFeatureResult> SetFeatureAsync(string featureKey, object value, CancellationToken ct = default);
    Task<MonitorFeatures> SetColorVibranceAsync(int level, CancellationToken ct = default);
    Task<MonitorFeatures> ResetSixAxisAsync(string target, CancellationToken ct = default);
    Task<ApplySnapshotResult> ApplySnapshotAsync(ProfileSnapshot snapshot, string source = "profile_apply", CancellationToken ct = default);
    Task<MonitorFeatures> ResetCurrentModeAsync(CancellationToken ct = default);
    Task<MonitorFeatures> FactoryResetAsync(bool confirmed, CancellationToken ct = default);
    Task<RawVcpReadResult> RawVcpGetAsync(byte vcpCode, CancellationToken ct = default);
    Task<RawVcpWriteResult> RawVcpSetAsync(byte vcpCode, uint value, CancellationToken ct = default);
    Task<MonitorTimingReport?> GetTimingReportAsync(CancellationToken ct = default) => Task.FromResult<MonitorTimingReport?>(null);
    Task<MonitorIdentity> RefreshDisplayInfoAsync(CancellationToken ct = default) => Task.FromResult(CurrentMonitor);
    void InvalidateFreshCache() { }
}
