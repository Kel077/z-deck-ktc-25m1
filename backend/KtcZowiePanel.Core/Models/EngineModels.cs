using System.Text.Json.Serialization;

namespace KtcZowiePanel.Core.Models;

public sealed record FeatureLockInfo
{
    public string Key { get; init; } = "";
    public string Reason { get; init; } = "";
    public DateTimeOffset DetectedAt { get; init; }
}

public sealed record SyncTelemetry
{
    public string SyncState { get; init; } = "disconnected";
    public DateTimeOffset? LastFullSyncAt { get; init; }
    public DateTimeOffset? LastExternalOsdChangeAt { get; init; }
    public string[] LastExternalChangedKeys { get; init; } = [];
    public double AvgBusLatencyMs { get; init; }
    public int QueueDepth { get; init; }
    public string PollingMode { get; init; } = "active";
    public Dictionary<string, FeatureLockInfo> HardwareLocks { get; init; } = new();
}

public sealed record BusLogEntry
{
    public long Id { get; init; }
    public DateTimeOffset Timestamp { get; init; }
    public string Op { get; init; } = "";
    public string VcpHex { get; init; } = "";
    public string FeatureKey { get; init; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RequestedValue { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ActualValue { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxValue { get; init; }
    public double LatencyMs { get; init; }
    public bool Ok { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }
}

public sealed record SetFeatureResult
{
    public bool Accepted { get; init; }
    public string Key { get; init; } = "";
    public object RequestedValue { get; init; } = 0;
    public object ActualValue { get; init; } = 0;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LockedReason { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Superseded { get; init; }
    public MonitorFeatures Features { get; init; } = new();
}

public sealed record ProfileMismatch(string Key, object? Expected, object? Actual);
public sealed record ApplySnapshotResult(List<ProfileMismatch> Mismatches, MonitorFeatures Features);
public sealed record RawVcpReadResult(int VcpCode, int Current, int Max, int VcpType, double LatencyMs);
public sealed record RawVcpWriteResult
{
    public bool Ok { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ReadbackCurrent { get; init; }
    // The host translates this detail into an RPC error. It is not a wire field.
    [JsonIgnore]
    public string? Error { get; init; }
}

public sealed record MonitorStateChangedEventArgs(
    string Source, IReadOnlyList<string> ChangedKeys, MonitorFeatures Features, SyncTelemetry Telemetry);
public sealed record MonitorConnectionChangedEventArgs(MonitorIdentity Monitor, SyncTelemetry Telemetry);
