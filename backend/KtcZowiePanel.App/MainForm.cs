using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;
using Microsoft.Win32;

namespace KtcZowiePanel.App;

internal sealed partial class MainForm : Form, IProfileGpu
{
    private static readonly Color Canvas = Color.FromArgb(238, 242, 247);
    private static readonly HashSet<string> ShellWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"
    };

    private readonly IMonitorController monitor;
    private readonly ProfileStore store;
    private readonly HardwareSession hardware;
    private readonly CancellationTokenSource lifetime = new();
    private readonly GlobalHotkeyService keys;
    private readonly AutoGameModeService autoGame;
    private readonly HudOverlayForm hud = new();
    private readonly TrayController tray;
    private readonly RpcRouter router;
    private readonly Icon artwork;
    private bool started, exitRequested, shuttingDown, readyToClose, isFocused, lastForegroundWasGameOrFullscreen;
    private string? activeSyncProfileId;
    private long ddcQuietUntilTick;
    private int physicalSlotSeq;
    private nint foregroundHook;
    private uint lastForegroundPid;
    private readonly ForegroundWinEventProc foregroundCallback;
    private readonly System.Windows.Forms.Timer resumeSyncTimer = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer switchCooldownTimer = new() { Interval = 3800 };
    private readonly System.Windows.Forms.Timer boundsSaveTimer = new() { Interval = 600 };
    public bool PreviewActive => hardware.PreviewActive;
    public string? ApplyingProfileId => activeSyncProfileId;
    public bool IsWindowMaximized => WindowState == FormWindowState.Maximized;

    public MainForm(IMonitorController monitor, ProfileStore store)
    {
        this.monitor = monitor;
        this.store = store;
        hardware = new(monitor, store, this);
        Text = "KTC 25M1 · Z-DECK";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Canvas;
        MinimumSize = new Size(960, 640);
        Size = ResolveInitialSize(store.Preferences);
        Padding = Padding.Empty;
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("KtcZDeck.ico")!;
        using var source = new Icon(resource, 48, 48);
        Icon = artwork = (Icon)source.Clone();
        InitializeBrowserSurface();
        keys = new(action => _ = HotkeyAsync(action));
        tray = new(artwork, store, this);
        autoGame = new(store, ApplyAutoGameProfileAsync,
            GameSwitched, tray.Report, GetQuietRemainingMs);
        InitializeDisplayPro();
        if (monitor is MonitorController concrete)
        {
            concrete.ShouldSuppressModeCascade = mode =>
                store.Preferences.SyncPhysicalSlots && !PreviewActive && store.FindByDisplayMode(mode) != null;
        }
        router = new(monitor, store, hardware, autoGame, keys, this, lifetime.Token);
        boundsSaveTimer.Tick += (_, _) =>
        {
            boundsSaveTimer.Stop();
            PersistWindowSize();
        };
        hardware.PreviewChanged += OnPreviewChanged;
        monitor.StateChanged += StateChanged;
        monitor.ConnectionChanged += ConnectionChanged;
        monitor.BusLogAdded += BusLogAdded;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        foregroundCallback = (_, _, hwnd, _, _, _, _) => OnForegroundChanged(hwnd);
        resumeSyncTimer.Tick += (_, _) =>
        {
            resumeSyncTimer.Stop();
            int remaining = GetQuietRemainingMs();
            if (remaining > 0)
            {
                resumeSyncTimer.Interval = Math.Max(100, remaining);
                resumeSyncTimer.Start();
                return;
            }
            UpdatePolling();
        };
        switchCooldownTimer.Tick += (_, _) =>
        {
            switchCooldownTimer.Stop();
            int remaining = GetQuietRemainingMs();
            if (remaining > 0)
            {
                switchCooldownTimer.Interval = Math.Max(100, remaining);
                switchCooldownTimer.Start();
                return;
            }
            UpdatePolling();
        };
    }

    public void Start(bool hidden)
    {
        started = true;
        monitor.SetPollingMode("paused");
        TopMost = store.Preferences.AlwaysOnTop;
        StartupManager.SyncIfEnabled(store.Preferences.LaunchAtStartup);
        foregroundHook = SetWinEventHook(3, 3, 0, foregroundCallback, 0, 0, 0);
        _ = InitializeMonitorAsync();
        try
        {
            var conflicts = keys.Register(store.Hotkeys, lenient: true);
            if (conflicts.Length > 0) tray.Report(string.Join(Environment.NewLine, conflicts.Select(c => c.Reason)));
        }
        catch (Exception ex) { tray.Report($"热键初始化异常：{ex.Message}"); }
        if (!hidden) ShowPanel();
        UpdatePolling();
    }

    internal int GetQuietRemainingMs() => (int)Math.Max(0, ddcQuietUntilTick - Environment.TickCount64);

    internal void ExtendDdcQuiet(int durationMs)
    {
        if (shuttingDown) return;
        long target = Environment.TickCount64 + Math.Max(0, durationMs);
        if (target > ddcQuietUntilTick) ddcQuietUntilTick = target;
        if (!started) return;
        monitor.SetPollingMode("paused");
        int remaining = GetQuietRemainingMs();
        if (remaining > 0)
        {
            switchCooldownTimer.Stop();
            switchCooldownTimer.Interval = Math.Max(100, remaining);
            switchCooldownTimer.Start();
        }
    }

    private static Size ResolveInitialSize(AppPreferences prefs)
    {
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        int w = prefs.WindowWidth is >= 960 and <= 3840 ? prefs.WindowWidth.Value : 1180;
        int h = prefs.WindowHeight is >= 640 and <= 2160 ? prefs.WindowHeight.Value : 760;
        return new Size(Math.Min(w, Math.Max(960, work.Width - 40)), Math.Min(h, Math.Max(640, work.Height - 40)));
    }

    private void PersistWindowSize()
    {
        if (shuttingDown || !started || WindowState != FormWindowState.Normal || !Visible) return;
        int w = Math.Max(MinimumSize.Width, Width);
        int h = Math.Max(MinimumSize.Height, Height);
        if (store.Preferences.WindowWidth == w && store.Preferences.WindowHeight == h) return;
        try { store.SavePreferences(store.Preferences with { WindowWidth = w, WindowHeight = h }); }
        catch (Exception ex) { AppLogger.Warn("Window", $"Failed to persist window size: {ex.Message}"); }
    }

    internal void PushHostStateSync()
    {
        if (shuttingDown || !CanPost) return;
        PushEvent("host.stateSync", new
        {
            monitor = monitor.CurrentMonitor,
            features = monitor.CurrentFeatures,
            telemetry = monitor.CurrentTelemetry,
            profiles = store.Profiles,
            activeProfileId = store.ActiveProfileId,
            applyingProfileId = activeSyncProfileId,
            currentMatchedProcess = autoGame.CurrentMatchedProcess,
            previewActive = hardware.PreviewActive,
            previewLabel = hardware.PreviewLabel,
            recentLogs = monitor.GetRecentLogs(),
            isMaximized = IsWindowMaximized
        });
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => OnUiThread(() =>
    {
        AppLogger.Info("Display", "DisplaySettingsChanged -> extending DDC quiet window (4000ms) and checking RAM self-heal.");
        ExtendDdcQuiet(4000);
        _ = HandleTimingOrPowerChangeAsync("display_settings_changed");
    });

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        OnUiThread(() =>
        {
            AppLogger.Info("Power", "System resumed from sleep -> extending DDC quiet window (4500ms) and scheduling rediscover + RAM self-heal.");
            ExtendDdcQuiet(4500);
            (monitor as MonitorController)?.RequestRediscover();
            _ = HandleTimingOrPowerChangeAsync("power_resume");
        });
    }

    private void OnPreviewChanged(bool active, string? label)
    {
        PushEvent("profiles.previewChanged", new { previewActive = active, previewLabel = label });
        _ = PushLinkHealthAsync();
        if (!active && !Visible) ScheduleTrayTrim();
    }

    private async Task InitializeMonitorAsync()
    {
        try
        {
            await hardware.Run(async () =>
            {
                await Task.Run(() => monitor.InitializeAsync(lifetime.Token));
                return true;
            }, exclusive: true, lifetime.Token);
            if (!shuttingDown)
            {
                tray.UpdateIdentity(monitor.CurrentMonitor);
                if (monitor.CurrentMonitor.DdcAvailable)
                {
                    var matched = store.FindByDisplayMode(monitor.CurrentFeatures.DisplayMode);
                    // Preserve a saved non-slot active profile (e.g. builtin-desktop) if current hardware matches its brightness/contrast/mode closely,
                    // otherwise reflect the hardware slot only when no non-slot desktop profile is active.
                    var existingActive = store.ActiveProfileId != null ? store.Profiles.FirstOrDefault(p => p.Id == store.ActiveProfileId) : null;
                    var resolved = existingActive != null && existingActive.Slot == null
                        ? existingActive
                        : matched;
                    if (existingActive != null && existingActive.Id == resolved?.Id)
                        hardware.ResumeBlackOwnership(existingActive);
                    store.SetActive(resolved?.Id);
                    PushEvent("profiles.activeChanged", new
                    {
                        activeProfileId = resolved?.Id,
                        profileName = resolved?.Name,
                        displayMode = monitor.CurrentFeatures.DisplayMode,
                        source = "manual_sync",
                        syncing = false
                    });
                }
                OnUiThread(() =>
                {
                    try { autoGame.Refresh(evaluateNow: true, applyDesktopIfOnDesktop: false); }
                    catch (Exception ex) { AppLogger.Error("AutoGame", "Startup refresh failed", ex); tray.Report(ex.Message); }
                    UpdatePolling();
                    PushHostStateSync();
                    _ = OnMonitorInitializedDisplayProAsync();
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!shuttingDown) tray.Report(ex.Message); }
    }

    public void ShowPanel()
    {
        if (shuttingDown) return;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        if (!Visible) Show();
        Activate();
        SetForegroundWindow(Handle);
    }

    private void OnForegroundChanged(nint hwnd)
    {
        if (!started || shuttingDown || hwnd == 0) return;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == lastForegroundPid) return;
        lastForegroundPid = pid;
        bool isSelf = pid == (uint)Environment.ProcessId;
        bool nowFullscreen = !isSelf && IsExclusiveFullscreenRunning();
        bool nowGame = !isSelf && autoGame.IsRuleProcessWindow(hwnd);
        // Only engage the 3.8s DP DSC link-training guard when entering/leaving games or fullscreen windows;
        // normal desktop window switches (e.g. browser <-> Z-Deck) stay responsive without freezing active polling.
        bool needsQuiet = nowGame || nowFullscreen || lastForegroundWasGameOrFullscreen;
        lastForegroundWasGameOrFullscreen = nowGame || nowFullscreen;
        if (needsQuiet)
        {
            AppLogger.Info("Guard", $"Foreground game/fullscreen transition (game={nowGame}, fullscreen={nowFullscreen}) -> 3800ms DDC quiet.");
            ExtendDdcQuiet(3800);
        }
    }

    private void UpdatePolling()
    {
        if (!started) return;
        string prevMode = monitor.CurrentTelemetry.PollingMode;
        string nextMode;
        if (shuttingDown || !store.Preferences.OsdSyncEnabled || GetQuietRemainingMs() > 0)
        {
            nextMode = "paused";
        }
        else if (Visible && WindowState != FormWindowState.Minimized && isFocused && !IsExclusiveFullscreenRunning())
        {
            nextMode = "active";
        }
        else
        {
            // When panel is in background/tray (including steady-state fullscreen CS2 after link-training guard),
            // use "idle" mode which performs ONLY one lightweight 0xDC read every 1.2s so physical 1/2/3 buttons work in-game.
            nextMode = store.Preferences.SyncPhysicalSlots ? "idle" : "paused";
        }
        monitor.SetPollingMode(nextMode);
        if (nextMode != prevMode && CanPost)
            PushEvent("monitor.connectionChanged", new MonitorConnectionChangedEventArgs(monitor.CurrentMonitor, monitor.CurrentTelemetry));
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        isFocused = true;
        if (!started || shuttingDown) return;
        // Respect any active DP link-retraining quiet window, otherwise resume active polling briskly (250ms).
        int delay = Math.Max(250, GetQuietRemainingMs());
        resumeSyncTimer.Stop();
        resumeSyncTimer.Interval = delay;
        resumeSyncTimer.Start();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        isFocused = false;
        resumeSyncTimer.Stop();
        if (!started || shuttingDown) return;
        UpdatePolling();
    }

    private bool IsExclusiveFullscreenRunning()
    {
        try
        {
            // QUNS_BUSY = 2 (often returned for FSO/DX12/Vulkan fullscreen), QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4
            if (SHQueryUserNotificationState(out int state) == 0 && state is 2 or 3 or 4)
                return true;

            nint fg = AutoGameModeService.GetForegroundWindow();
            if (fg == 0 || fg == Handle) return false;
            var className = new StringBuilder(64);
            if (GetClassName(fg, className, className.Capacity) > 0 && ShellWindowClasses.Contains(className.ToString()))
                return false;

            // Detect borderless fullscreen games covering the full monitor bounds without a window caption.
            int style = GetWindowLong(fg, -16); // GWL_STYLE
            if ((style & 0x00C00000) == 0 && GetWindowRect(fg, out var rect)) // !WS_CAPTION
            {
                var bounds = Screen.FromHandle(fg).Bounds;
                if (rect.Left <= bounds.Left && rect.Top <= bounds.Top &&
                    rect.Right >= bounds.Right && rect.Bottom >= bounds.Bottom)
                    return true;
            }
            return false;
        }
        catch { return false; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdatePolling();
        if (!started || shuttingDown) return;
        if (Visible)
        {
            CancelTrayTrimAndSync();
            _ = EnsureBrowserAsync();
        }
        else
        {
            ScheduleTrayTrim();
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!started || shuttingDown) return;
        // Minimize keeps the window on the taskbar; closing hides to tray when CloseToTray is enabled.
        UpdatePolling();
        PushEvent("window.stateChanged", new { maximized = IsWindowMaximized });
        if (WindowState == FormWindowState.Normal && Visible)
        {
            boundsSaveTimer.Stop();
            boundsSaveTimer.Start();
        }
    }

    public void SetPreferences(AppPreferences next)
    {
        var old = store.Preferences;
        bool startupChanged = old.LaunchAtStartup != next.LaunchAtStartup;
        bool autoEnabledChanged = old.AutoGameModeEnabled != next.AutoGameModeEnabled;
        bool desktopChanged = old.DefaultDesktopProfileId != next.DefaultDesktopProfileId;
        if (startupChanged) StartupManager.SetEnabled(next.LaunchAtStartup);
        try
        {
            store.SavePreferences(next);
            TopMost = next.AlwaysOnTop;
            if (next.OsdSyncEnabled != old.OsdSyncEnabled || next.SyncPhysicalSlots != old.SyncPhysicalSlots) UpdatePolling();
            if (autoEnabledChanged) autoGame.Refresh(evaluateNow: next.AutoGameModeEnabled, applyDesktopIfOnDesktop: false);
            else if (desktopChanged) autoGame.Refresh(evaluateNow: false);
            if (old.Circadian != next.Circadian) _ = EvaluateCircadianAsync(force: true);
            if (old.SelfHealEnabled != next.SelfHealEnabled || old.AutoApplyOnStartup != next.AutoApplyOnStartup ||
                old.DesktopRefreshHz != next.DesktopRefreshHz || old.ExperimentalTimingUnlocked != next.ExperimentalTimingUnlocked ||
                old.Circadian != next.Circadian)
                _ = PushLinkHealthAsync();
        }
        catch
        {
            if (startupChanged) StartupManager.SetEnabled(old.LaunchAtStartup);
            if (store.Preferences != old)
            {
                store.SavePreferences(old);
                TopMost = old.AlwaysOnTop;
                UpdatePolling();
                if (autoEnabledChanged || desktopChanged) autoGame.Refresh(evaluateNow: false);
            }
            throw;
        }
    }

    public void NotifyManualDisplayModeChanged(int mode)
    {
        autoGame.NotifyManualSelection();
        // When user switches 0xDC directly via the sidebar dropdown, clear any mismatched active profile badge.
        var current = store.ActiveProfileId != null ? store.Profiles.FirstOrDefault(p => p.Id == store.ActiveProfileId) : null;
        if (current != null)
        {
            var matchedSlot = store.FindByDisplayMode(mode);
            if (matchedSlot?.Id != current.Id)
            {
                store.SetActive(null);
                PushEvent("profiles.activeChanged", new
                {
                    activeProfileId = (string?)null,
                    profileName = (string?)null,
                    displayMode = mode,
                    source = "manual_mode",
                    syncing = false
                });
            }
        }
    }

    public void ControlWindow(string command)
    {
        switch (command)
        {
            case "minimize": WindowState = FormWindowState.Minimized; break;
            case "maximize":
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                break;
            case "hide_to_tray": Hide(); break;
            case "close": BeginInvoke(Close); break;
            case "toggle_topmost": SetPreferences(store.Preferences with { AlwaysOnTop = !TopMost }); break;
            case "start_drag":
                StartNcDrag(2); // HTCAPTION
                break;
            case "resize_left": StartNcDrag(10); break;
            case "resize_right": StartNcDrag(11); break;
            case "resize_top": StartNcDrag(12); break;
            case "resize_top_left": StartNcDrag(13); break;
            case "resize_top_right": StartNcDrag(14); break;
            case "resize_bottom": StartNcDrag(15); break;
            case "resize_bottom_left": StartNcDrag(16); break;
            case "resize_bottom_right": StartNcDrag(17); break;
            default: throw PanelException.Invalid($"未知窗口命令：{command}");
        }
    }

    private void StartNcDrag(int hitTest)
    {
        BeginInvoke(() =>
        {
            if (MouseButtons != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, 0x00A1, new IntPtr(hitTest), 0); // WM_NCLBUTTONDOWN
        });
    }

    public async Task<ApplySnapshotResult> ApplyProfileAsync(string id, bool showHud)
    {
        var profile = store.Get(id);
        autoGame.NotifyManualSelection();
        bool isGame = HardwareSession.IsGameProfile(profile.GameTag, profile.Slot);
        var result = await hardware.ApplyAsync(id, lifetime.Token, beforeDdc: () => ApplyProfileDisplayMode(isGame));
        if (!isGame) _ = EvaluateCircadianAsync(force: true);
        PushEvent("profiles.activeChanged", new
        {
            activeProfileId = store.ActiveProfileId,
            profileName = profile.Name,
            displayMode = result.Features.DisplayMode,
            source = "profile_apply",
            syncing = false
        });
        if (showHud) ShowHud(profile.Name, result.Mismatches.Count == 0 ? "配置已应用并回读" : $"{result.Mismatches.Count} 项未通过硬件核验");
        _ = PushLinkHealthAsync();
        return result;
    }

    public async Task SyncNowAsync()
    {
        var result = await hardware.Run(() => monitor.SyncAllAsync(true, lifetime.Token), exclusive: true, lifetime.Token);
        if (!result.Monitor.DdcAvailable || !result.Monitor.IsKtc25M1)
            throw new PanelException("MONITOR_NOT_FOUND", "未连接可访问的 KTC 25M1。");
        ShowHud("OSD SYNC", result.Telemetry.SyncState == "synced" ? "已读取显示器当前设置" : "部分寄存器未能读取");
    }

    private void GameSwitched(string? processName, DisplayProfile profile, int mismatches, bool showHud)
    {
        var detail = processName ?? "已返回桌面";
        if (mismatches > 0) detail += $" · {mismatches} 项未通过核验";
        if (showHud) ShowHud(profile.Name, detail);
        PushEvent("autogame.switched", new { processName, profileId = profile.Id, profileName = profile.Name });
        PushEvent("profiles.activeChanged", new
        {
            activeProfileId = profile.Id,
            profileName = profile.Name,
            displayMode = monitor.CurrentFeatures.DisplayMode,
            source = "autogame",
            syncing = false
        });
    }

    private async Task HotkeyAsync(string action)
    {
        if (shuttingDown) return;
        string summary;
        try
        {
            switch (action)
            {
                case "toggle_window":
                    if (Visible && AutoGameModeService.GetForegroundWindow() == Handle) Hide(); else ShowPanel();
                    summary = Visible ? "已打开面板" : "已隐藏到托盘";
                    break;
                case "sync_now":
                    await SyncNowAsync(); summary = "已读取 OSD"; break;
                case "apply_gamer1": case "apply_gamer2": case "apply_gamer3": case "cycle_gamer_slots":
                {
                    var slots = store.Profiles.Where(p => p.Slot != null).OrderBy(p => p.Slot, StringComparer.Ordinal).ToArray();
                    var profile = action == "cycle_gamer_slots" && slots.Length > 0
                        ? slots[(Array.FindIndex(slots, p => p.Id == store.ActiveProfileId) + 1) % slots.Length]
                        : slots.FirstOrDefault(p => "apply_" + p.Slot == action);
                    if (profile == null) throw PanelException.Invalid("该 Gamer 槽位尚未绑定配置。");
                    var result = await ApplyProfileAsync(profile.Id, true);
                    summary = result.Mismatches.Count == 0 ? profile.Name : $"{profile.Name} · {result.Mismatches.Count} 项未通过核验";
                    break;
                }
                default:
                {
                    var result = await hardware.Write(() =>
                    {
                        var f = monitor.CurrentFeatures;
                        int step = action.EndsWith("_down", StringComparison.Ordinal) ? -5 : 5;
                        int alignedBeq = ((f.BlackEqualizer + 2) / 5) * 5;
                        return action switch
                        {
                            "brightness_up" or "brightness_down" => monitor.SetFeatureAsync("brightness", Math.Clamp(f.Brightness + step, 0, 100), lifetime.Token),
                            "black_eq_up" or "black_eq_down" => monitor.SetFeatureAsync("blackEqualizer", Math.Clamp(alignedBeq + step, 0, 100), lifetime.Token),
                            "toggle_mprt" => monitor.SetFeatureAsync("mprt", !f.Mprt, lifetime.Token),
                            _ => throw PanelException.Invalid($"未知快捷键动作：{action}")
                        };
                    }, exclusive: true, lifetime.Token);
                    string label = result.Key switch { "brightness" => "亮度", "blackEqualizer" => "暗部平衡", _ => "MPRT (低亮插黑)" };
                    string value = result.ActualValue switch { true => "ON", false => "OFF", var n => n.ToString() ?? "—" };
                    summary = result.Accepted ? $"{label} · {value}" : $"{label} · {value}（硬件锁定）";
                    ShowHud(label, result.Accepted ? value : $"{value} · 硬件拒绝修改",
                        result.ActualValue is int nValue ? nValue / 100d : null);
                    break;
                }
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { summary = ex.Message; ShowHud("快捷键未完成", summary); }
        PushEvent("hotkey.triggered", new { action, summary });
    }

    public void ShowHud(string title, string subtitle, double? fraction = null, bool force = false)
    {
        if (shuttingDown || (!force && !store.Preferences.HudToastEnabled)) return;
        // Never pop a WinForms overlay on top of exclusive or borderless fullscreen games.
        if (!force && IsExclusiveFullscreenRunning()) return;
        hud.Toast(title, subtitle, store.Preferences, fraction);
    }

    private void StateChanged(object? sender, MonitorStateChangedEventArgs e)
    {
        PushEvent("monitor.stateChanged", e);
        if (e.Source == "osd_external" && e.ChangedKeys.Contains("displayMode", StringComparer.Ordinal))
        {
            int mode = e.Features.DisplayMode;
            OnUiThread(() => _ = HandlePhysicalDisplayModeChanged(mode));
        }
    }

    private async Task HandlePhysicalDisplayModeChanged(int displayMode)
    {
        if (shuttingDown) return;
        int seq = ++physicalSlotSeq;
        if (PreviewActive)
        {
            try { await hardware.Run(async () => { await hardware.DiscardForHardwareChangeAsync(); return true; }, exclusive: true, lifetime.Token); }
            catch (Exception ex) { if (!shuttingDown) tray.Report(ex.Message); return; }
            if (seq != physicalSlotSeq || shuttingDown) return;
            ShowHud("预览已结束", $"已通过物理按键切至模式 {displayMode}");
        }
        autoGame.NotifyManualSelection();
        var matched = store.FindByDisplayMode(displayMode);
        store.SetActive(matched?.Id);
        bool willSync = matched != null && store.Preferences.SyncPhysicalSlots;
        activeSyncProfileId = willSync && matched != null ? matched.Id : null;
        AppLogger.Info("PhysicalSync", $"External 0xDC -> #{displayMode} (matched={matched?.Name ?? "none"}, willSync={willSync})");
        PushEvent("profiles.activeChanged", new
        {
            activeProfileId = matched?.Id,
            profileName = matched?.Name,
            displayMode,
            source = "osd_external",
            syncing = willSync
        });
        if (willSync && matched != null)
            _ = SyncPhysicalSlotAsync(seq, matched.Id, displayMode);
    }

    private async Task SyncPhysicalSlotAsync(int seq, string profileId, int expectedDisplayMode)
    {
        string? completedName = null;
        bool succeeded = false;
        try
        {
            await Task.Delay(180, lifetime.Token);
            if (seq != physicalSlotSeq || shuttingDown || PreviewActive) return;
            if (monitor.CurrentFeatures.DisplayMode != expectedDisplayMode) return;
            var profile = store.Get(profileId);
            var result = await hardware.ApplyToCurrentModeAsync(profileId, expectedDisplayMode, lifetime.Token);
            if (seq != physicalSlotSeq || shuttingDown) return;
            completedName = profile.Name;
            succeeded = true;
            _ = PushLinkHealthAsync();
            ShowHud(profile.Name, result.Mismatches.Count == 0
                ? $"物理玩家 {expectedDisplayMode} · 已自动同步软件预设"
                : $"物理玩家 {expectedDisplayMode} · {result.Mismatches.Count} 项受硬件限制");
        }
        catch (OperationCanceledException)
        {
            AppLogger.Info("PhysicalSync", $"Cancelled slot #{expectedDisplayMode} sync (superseded or shutdown).");
        }
        catch (PanelException ex) when (ex.Code == "PREVIEW_ACTIVE")
        {
            AppLogger.Info("PhysicalSync", $"Deferred slot #{expectedDisplayMode} sync because preview is active.");
        }
        catch (Exception ex)
        {
            AppLogger.Error("PhysicalSync", $"Failed slot #{expectedDisplayMode} sync", ex);
            if (!shuttingDown) tray.Report($"同步物理槽位失败：{ex.Message}");
        }
        finally
        {
            // Always clear syncing state for the latest sequence so the toolbar slot buttons can never get stuck spinning.
            if (seq == physicalSlotSeq && !shuttingDown)
            {
                activeSyncProfileId = null;
                PushEvent("profiles.activeChanged", new
                {
                    activeProfileId = store.ActiveProfileId,
                    profileName = succeeded ? completedName : null,
                    displayMode = monitor.CurrentFeatures.DisplayMode,
                    source = succeeded ? "physical_sync" : "physical_sync_end",
                    syncing = false
                });
            }
        }
    }

    private void BusLogAdded(object? sender, BusLogEntry e)
    {
        if (Visible && isFocused) PushEvent("bus.log", e);
    }

    private void ConnectionChanged(object? sender, MonitorConnectionChangedEventArgs e) => OnUiThread(() =>
    {
        tray.UpdateIdentity(e.Monitor);
        PushEvent("monitor.connectionChanged", e);
        bool nowConnected = e.Monitor.Connected && e.Monitor.DdcAvailable;
        if (wasDisconnected && nowConnected)
            _ = HandleTimingOrPowerChangeAsync("reconnect");
        wasDisconnected = !nowConnected;
    });

    private void PushEvent(string name, object payload)
    {
        var timestamp = DateTimeOffset.UtcNow;
        OnUiThread(() =>
        {
            if (CanPost) PostJson(JsonSerializer.Serialize(new { kind = "event", @event = name, timestamp, payload }, PanelJson.Wire));
        });
    }

    internal void OnUiThread(Action action)
    {
        if (IsDisposed || Disposing || !IsHandleCreated || shuttingDown) return;
        try
        {
            if (InvokeRequired) BeginInvoke(() => { if (!shuttingDown && !IsDisposed) action(); });
            else action();
        }
        catch (InvalidOperationException) when (IsDisposed || Disposing || !IsHandleCreated) { }
    }

    public void RequestExit() { exitRequested = true; Close(); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (readyToClose) return;
        if (e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
        {
            if (PreviewActive)
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    Task.Run(() => hardware.RevertAsync(cts.Token)).Wait(TimeSpan.FromSeconds(3));
                }
                catch { }
            }
            return;
        }
        e.Cancel = true;
        if (!exitRequested && e.CloseReason == CloseReason.UserClosing && store.Preferences.CloseToTray)
        {
            Hide();
            return;
        }
        if (!shuttingDown) BeginInvoke(FinishClosingAsync);
    }

    private async void FinishClosingAsync()
    {
        if (shuttingDown) return;
        shuttingDown = true;
        lifetime.Cancel();
        UpdatePolling();
        if (PreviewActive)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await hardware.RevertAsync(timeout.Token); }
            catch (Exception ex)
            {
                MessageBox.Show($"退出前未能还原预览：{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        readyToClose = true;
        Close();
    }

    private int ResizeEdge => Math.Max(5, LogicalToDeviceUnits(6));
    protected override CreateParams CreateParams
    {
        get
        {
            var value = base.CreateParams;
            value.Style |= 0x00040000 | 0x00020000 | 0x00010000; // THICKFRAME, MINIMIZEBOX, MAXIMIZEBOX
            return value;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Pure macOS-like borderless Win11 frame: light shadow, native rounded corners, no harsh DWM border line (DWMWA_COLOR_NONE).
        int dark = 0, corner = 2, border = unchecked((int)0xFFFFFFFE);
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        DwmSetWindowAttribute(Handle, 33, ref corner, 4);
        DwmSetWindowAttribute(Handle, 34, ref border, 4);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x007E) // WM_DISPLAYCHANGE
        {
            ExtendDdcQuiet(4000);
            _ = HandleTimingOrPowerChangeAsync("wm_displaychange");
        }
        if (m.Msg == 0x0024) // WM_GETMINMAXINFO: clamp maximized bounds to monitor work area so taskbar is never covered.
        {
            var mon = MonitorFromWindow(Handle, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (mon != 0)
            {
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(mon, ref info))
                {
                    var mmi = Marshal.PtrToStructure<MINMAXINFO>(m.LParam);
                    mmi.ptMaxPosition.X = info.rcWork.Left - info.rcMonitor.Left;
                    mmi.ptMaxPosition.Y = info.rcWork.Top - info.rcMonitor.Top;
                    mmi.ptMaxSize.X = info.rcWork.Right - info.rcWork.Left;
                    mmi.ptMaxSize.Y = info.rcWork.Bottom - info.rcWork.Top;
                    Marshal.StructureToPtr(mmi, m.LParam, true);
                    m.Result = 0;
                    return;
                }
            }
        }
        if (m.Msg == 0x0083 && m.WParam != 0) { m.Result = 0; return; } // WM_NCCALCSIZE
        if (m.Msg == 0x0084 && WindowState == FormWindowState.Normal)
        {
            long pos = m.LParam.ToInt64();
            var p = PointToClient(new Point((short)(pos & 0xffff), (short)((pos >> 16) & 0xffff)));
            int edge = ResizeEdge;
            bool left = p.X < edge, right = p.X >= ClientSize.Width - edge;
            bool top = p.Y < edge, bottom = p.Y >= ClientSize.Height - edge;
            int hit = top ? (left ? 13 : right ? 14 : 12) : bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : right ? 11 : 0;
            if (hit != 0) { m.Result = hit; return; }
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            shuttingDown = true;
            lifetime.Cancel();
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            hardware.PreviewChanged -= OnPreviewChanged;
            monitor.StateChanged -= StateChanged;
            monitor.ConnectionChanged -= ConnectionChanged;
            monitor.BusLogAdded -= BusLogAdded;
            if (foregroundHook != 0) { UnhookWinEvent(foregroundHook); foregroundHook = 0; }
            resumeSyncTimer.Stop();
            resumeSyncTimer.Dispose();
            switchCooldownTimer.Stop();
            switchCooldownTimer.Dispose();
            boundsSaveTimer.Stop();
            boundsSaveTimer.Dispose();
            trayTrimTimer.Stop();
            trayTrimTimer.Dispose();
            DisposeDisplayPro();
            DisposeBrowserSurface();
            autoGame.Dispose(); keys.Dispose(); tray.Dispose(); hud.Dispose();
            lifetime.Dispose();
            artwork.Dispose();
        }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X; public int Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    private delegate void ForegroundWinEventProc(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd, uint message, nint wparam, nint lparam);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWinEventHook(uint min, uint max, nint module, ForegroundWinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder name, int maxCount);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(nint monitor, ref MONITORINFO info);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
}
