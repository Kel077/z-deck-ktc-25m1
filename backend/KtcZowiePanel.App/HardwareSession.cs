using System.Text.Json;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;

namespace KtcZowiePanel.App;

internal sealed class HardwareSession(IMonitorController monitor, ProfileStore store)
{
    // Normal slider writes may reach the Core coalescer together. A snapshot operation is a barrier:
    // it waits for earlier edits and holds all later edits until capture, apply or rollback finishes.
    private readonly object gate = new();
    private readonly HashSet<Task> edits = [];
    private Task barrier = Task.CompletedTask;
    private (string MonitorId, ProfileSnapshot Snapshot, string? ActiveId, string Label)? rollback;
    public bool PreviewActive => rollback.HasValue;
    public string? PreviewLabel => rollback?.Label;
    public event Action<bool, string?>? PreviewChanged;

    private void ClearRollback()
    {
        if (!rollback.HasValue) return;
        rollback = null;
        PreviewChanged?.Invoke(false, null);
    }

    public Task<T> Run<T>(Func<Task<T>> operation, bool exclusive = false, CancellationToken ct = default)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task before;
        lock (gate)
        {
            before = barrier;
            if (exclusive)
            {
                if (edits.Count > 0) before = Task.WhenAll(edits.Append(before));
                edits.Clear();
                barrier = done.Task;
            }
            else edits.Add(done.Task);
        }
        return ExecuteAsync();

        async Task<T> ExecuteAsync()
        {
            try
            {
                await before.WaitAsync(ct);
                return await operation();
            }
            finally
            {
                lock (gate) edits.Remove(done.Task);
                done.TrySetResult();
            }
        }
    }

    public Task<DisplayProfile> CaptureAsync(string name, string? tag, bool hasSlot, string? slot, string? overwriteId,
        CancellationToken ct, bool? includeDisplayMode = null, bool? includeAspectAndVrr = null,
        ProfileGpuExtensions? gpuExt = null) =>
        Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(name)) throw PanelException.Invalid("请输入配置名称。");
            ProfileCodec.CheckSlot(slot);
            var (_, snapshot) = await ReadSnapshotAsync(ct);
            var old = overwriteId == null ? null : store.Get(overwriteId);
            string? effectiveSlot = hasSlot ? slot : old?.Slot;
            // Non-slot / desktop profiles default to NOT capturing displayMode, aspectRatio, or adaptiveSync
            // so returning to desktop never fights with physical Gamer 1/2/3 slot assignments or VRR preference.
            bool keepMode = includeDisplayMode ?? (effectiveSlot != null);
            bool keepAspectVrr = includeAspectAndVrr ?? (effectiveSlot != null);
            if (!keepMode) snapshot.DisplayMode = null;
            else if (effectiveSlot is "gamer1" or "gamer2" or "gamer3")
                snapshot.DisplayMode = effectiveSlot[^1] - '0';
            if (!keepAspectVrr)
            {
                snapshot.AspectRatio = null;
                snapshot.AdaptiveSync = null;
            }
            // Preserve previous GPU extensions on overwrite unless new ones were explicitly provided.
            var effectiveGpu = gpuExt ?? (old != null ? ProfileCodec.ExtractGpuExtensions(old.Settings) : null);
            var now = DateTimeOffset.UtcNow;
            ClearRollback();
            return store.Save(new DisplayProfile
            {
                Id = old?.Id ?? Guid.NewGuid().ToString("N"), Name = name, GameTag = tag ?? old?.GameTag,
                Slot = effectiveSlot, Author = old?.Author, Description = old?.Description,
                CreatedAt = old?.CreatedAt ?? now, UpdatedAt = now, Settings = ProfileCodec.FromHardware(snapshot, effectiveGpu)
            }, activate: true);
        }, exclusive: true, ct);

    private async Task<(string, ProfileSnapshot)> ReadSnapshotAsync(CancellationToken ct)
    {
        var (identity, features, telemetry) = await monitor.SyncAllAsync(true, ct);
        if (!identity.Connected || !identity.DdcAvailable || !identity.IsKtc25M1)
            throw new PanelException("MONITOR_NOT_FOUND", "未连接可读取的 KTC 25M1，无法取得硬件快照。");
        var snapshot = telemetry.SyncState == "synced" && (features.Overdrive != 6 || features.OverdriveUser.HasValue)
            ? features.ToProfileSnapshot() : await ProfileCodec.ReadLiveSettingsAsync(monitor, ct);
        var sanitized = ProfileCodec.FromHardware(snapshot);
        ProfileCodec.ValidateSettings(sanitized);
        return (identity.Id, ProfileCodec.Snapshot(sanitized));
    }

    private void RequireKtc()
    {
        var attached = monitor.CurrentMonitor;
        if (!attached.Connected || !attached.DdcAvailable || !attached.IsKtc25M1 ||
            monitor.CurrentTelemetry.SyncState == "disconnected")
            throw new PanelException("MONITOR_NOT_FOUND", "未连接可写入的 KTC 25M1。");
    }

    public Task<T> Write<T>(Func<Task<T>> operation, bool exclusive = false, CancellationToken ct = default) =>
        Run(() => { RequireKtc(); return operation(); }, exclusive, ct);

    public Task<ApplySnapshotResult> ApplyAsync(string id, CancellationToken ct, Func<bool>? currentGame = null) =>
        Write(async () =>
        {
            if (currentGame != null && !currentGame()) throw new OperationCanceledException();
            if (currentGame != null && PreviewActive) throw new PanelException("PREVIEW_ACTIVE", "正在预览，已暂缓自动切换。");
            var profile = store.Get(id);
            var snapshot = ProfileCodec.Snapshot(profile.Settings);
            long beforeLogId = monitor.GetRecentLogs(1).LastOrDefault()?.Id ?? 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = await monitor.ApplySnapshotAsync(snapshot, "profile_apply", ct);
            sw.Stop();
            LogApplySummary("Profile", $"'{profile.Name}' ({id})", sw.ElapsedMilliseconds, beforeLogId, result.Mismatches.Count);
            if (currentGame == null) ClearRollback();
            store.SetActive(store.Profiles.Any(p => p.Id == id) ? id : null);
            return result;
        }, exclusive: true, ct);

    public Task<ApplySnapshotResult> ApplyToCurrentModeAsync(string id, int expectedDisplayMode, CancellationToken ct) =>
        Write(async () =>
        {
            if (PreviewActive) throw new PanelException("PREVIEW_ACTIVE", "正在预览，已暂缓同步物理槽位。");
            if (monitor.CurrentFeatures.DisplayMode != expectedDisplayMode) throw new OperationCanceledException();
            var profile = store.Get(id);
            var snapshot = ProfileCodec.Snapshot(profile.Settings);
            snapshot.DisplayMode = null; // Already switched by physical controller; avoid redundant 0xDC reset.
            long beforeLogId = monitor.GetRecentLogs(1).LastOrDefault()?.Id ?? 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = monitor is MonitorController concrete
                ? await concrete.ApplySnapshotAsync(snapshot, "profile_apply", expectedDisplayMode, ct)
                : await monitor.ApplySnapshotAsync(snapshot, "profile_apply", ct);
            sw.Stop();
            LogApplySummary("PhysicalSync", $"slot #{expectedDisplayMode} -> '{profile.Name}'", sw.ElapsedMilliseconds, beforeLogId, result.Mismatches.Count);
            store.SetActive(store.Profiles.Any(p => p.Id == id) ? id : null);
            return result;
        }, exclusive: true, ct);

    private void LogApplySummary(string category, string target, long elapsedMs, long beforeLogId, int mismatches)
    {
        var entries = monitor.GetRecentLogs(300).Where(l => l.Id > beforeLogId).ToArray();
        int gets = entries.Count(e => e.Op == "GET");
        int sets = entries.Count(e => e.Op == "SET");
        int verifies = entries.Count(e => e.Op == "VERIFY");
        int fails = entries.Count(e => !e.Ok);
        AppLogger.Info(category, $"Applied {target} in {elapsedMs}ms (gets={gets}, sets={sets}, verifies={verifies}, fails={fails}, mismatches={mismatches})");
    }

    public Task<MonitorFeatures> PreviewAsync(JsonElement settings, CancellationToken ct, string? label = null)
    {
        var snapshot = ProfileCodec.Snapshot(settings);
        return Run(async () =>
        {
            bool first = rollback == null;
            string effectiveLabel = string.IsNullOrWhiteSpace(label) ? rollback?.Label ?? "实时预览" : label.Trim();
            if (first)
            {
                var (id, original) = await ReadSnapshotAsync(ct);
                rollback = (id, original, store.ActiveProfileId, effectiveLabel);
            }
            else
            {
                rollback = rollback!.Value with { Label = effectiveLabel };
            }
            CheckPreviewMonitor();
            try
            {
                var features = (await monitor.ApplySnapshotAsync(snapshot, "profile_apply", ct)).Features;
                PreviewChanged?.Invoke(true, effectiveLabel);
                return features;
            }
            catch when (first && !ct.IsCancellationRequested)
            {
                // A transport error can follow a partial write. Recover before answering the first preview request.
                try { await RestorePreviewAsync(ct); }
                catch { ClearRollback(); }
                throw;
            }
        }, exclusive: true, ct);
    }

    public Task<MonitorFeatures> CommitPreviewAsync(CancellationToken ct = default) =>
        Run(() =>
        {
            ClearRollback();
            return Task.FromResult(monitor.CurrentFeatures);
        }, exclusive: true, ct);

    public void DiscardPreview() => ClearRollback();

    private void CheckPreviewMonitor()
    {
        RequireKtc();
        if (rollback?.MonitorId != monitor.CurrentMonitor.Id)
            throw new PanelException("MONITOR_NOT_FOUND", "请重新连接建立预览快照时使用的显示器。");
    }

    public Task<MonitorFeatures> RevertAsync(CancellationToken ct) =>
        Run(() => RestorePreviewAsync(ct), exclusive: true, ct);

    private async Task<MonitorFeatures> RestorePreviewAsync(CancellationToken ct)
    {
        if (rollback is not { } original) return monitor.CurrentFeatures;
        CheckPreviewMonitor();
        var restored = await monitor.ApplySnapshotAsync(original.Snapshot, "profile_apply", ct);
        if (restored.Mismatches.Count > 0)
            throw new PanelException("LOCKED_BY_HARDWARE", "硬件未还原以下项目，已保留回滚点：" +
                string.Join("、", restored.Mismatches.Select(item => item.Key)));
        store.SetActive(store.Profiles.Any(p => p.Id == original.ActiveId) ? original.ActiveId : null);
        ClearRollback();
        return restored.Features;
    }
}
