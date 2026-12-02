using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;
using KtcZowiePanel.Core.Transport;

namespace KtcZowiePanel.App;

internal sealed partial class MainForm
{
    private readonly NvApiService nvApi = new();
    private readonly GpuLutService gpuLut = new();
    private readonly Mhc2ProfileService mhc2 = new(ProfileStore.DataFolder);
    private readonly System.Windows.Forms.Timer circadianTimer = new() { Interval = 60_000 };
    private CancellationTokenSource? selfHealCts;
    private DateTimeOffset? lastHealAt;
    private string? lastHealReason;
    private string? lastHealProfileName;
    private int lastHealMismatches;
    private int totalHealCount;
    private bool displayModeChangedForGame;
    private bool dvcModifiedForGame;
    private bool wasDisconnected;
    private (long PixelClockHz, int HTotal, int VTotal, int TargetWidth, int TargetHeight, int RefreshRounded) lastTimingSig;
    private DateTimeOffset? lastCircadianAppliedAt;
    private int? lastCircadianBrightness;

    private string CurrentGdiDevice =>
        string.IsNullOrWhiteSpace(monitor.CurrentMonitor.DevicePath) ? @"\\.\DISPLAY1" : monitor.CurrentMonitor.DevicePath;

    private void InitializeDisplayPro()
    {
        nvApi.TrialAutoReverted += presetId => OnUiThread(() =>
        {
            ShowHud("QFT 时序已自动回滚", $"试用「{presetId}」超时未确认，已安全恢复 400 Hz。");
            _ = HandleTimingOrPowerChangeAsync("qft_auto_revert");
        });
        circadianTimer.Tick += (_, _) => _ = EvaluateCircadianAsync();
        circadianTimer.Start();
    }

    private void OnMonitorInitializedDisplayPro()
    {
        lastTimingSig = CaptureTimingSignature(monitor.CurrentMonitor);
        // Apply initial desktop GPU preferences cleanly (MHC2 sRGB & Desktop LUT) without disturbing games.
        bool inGame = autoGame.CurrentMatchedProcess != null;
        if (!inGame)
        {
            var prefs = store.Preferences;
            try
            {
                if (!prefs.DesktopGpuLut.IsIdentity) gpuLut.Apply(CurrentGdiDevice, prefs.DesktopGpuLut);
                if (prefs.DesktopMhc2SrgbEnabled) mhc2.SetEnabled(CurrentGdiDevice, true);
            }
            catch (Exception ex) { AppLogger.Warn("DisplayPro", $"Initial desktop GPU setup skipped: {ex.Message}"); }
        }
        _ = EvaluateCircadianAsync(force: true);
        if (store.Preferences.AutoApplyOnStartup && store.Preferences.SelfHealEnabled && monitor.CurrentMonitor.DdcAvailable)
        {
            ScheduleSelfHeal("startup_check", startupCheck: true);
        }
        _ = PushLinkHealthAsync();
    }

    private void DisposeDisplayPro()
    {
        circadianTimer.Stop();
        circadianTimer.Dispose();
        try { selfHealCts?.Cancel(); selfHealCts?.Dispose(); } catch { }
        nvApi.Dispose();
        gpuLut.Dispose();
        mhc2.Dispose();
    }

    private static (long PixelClockHz, int HTotal, int VTotal, int TargetWidth, int TargetHeight, int RefreshRounded) CaptureTimingSignature(MonitorIdentity m) =>
        (m.PixelClockHz, m.HTotal, m.VTotal, m.TargetWidth, m.TargetHeight, (int)Math.Round(m.RefreshRateHz));

    private void ApplyProfileGpuExtensions(DisplayProfile profile, bool isGameContext, AutoGameRule? rule = null)
    {
        string dev = CurrentGdiDevice;
        var ext = ProfileCodec.ExtractGpuExtensions(profile.Settings);

        // 1. NVAPI Digital Vibrance (instant, zero DDC, FACEIT-whitelisted API)
        try
        {
            if (ext.GpuVibrance.HasValue)
            {
                nvApi.SetDigitalVibrance(dev, ext.GpuVibrance.Value);
                if (isGameContext) dvcModifiedForGame = true;
            }
            else if (!isGameContext && dvcModifiedForGame)
            {
                nvApi.SetDigitalVibrance(dev, 50);
                dvcModifiedForGame = false;
            }
        }
        catch (Exception ex) { AppLogger.Warn("NVAPI", $"Profile DVC apply skipped: {ex.Message}"); }

        // 2. GPU 1D LUT (shadow lift / S-curve)
        try
        {
            if (ext.GpuLut != null) gpuLut.Apply(dev, ext.GpuLut);
            else if (!isGameContext) gpuLut.Apply(dev, store.Preferences.DesktopGpuLut);
            else gpuLut.Apply(dev, new GpuLutConfig());
        }
        catch (Exception ex) { AppLogger.Warn("GpuLut", $"Profile LUT apply skipped: {ex.Message}"); }

        // 3. Windows MHC2 Desktop True sRGB (always passthrough during games!)
        try
        {
            bool wantMhc2 = !isGameContext && (ext.DesktopMhc2Srgb ?? store.Preferences.DesktopMhc2SrgbEnabled);
            if (wantMhc2 != mhc2.IsEnabled)
                mhc2.SetEnabled(dev, wantMhc2);
        }
        catch (Exception ex) { AppLogger.Warn("MHC2", $"Profile MHC2 toggle skipped: {ex.Message}"); }

        // 4. Optional AutoGame display mode (CS2 4:3 GPU-stretched zero-black-screen or refresh policy)
        try
        {
            if (isGameContext && rule != null && (rule.TargetWidth.HasValue || rule.TargetRefreshHz.HasValue))
            {
                var cur = DisplayModeService.GetCurrentMode(dev);
                int w = rule.TargetWidth ?? cur?.Width ?? 1920;
                int h = rule.TargetHeight ?? cur?.Height ?? 1080;
                int hz = rule.TargetRefreshHz ?? cur?.RefreshHz ?? 400;
                var (ok, _) = DisplayModeService.ApplyDynamicMode(dev, w, h, hz, rule.GpuStretched);
                if (ok) displayModeChangedForGame = true;
            }
            else if (!isGameContext)
            {
                int desktopHz = store.Preferences.DesktopRefreshHz;
                if (displayModeChangedForGame)
                {
                    if (desktopHz > 0) DisplayModeService.ApplyDynamicMode(dev, 1920, 1080, desktopHz, false);
                    else DisplayModeService.RestoreRegistryMode(dev);
                    displayModeChangedForGame = false;
                }
                else if (desktopHz > 0)
                {
                    var cur = DisplayModeService.GetCurrentMode(dev);
                    if (cur != null && (cur.Width != 1920 || cur.Height != 1080 || Math.Abs(cur.RefreshHz - desktopHz) > 2))
                        DisplayModeService.ApplyDynamicMode(dev, 1920, 1080, desktopHz, false);
                }
            }
        }
        catch (Exception ex) { AppLogger.Warn("DisplayMode", $"AutoGame display mode switch skipped: {ex.Message}"); }

        // 5. Circadian pause in game / immediate restore on desktop
        if (isGameContext && store.Preferences.Circadian.PauseInGame)
            gpuLut.SetCircadianWarmth(dev, 0);
        else
            _ = EvaluateCircadianAsync(force: true);

        _ = PushLinkHealthAsync();
    }

    private async Task<int> ApplyAutoGameProfileAsync(string profileId, Func<bool> stillCurrent, AutoGameRule? rule)
    {
        var profile = store.Get(profileId);
        bool isGame = rule != null;
        ApplyProfileGpuExtensions(profile, isGame, rule);
        var result = await hardware.ApplyAsync(profileId, lifetime.Token, stillCurrent);
        _ = PushLinkHealthAsync();
        return result.Mismatches.Count;
    }

    private async Task HandleTimingOrPowerChangeAsync(string reason)
    {
        if (shuttingDown || !started) return;
        try
        {
            var refreshed = await monitor.RefreshDisplayInfoAsync(lifetime.Token);
            var sig = CaptureTimingSignature(refreshed);
            bool timingChanged = sig != lastTimingSig && sig.PixelClockHz > 0;
            lastTimingSig = sig;
            await PushLinkHealthAsync();

            if (!store.Preferences.SelfHealEnabled) return;
            // Only self-heal on genuine timing/refresh changes (which cause 25M1 NVRAM reload), power resume, reconnect, or explicit QFT revert.
            // GPU-stretched 4:3 modes keep target=1920x1080@400Hz unchanged -> zero re-handshake, zero self-heal needed!
            if (timingChanged || reason is "power_resume" or "reconnect" or "qft_auto_revert" or "qft_revert" or "qft_confirm" or "mode_change")
            {
                AppLogger.Info("SelfHeal", $"Triggered by '{reason}' (timingChanged={timingChanged}, pclk={refreshed.PixelClockHz / 1_000_000.0:F1}MHz, VT={refreshed.VTotal}, Hz={refreshed.RefreshRateHz:F2})");
                ScheduleSelfHeal(reason, startupCheck: false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLogger.Warn("SelfHeal", $"Timing check failed ({reason}): {ex.Message}"); }
    }

    private void ScheduleSelfHeal(string reason, bool startupCheck = false)
    {
        if (shuttingDown || PreviewActive) return;
        selfHealCts?.Cancel();
        selfHealCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        selfHealCts = cts;
        _ = RunSelfHealAsync(reason, startupCheck, cts.Token);
    }

    private async Task RunSelfHealAsync(string reason, bool startupCheck, CancellationToken ct)
    {
        try
        {
            if (!startupCheck)
            {
                // Smart settle: wait for DisplayPort link training + GetTimingReport bit6==0 (stable) x2 consecutive clean reads.
                await Task.Delay(700, ct);
                int stableHits = 0;
                for (int i = 0; i < 18 && !ct.IsCancellationRequested; i++)
                {
                    var timing = await monitor.GetTimingReportAsync(ct);
                    if (timing is { Stable: true })
                    {
                        stableHits++;
                        if (stableHits >= 2) break;
                    }
                    else
                    {
                        stableHits = 0;
                    }
                    await Task.Delay(300, ct);
                }
            }
            if (ct.IsCancellationRequested || shuttingDown || PreviewActive) return;
            if (!monitor.CurrentMonitor.DdcAvailable || !monitor.CurrentMonitor.IsKtc25M1) return;

            string? targetId = store.ActiveProfileId ?? store.Preferences.DefaultDesktopProfileId;
            if (string.IsNullOrWhiteSpace(targetId)) return;
            var profile = store.Profiles.FirstOrDefault(p => p.Id == targetId);
            if (profile == null) return;

            if (startupCheck)
            {
                int drifted = CountDriftedFields(profile, monitor.CurrentFeatures);
                if (drifted == 0)
                {
                    AppLogger.Info("SelfHeal", $"Startup check: monitor hardware already matches '{profile.Name}' (0 drifted fields).");
                    return;
                }
                AppLogger.Info("SelfHeal", $"Startup check detected {drifted} drifted RAM registers vs '{profile.Name}' -> replaying.");
            }
            else
            {
                // Monitor NVRAM reload wiped RAM registers -> invalidate cache so ApplySnapshotAsync live-reads every field cleanly.
                monitor.InvalidateFreshCache();
            }

            var result = await hardware.ApplyAsync(profile.Id, ct);
            if (ct.IsCancellationRequested || shuttingDown) return;

            lastHealAt = DateTimeOffset.UtcNow;
            lastHealReason = reason;
            lastHealProfileName = profile.Name;
            lastHealMismatches = result.Mismatches.Count;
            totalHealCount++;
            AppLogger.Info("SelfHeal", $"Healed '{profile.Name}' (reason={reason}, mismatches={result.Mismatches.Count}, total={totalHealCount})");

            if (!startupCheck && !IsExclusiveFullscreenRunning())
                ShowHud("RAM 参数已自愈", $"已为「{profile.Name}」补刷硬件参数" + (result.Mismatches.Count > 0 ? $"（{result.Mismatches.Count} 项受限）" : ""));

            await PushLinkHealthAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLogger.Warn("SelfHeal", $"Self-heal ({reason}) skipped: {ex.Message}"); }
    }

    private static int CountDriftedFields(DisplayProfile profile, MonitorFeatures current)
    {
        try
        {
            var target = ProfileCodec.Snapshot(profile.Settings);
            int drift = 0;
            void Check(int? expected, int actual) { if (expected.HasValue && expected.Value != actual) drift++; }
            void CheckBool(bool? expected, bool actual) { if (expected.HasValue && expected.Value != actual) drift++; }
            Check(target.DisplayMode, current.DisplayMode);
            Check(target.Brightness, current.Brightness);
            Check(target.Contrast, current.Contrast);
            Check(target.BlackEqualizer, current.BlackEqualizer);
            Check(target.Sharpness, current.Sharpness);
            Check(target.Overdrive, current.Overdrive);
            CheckBool(target.Mprt, current.Mprt);
            Check(target.ColorTemp, current.ColorTemp);
            Check(target.ColorTempRed, current.ColorTempRed);
            Check(target.ColorTempGreen, current.ColorTempGreen);
            Check(target.ColorTempBlue, current.ColorTempBlue);
            Check(target.BlackLevelRed, current.BlackLevelRed);
            Check(target.BlackLevelGreen, current.BlackLevelGreen);
            Check(target.BlackLevelBlue, current.BlackLevelBlue);
            Check(target.Gamma, current.Gamma);
            Check(target.ColorSpace, current.ColorSpace);
            Check(target.BlueLightFilter, current.BlueLightFilter);
            CheckBool(target.Dcr, current.Dcr);
            CheckBool(target.AdaptiveSync, current.AdaptiveSync);
            Check(target.AspectRatio, current.AspectRatio);
            if (target.SixAxisSaturation is { } s)
            {
                Check(s.Red, current.SixAxisSaturation.Red);
                Check(s.Yellow, current.SixAxisSaturation.Yellow);
                Check(s.Green, current.SixAxisSaturation.Green);
                Check(s.Cyan, current.SixAxisSaturation.Cyan);
                Check(s.Blue, current.SixAxisSaturation.Blue);
                Check(s.Magenta, current.SixAxisSaturation.Magenta);
            }
            if (target.SixAxisHue is { } h)
            {
                Check(h.Red, current.SixAxisHue.Red);
                Check(h.Yellow, current.SixAxisHue.Yellow);
                Check(h.Green, current.SixAxisHue.Green);
                Check(h.Cyan, current.SixAxisHue.Cyan);
                Check(h.Blue, current.SixAxisHue.Blue);
                Check(h.Magenta, current.SixAxisHue.Magenta);
            }
            return drift;
        }
        catch { return 0; }
    }

    private async Task EvaluateCircadianAsync(bool force = false)
    {
        if (shuttingDown || !started) return;
        var cfg = store.Preferences.Circadian;
        bool inGame = autoGame.CurrentMatchedProcess != null;
        if (!cfg.Enabled || (cfg.PauseInGame && inGame))
        {
            if (gpuLut.CurrentCircadianWarmth != 0)
                gpuLut.SetCircadianWarmth(CurrentGdiDevice, 0);
            return;
        }
        if (PreviewActive) return;

        var (_, targetB, targetW, _) = CircadianService.Evaluate(cfg, DateTime.Now.TimeOfDay);
        if (force || gpuLut.CurrentCircadianWarmth != targetW)
            gpuLut.SetCircadianWarmth(CurrentGdiDevice, targetW);

        if (monitor.CurrentMonitor.DdcAvailable && monitor.CurrentMonitor.IsKtc25M1 &&
            (force || lastCircadianBrightness != targetB) &&
            Math.Abs(monitor.CurrentFeatures.Brightness - targetB) >= 1)
        {
            try
            {
                await hardware.Write(() => monitor.SetFeatureAsync("brightness", targetB, lifetime.Token), ct: lifetime.Token);
                lastCircadianBrightness = targetB;
                lastCircadianAppliedAt = DateTimeOffset.UtcNow;
                AppLogger.Info("Circadian", $"Smooth ramp -> brightness={targetB}, warmth={targetW}");
            }
            catch (Exception ex) { AppLogger.Warn("Circadian", $"Brightness ramp skipped: {ex.Message}"); }
        }
    }

    public async Task<LinkHealthSnapshot> GetLinkHealthAsync(CancellationToken ct = default)
    {
        var mon = await monitor.RefreshDisplayInfoAsync(ct);
        var timing = await monitor.GetTimingReportAsync(ct);
        var nv = nvApi.GetSnapshot(CurrentGdiDevice);
        var lut = gpuLut.GetStatus(CurrentGdiDevice);
        var mhc = mhc2.GetStatus(CurrentGdiDevice);
        var mode = DisplayModeService.GetCurrentMode(CurrentGdiDevice);
        var circCfg = store.Preferences.Circadian;
        bool inGame = autoGame.CurrentMatchedProcess != null;
        var (nf, tb, tw, phase) = CircadianService.Evaluate(circCfg, DateTime.Now.TimeOfDay);
        var circ = new CircadianStatus(circCfg.Enabled, circCfg.Enabled && circCfg.PauseInGame && inGame, nf, tb, tw, phase, lastCircadianAppliedAt);
        var heal = new SelfHealStatus(store.Preferences.SelfHealEnabled, store.Preferences.AutoApplyOnStartup,
            lastHealAt, lastHealReason, lastHealProfileName, lastHealMismatches, totalHealCount);
        var (alerts, isGpu43, bw) = LinkHealthEvaluator.Evaluate(mon, monitor.CurrentFeatures, timing, nv, store.Preferences);
        return new(mon, timing, nv, lut, mhc, circ, heal, mode, alerts, isGpu43, bw);
    }

    private async Task PushLinkHealthAsync()
    {
        if (shuttingDown || !CanPost) return;
        try
        {
            var snap = await GetLinkHealthAsync(lifetime.Token);
            PushEvent("link.healthChanged", snap);
        }
        catch { }
    }

    // --- RPC endpoints wired from RpcRouter ---
    public async Task<object> SetGpuVibranceAsync(int level)
    {
        int actual = nvApi.SetDigitalVibrance(CurrentGdiDevice, level);
        var health = await GetLinkHealthAsync(lifetime.Token);
        PushEvent("link.healthChanged", health);
        return new { level = actual, health };
    }

    public async Task<object> SetGpuLutAsync(GpuLutConfig config, bool persistDesktop)
    {
        var status = gpuLut.Apply(CurrentGdiDevice, config);
        if (persistDesktop)
            SetPreferences(store.Preferences with { DesktopGpuLut = status.Config });
        var health = await GetLinkHealthAsync(lifetime.Token);
        PushEvent("link.healthChanged", health);
        return new { gpuLut = status, health };
    }

    public async Task<object> ResetGpuLutAsync(bool persistDesktop)
    {
        var status = gpuLut.Reset(CurrentGdiDevice, resetWarmth: false);
        if (persistDesktop)
            SetPreferences(store.Preferences with { DesktopGpuLut = status.Config });
        var health = await GetLinkHealthAsync(lifetime.Token);
        PushEvent("link.healthChanged", health);
        return new { gpuLut = status, health };
    }

    public async Task<object> SetMhc2SrgbAsync(bool enabled, bool persistDesktop)
    {
        var status = mhc2.SetEnabled(CurrentGdiDevice, enabled);
        if (persistDesktop)
            SetPreferences(store.Preferences with { DesktopMhc2SrgbEnabled = status.Enabled });
        var health = await GetLinkHealthAsync(lifetime.Token);
        PushEvent("link.healthChanged", health);
        return new { mhc2 = status, health };
    }

    public async Task<object> ApplyDisplayModeAsync(int width, int height, int refreshHz, bool gpuStretched)
    {
        var (ok, message) = DisplayModeService.ApplyDynamicMode(CurrentGdiDevice, width, height, refreshHz, gpuStretched);
        if (!ok) throw new PanelException("DISPLAY_MODE_FAILED", message);
        await Task.Delay(350, lifetime.Token);
        await HandleTimingOrPowerChangeAsync("mode_change");
        var health = await GetLinkHealthAsync(lifetime.Token);
        return new { ok, message, health };
    }

    public async Task<object> RestoreNativeDisplayModeAsync()
    {
        var (ok, message) = DisplayModeService.RestoreRegistryMode(CurrentGdiDevice);
        displayModeChangedForGame = false;
        await Task.Delay(350, lifetime.Token);
        await HandleTimingOrPowerChangeAsync("mode_change");
        var health = await GetLinkHealthAsync(lifetime.Token);
        return new { ok, message, health };
    }

    public async Task<object> StartQftTrialAsync(string presetId, int rollbackSeconds)
    {
        var (ok, message, expiresAt) = nvApi.StartQftTrial(CurrentGdiDevice, presetId,
            store.Preferences.ExperimentalTimingUnlocked, rollbackSeconds);
        await Task.Delay(500, lifetime.Token);
        var health = await GetLinkHealthAsync(lifetime.Token);
        PushEvent("link.healthChanged", health);
        return new { ok, message, expiresAt, health };
    }

    public async Task<object> ConfirmQftTrialAsync(bool saveToDriver)
    {
        var (ok, message) = nvApi.ConfirmQftTrial(CurrentGdiDevice, saveToDriver);
        await HandleTimingOrPowerChangeAsync("qft_confirm");
        var health = await GetLinkHealthAsync(lifetime.Token);
        PushEvent("link.healthChanged", health);
        return new { ok, message, health };
    }

    public async Task<object> RevertQftTrialAsync()
    {
        var (ok, message) = nvApi.RevertQftTrial(CurrentGdiDevice);
        await Task.Delay(400, lifetime.Token);
        await HandleTimingOrPowerChangeAsync("qft_revert");
        var health = await GetLinkHealthAsync(lifetime.Token);
        PushEvent("link.healthChanged", health);
        return new { ok, message, health };
    }

    public async Task<object> SetCircadianConfigAsync(CircadianConfig config)
    {
        SetPreferences(store.Preferences with { Circadian = config });
        await EvaluateCircadianAsync(force: true);
        var health = await GetLinkHealthAsync(lifetime.Token);
        PushEvent("link.healthChanged", health);
        return new { circadian = health.Circadian, preferences = store.Preferences, health };
    }

    public async Task<MonitorFeatures> ResetBlackLevelAsync()
    {
        var snap = new ProfileSnapshot { BlackLevelRed = 50, BlackLevelGreen = 50, BlackLevelBlue = 50 };
        var res = await hardware.Write(() => monitor.ApplySnapshotAsync(snap, "write_verify", lifetime.Token), exclusive: true, lifetime.Token);
        return res.Features;
    }

    public async Task<LinkHealthSnapshot> TriggerSelfHealNowAsync(string reason)
    {
        await RunSelfHealAsync(reason, startupCheck: false, lifetime.Token);
        return await GetLinkHealthAsync(lifetime.Token);
    }

    public ProfileGpuExtensions CaptureCurrentGpuExtensions() => new(
        nvApi.GetDigitalVibrance(CurrentGdiDevice),
        gpuLut.CurrentConfig.IsIdentity ? null : gpuLut.CurrentConfig,
        mhc2.IsEnabled ? true : null);
}
