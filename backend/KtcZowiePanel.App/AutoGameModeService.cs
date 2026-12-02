using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KtcZowiePanel.App;

internal sealed class AutoGameModeService : IDisposable
{
    private sealed record Target(string? ProcessName, string? ProfileId);
    private readonly ProfileStore store;
    private readonly Func<string, Func<bool>, Task<int>> apply;
    private readonly Action<string?, DisplayProfile, int> switched;
    private readonly Action<string> report;
    private readonly Func<int> getQuietRemainingMs;
    private readonly WinEventCallback callback;
    private readonly System.Windows.Forms.Timer debounce = new();
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "LockApp.exe", "LogonUI.exe", "StartMenuExperienceHost.exe", "ShellExperienceHost.exe",
        "SearchHost.exe", "SearchApp.exe", "TextInputHost.exe"
    };
    private nint hook;
    private Target? candidate;
    private Target? matched;
    private bool due, applying, disposed, manualOverride;
    public string? CurrentMatchedProcess => matched?.ProcessName;

    public AutoGameModeService(ProfileStore store, Func<string, Func<bool>, Task<int>> apply,
        Action<string?, DisplayProfile, int> switched, Action<string> report, Func<int>? getQuietRemainingMs = null)
    {
        this.store = store;
        this.apply = apply;
        this.switched = switched;
        this.report = report;
        this.getQuietRemainingMs = getQuietRemainingMs ?? (() => 0);
        callback = (_, _, window, _, _, _, _) =>
        {
            try { Observe(window); }
            catch (Exception ex) { report(ex.Message); }
        };
        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            due = true;
            _ = ApplyDueAsync();
        };
    }

    // Call when the user explicitly selects a profile (UI click, tray, hotkey, or physical 1/2/3 button).
    // Preserves the user's choice within the current context until the foreground transitions to a different context (Desktop <-> Game or Game A <-> Game B).
    public void NotifyManualSelection()
    {
        if (disposed) return;
        CancelPending();
        manualOverride = true;
        // Anchor matched context to desktop if nothing has been matched yet so desktop window switches don't overwrite the manual pick.
        matched ??= new Target(null, store.Preferences.DefaultDesktopProfileId);
    }

    // Install on the WinForms message thread. WINEVENT_OUTOFCONTEXT delivers callbacks on this thread.
    // evaluateNow=true is used on startup and when toggling AutoGameMode / DefaultDesktopProfile;
    // rule/profile edits pass evaluateNow=false so editing settings does not forcibly overwrite the current monitor state.
    public void Refresh(bool evaluateNow = true)
    {
        if (disposed) return;
        CancelPending();
        if (!store.Preferences.AutoGameModeEnabled)
        {
            RemoveHook();
            matched = null;
            manualOverride = false;
            return;
        }
        if (hook == 0)
        {
            const uint foreground = 3;
            hook = SetWinEventHook(foreground, foreground, 0, callback, 0, 0, 0);
            if (hook == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "无法监听前台窗口切换。");
        }
        if (evaluateNow)
        {
            manualOverride = false;
            Observe(GetForegroundWindow(), allowSelfAsDesktop: true, overrideDelayMs: 350, forceEvaluate: true);
        }
    }

    private void CancelPending()
    {
        debounce.Stop();
        candidate = null;
        due = false;
    }

    private static bool SameContext(Target? a, Target? b) =>
        a != null && b != null && string.Equals(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase);

    private void Observe(nint window, bool allowSelfAsDesktop = false, int? overrideDelayMs = null, bool forceEvaluate = false)
    {
        if (disposed || hook == 0) return;
        // Older events may have been queued while the foreground switched several times.
        if (!allowSelfAsDesktop && window != GetForegroundWindow()) return;
        var app = Identify(window, "", allowSelf: allowSelfAsDesktop);
        if (app == null || Ignored.Contains(app.ProcessName))
        {
            if (!allowSelfAsDesktop) { CancelPending(); return; }
            app = new RunningApp("<desktop>", "", "");
        }
        AutoGameRule? rule = null;
        if (app.ProcessName is not ("<self>" or "<desktop>"))
        {
            var matching = store.Rules.Where(r => r.Enabled && store.Profiles.Any(p => p.Id == r.ProfileId) &&
                string.Equals(r.ProcessName, app.ProcessName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (!string.IsNullOrEmpty(app.ExecutablePath))
            {
                rule = matching.Where(r => r.ExecutablePath == null ||
                        string.Equals(r.ExecutablePath, app.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(r => r.ExecutablePath != null).FirstOrDefault();
            }
            else
            {
                // Elevated or anti-cheat protected games may block QueryFullProcessImageName; degrade gracefully to process-name match.
                rule = matching.OrderBy(r => r.ExecutablePath != null).FirstOrDefault();
            }
        }
        var target = rule == null
            ? new Target(null, store.Preferences.DefaultDesktopProfileId)
            : new Target(rule.ProcessName, rule.ProfileId);
        if (!forceEvaluate && candidate == target) return;
        CancelPending();

        // Only trigger automatic switching on genuine context transitions (Desktop <-> Game, Game A <-> Game B),
        // or when explicitly forced (startup / AutoGame toggled). Never overwrite manual or physical-button picks while staying in the same context.
        if (!forceEvaluate)
        {
            if (manualOverride && SameContext(target, matched))
            {
                candidate = target;
                return;
            }
            if (!applying && SameContext(target, matched) && target.ProfileId == matched?.ProfileId)
            {
                candidate = target;
                return;
            }
        }

        if (!SameContext(target, matched))
            manualOverride = false;

        candidate = target;
        if (!applying && target == matched && store.ActiveProfileId == target.ProfileId) return;
        if (target.ProfileId == null) { matched = target; return; }
        int quietMs = Math.Max(0, getQuietRemainingMs());
        debounce.Interval = Math.Max(overrideDelayMs ?? 1500, quietMs + 150);
        debounce.Start();
    }

    private async Task ApplyDueAsync()
    {
        if (applying || !due || disposed || candidate is not { } target) return;
        int quietMs = getQuietRemainingMs();
        if (quietMs > 0)
        {
            due = false;
            debounce.Interval = quietMs + 150;
            debounce.Start();
            return;
        }
        due = false;
        if (manualOverride && SameContext(target, matched)) return;
        if (target == matched && store.ActiveProfileId == target.ProfileId) return;
        if (target.ProfileId == null) { matched = target; return; }
        applying = true;
        try
        {
            var profile = store.Get(target.ProfileId);
            int mismatches = await apply(profile.Id, () => !disposed && hook != 0 && candidate == target);
            if (disposed || hook == 0) return;
            matched = target;
            manualOverride = false;
            if (candidate == target) switched(target.ProcessName, profile, mismatches);
        }
        catch (PanelException ex) when (ex.Code == "PREVIEW_ACTIVE") { candidate = null; }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            candidate = null;
            if (!disposed) report($"自动切换失败：{ex.Message}");
        }
        finally
        {
            applying = false;
            if (due && !disposed) _ = ApplyDueAsync();
        }
    }

    public static RunningApp[] ListRunningApps()
    {
        var apps = new Dictionary<uint, RunningApp>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window)) return true;
            GetWindowThreadProcessId(window, out uint pid);
            int length = GetWindowTextLength(window);
            if (pid == 0 || apps.ContainsKey(pid) || length <= 0) return true;
            var title = new StringBuilder(length + 1);
            if (GetWindowText(window, title, title.Capacity) == 0) return true;
            var app = Identify(window, title.ToString());
            if (app != null && !Ignored.Contains(app.ProcessName)) apps[pid] = app;
            return true;
        }, 0);
        return apps.Values.OrderBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static RunningApp? Identify(nint hwnd, string title, bool allowSelf = false)
    {
        if (hwnd == 0) return null;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return null;
        if (pid == Environment.ProcessId) return allowSelf ? new("<self>", title, "") : null;
        using var handle = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (!handle.IsInvalid)
        {
            int size = 32768;
            var path = new StringBuilder(size);
            if (QueryFullProcessImageName(handle, 0, path, ref size))
            {
                string full = path.ToString();
                return new(Path.GetFileName(full), title, full);
            }
        }
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return new(process.ProcessName + ".exe", title, "");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { return null; }
    }

    private void RemoveHook()
    {
        if (hook != 0) { UnhookWinEvent(hook); hook = 0; }
    }

    public void Dispose()
    {
        disposed = true;
        RemoveHook();
        debounce.Dispose();
    }

    private delegate void WinEventCallback(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time);
    private delegate bool WindowCallback(nint hwnd, nint data);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);
}
