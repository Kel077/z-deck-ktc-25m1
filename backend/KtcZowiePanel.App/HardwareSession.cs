using System.Text.Json;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;

namespace KtcZowiePanel.App;

internal interface IProfileGpu
{
    Func<Task> CaptureGpuRollback();
    Task<List<ProfileMismatch>> ApplyProfileGpuExtensions(ProfileGpuExtensions extensions, bool isGameContext);
}

internal sealed class HardwareSession(IMonitorController monitor, ProfileStore store, IProfileGpu gpu)
{
    // Normal slider writes may reach the Core coalescer together. A snapshot operation is a barrier:
    // it waits for earlier edits and holds all later edits until capture, apply or rollback finishes.
    private readonly object gate = new();
    private readonly HashSet<Task> edits = [];
    private Task barrier = Task.CompletedTask;
    private sealed record Preview(string MonitorId, ProfileSnapshot Snapshot, string? ActiveId, string Label,
        Func<Task> RestoreGpu, (bool Red, bool Green, bool Blue) OwnedBlack);
    private Preview? rollback;
    private (bool Red, bool Green, bool Blue) ownedBlack;
    public bool PreviewActive => rollback != null;
    public string? PreviewLabel => rollback?.Label;
    public event Action<bool, string?>? PreviewChanged;

    private void ClearRollback()
    {
        if (rollback == null) return;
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
        Func<ProfileGpuExtensions>? captureGpu = null) =>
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
            var effectiveGpu = captureGpu?.Invoke() ?? (old != null ? ProfileCodec.ExtractGpuExtensions(old.Settings) : null);
            var now = DateTimeOffset.UtcNow;
            var saved = store.Save(new DisplayProfile
            {
                Id = old?.Id ?? Guid.NewGuid().ToString("N"), Name = name, GameTag = tag ?? old?.GameTag,
                Slot = effectiveSlot, Author = old?.Author, Description = old?.Description,
                CreatedAt = old?.CreatedAt ?? now, UpdatedAt = now, Settings = ProfileCodec.FromHardware(snapshot, effectiveGpu)
            }, activate: true);
            ClearRollback();
            return saved;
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

    public void ResumeBlackOwnership(DisplayProfile profile)
    {
        var s = ProfileCodec.Snapshot(profile.Settings);
        var live = monitor.CurrentFeatures;
        static bool Matches(int? value, int actual) => value.HasValue && value != 50 && value == actual;
        ownedBlack = (Matches(s.BlackLevelRed, live.BlackLevelRed), Matches(s.BlackLevelGreen, live.BlackLevelGreen),
            Matches(s.BlackLevelBlue, live.BlackLevelBlue));
    }

    // Claim each channel before writing: cancellation can arrive after a SET but before VERIFY.
    // Only release ownership once a neutral write has actually read back successfully.
    private ProfileSnapshot PrepareSnapshot(JsonElement settings)
    {
        var s = ProfileCodec.Snapshot(settings);
        if (ownedBlack.Red) s.BlackLevelRed ??= 50;
        if (ownedBlack.Green) s.BlackLevelGreen ??= 50;
        if (ownedBlack.Blue) s.BlackLevelBlue ??= 50;
        ownedBlack.Red |= s.BlackLevelRed is not (null or 50);
        ownedBlack.Green |= s.BlackLevelGreen is not (null or 50);
        ownedBlack.Blue |= s.BlackLevelBlue is not (null or 50);
        return s;
    }

    private void AcceptBlackReadback(ProfileSnapshot s, ApplySnapshotResult result)
    {
        bool Released(int? target, string key) => target == 50 && !result.Mismatches.Any(m => m.Key == key);
        if (Released(s.BlackLevelRed, "blackLevelRed")) ownedBlack.Red = false;
        if (Released(s.BlackLevelGreen, "blackLevelGreen")) ownedBlack.Green = false;
        if (Released(s.BlackLevelBlue, "blackLevelBlue")) ownedBlack.Blue = false;
    }

    internal static bool IsGameProfile(string? tag, string? slot) =>
        !string.IsNullOrWhiteSpace(tag) ? !string.Equals(tag, "Desktop", StringComparison.OrdinalIgnoreCase) : slot != null;

    public Task<ApplySnapshotResult> ApplyAsync(string id, CancellationToken ct, Func<bool>? currentGame = null,
        bool? gameContext = null, Action? beforeDdc = null) =>
        Write(async () =>
        {
            if (currentGame != null && !currentGame()) throw new OperationCanceledException();
            if (currentGame != null && PreviewActive) throw new PanelException("PREVIEW_ACTIVE", "正在预览，已暂缓自动切换。");
            var profile = store.Get(id);
            beforeDdc?.Invoke();
            var snapshot = PrepareSnapshot(profile.Settings);
            long beforeLogId = monitor.GetRecentLogs(1).LastOrDefault()?.Id ?? 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = await monitor.ApplySnapshotAsync(snapshot, "profile_apply", ct);
            AcceptBlackReadback(snapshot, result);
            if (currentGame != null && !currentGame()) throw new OperationCanceledException();
            result.Mismatches.AddRange(await gpu.ApplyProfileGpuExtensions(ProfileCodec.ExtractGpuExtensions(profile.Settings),
                gameContext ?? IsGameProfile(profile.GameTag, profile.Slot)));
            sw.Stop();
            LogApplySummary("Profile", $"'{profile.Name}' ({id})", sw.ElapsedMilliseconds, beforeLogId, result.Mismatches.Count);
            store.SetActive(store.Profiles.Any(p => p.Id == id) ? id : null);
            if (currentGame == null) ClearRollback();
            return result;
        }, exclusive: true, ct);

    public Task<ApplySnapshotResult> ApplyToCurrentModeAsync(string id, int expectedDisplayMode, CancellationToken ct) =>
        Write(async () =>
        {
            if (PreviewActive) throw new PanelException("PREVIEW_ACTIVE", "正在预览，已暂缓同步物理槽位。");
            if (monitor.CurrentFeatures.DisplayMode != expectedDisplayMode) throw new OperationCanceledException();
            var profile = store.Get(id);
            var snapshot = PrepareSnapshot(profile.Settings);
            snapshot.DisplayMode = null; // Already switched by physical controller; avoid redundant 0xDC reset.
            long beforeLogId = monitor.GetRecentLogs(1).LastOrDefault()?.Id ?? 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = monitor is MonitorController concrete
                ? await concrete.ApplySnapshotAsync(snapshot, "profile_apply", expectedDisplayMode, ct)
                : await monitor.ApplySnapshotAsync(snapshot, "profile_apply", ct);
            AcceptBlackReadback(snapshot, result);
            result.Mismatches.AddRange(await gpu.ApplyProfileGpuExtensions(ProfileCodec.ExtractGpuExtensions(profile.Settings), IsGameProfile(profile.GameTag, profile.Slot)));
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

    public Task<MonitorFeatures> PreviewAsync(JsonElement settings, CancellationToken ct, string? label = null, bool gameContext = false)
    {
        ProfileCodec.ValidateSettings(settings);
        return Run(async () =>
        {
            bool first = rollback == null;
            string effectiveLabel = string.IsNullOrWhiteSpace(label) ? rollback?.Label ?? "实时预览" : label.Trim();
            if (first)
            {
                var (id, original) = await ReadSnapshotAsync(ct);
                rollback = new(id, original, store.ActiveProfileId, effectiveLabel, gpu.CaptureGpuRollback(), ownedBlack);
            }
            else
            {
                rollback = rollback! with { Label = effectiveLabel };
            }
            CheckPreviewMonitor();
            try
            {
                var snapshot = PrepareSnapshot(settings);
                var result = await monitor.ApplySnapshotAsync(snapshot, "profile_apply", ct);
                AcceptBlackReadback(snapshot, result);
                result.Mismatches.AddRange(await gpu.ApplyProfileGpuExtensions(ProfileCodec.ExtractGpuExtensions(settings), gameContext));
                if (result.Mismatches.Count > 0)
                    throw new PanelException("PREVIEW_MISMATCH", "预览未通过核验：" + string.Join("、", result.Mismatches.Select(m => m.Key)));
                PreviewChanged?.Invoke(true, effectiveLabel);
                return result.Features;
            }
            catch when (!ct.IsCancellationRequested)
            {
                // A failed first or replacement preview may have partially written both pipelines.
                try { await RestorePreviewAsync(ct); }
                catch { PreviewChanged?.Invoke(true, effectiveLabel); }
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

    // A physical mode switch or a reset invalidates the DDC rollback point. Release only preview GPU changes.
    public async Task DiscardForHardwareChangeAsync()
    {
        if (rollback is { } original) await original.RestoreGpu();
        ClearRollback();
    }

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
        ApplySnapshotResult restored;
        try { restored = await monitor.ApplySnapshotAsync(original.Snapshot, "profile_apply", ct); }
        finally { await original.RestoreGpu(); }
        if (restored.Mismatches.Count > 0)
            throw new PanelException("LOCKED_BY_HARDWARE", "硬件未还原以下项目，已保留回滚点：" +
                string.Join("、", restored.Mismatches.Select(item => item.Key)));
        ownedBlack = original.OwnedBlack;
        store.SetActive(store.Profiles.Any(p => p.Id == original.ActiveId) ? original.ActiveId : null);
        ClearRollback();
        return restored.Features;
    }
}
