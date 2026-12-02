using System.Runtime.InteropServices;

namespace KtcZowiePanel.App;

internal sealed class GlobalHotkeyService : NativeWindow, IDisposable
{
    private static readonly (string Action, string Accelerator)[] Defaults =
    [
        ("apply_gamer1", "Ctrl+Alt+1"), ("apply_gamer2", "Ctrl+Alt+2"), ("apply_gamer3", "Ctrl+Alt+3"),
        ("cycle_gamer_slots", ""), ("brightness_up", ""), ("brightness_down", ""),
        ("black_eq_up", ""), ("black_eq_down", ""), ("toggle_mprt", ""),
        ("toggle_window", "Ctrl+Alt+Z"), ("sync_now", "")
    ];
    public static HotkeyBinding[] DefaultBindings() =>
        Defaults.Select(d => new HotkeyBinding(d.Action, d.Accelerator, false)).ToArray();

    private readonly Dictionary<int, string> registered = [];
    public HotkeyBinding[] Bindings { get; private set; } = [];
    private readonly Action<string> fire;

    public GlobalHotkeyService(Action<string> fire)
    {
        this.fire = fire;
        CreateHandle(new CreateParams { Caption = "KtcZDeck Hotkeys", Parent = new IntPtr(-3) }); // HWND_MESSAGE
    }

    public HotkeyConflict[] Register(HotkeyBinding[] requested, bool lenient = false)
    {
        if (!lenient)
        {
            if (requested.Any(b => b == null || b.Accelerator == null || !Defaults.Any(d => d.Action == b.Action)) ||
                requested.Select(b => b.Action).Distinct().Count() != requested.Length)
                throw PanelException.Invalid("快捷键动作未知或重复。");
        }
        else
        {
            requested = (requested ?? [])
                .Where(b => b != null && b.Accelerator != null && Defaults.Any(d => d.Action == b.Action))
                .GroupBy(b => b.Action, StringComparer.Ordinal)
                .Select(g => g.Last())
                .ToArray();
        }
        var bindings = DefaultBindings();
        var conflicts = new List<HotkeyConflict>();
        Unregister();
        for (int i = 0; i < bindings.Length; i++)
        {
            var entry = requested.FirstOrDefault(b => b.Action == bindings[i].Action);
            if (entry == null) continue;
            bindings[i] = entry with { Accelerator = entry.Accelerator.Trim() };
            if (!entry.Enabled || string.IsNullOrWhiteSpace(entry.Accelerator))
            {
                bindings[i] = bindings[i] with { Enabled = false };
                continue;
            }
            int id = 0x2600 + i;
            string? error = null;
            if (!TryParse(entry.Accelerator, out uint modifiers, out uint key))
                error = $"无法识别「{entry.Accelerator}」，请使用 Ctrl+Alt+1 或 Ctrl+Shift+Up 等组合。";
            else if (!RegisterHotKey(Handle, id, modifiers | 0x4000, key)) // MOD_NOREPEAT
            {
                int code = Marshal.GetLastWin32Error();
                error = code == 1409 ? $"「{entry.Accelerator}」已被其他动作、程序或系统占用。"
                    : $"Windows 拒绝注册「{entry.Accelerator}」（错误 {code}）。";
            }
            if (error == null) registered.Add(id, entry.Action);
            else
            {
                bindings[i] = bindings[i] with { Enabled = false };
                conflicts.Add(new(entry.Action, error));
            }
        }
        Bindings = bindings;
        return [.. conflicts];
    }

    private static bool TryParse(string accelerator, out uint modifiers, out uint key)
    {
        modifiers = key = 0;
        foreach (string token in accelerator.Split('+', StringSplitOptions.TrimEntries))
        {
            uint modifier = token.ToUpperInvariant() switch
            {
                "ALT" => 1, "CTRL" or "CONTROL" => 2, "SHIFT" => 4, "WIN" or "WINDOWS" => 8, _ => 0
            };
            if (modifier != 0)
            {
                if ((modifiers & modifier) != 0) return false;
                modifiers |= modifier;
                continue;
            }
            if (key != 0 || token.Length == 0) return false;
            if (token.Length == 1 && char.IsAsciiLetterOrDigit(token[0])) key = char.ToUpperInvariant(token[0]);
            else if (char.IsAsciiLetter(token[0]) && Enum.TryParse<Keys>(token, true, out var parsed) &&
                Enum.IsDefined(parsed) && (int)parsed is > 7 and < 255 &&
                parsed is not (Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin))
                key = (uint)parsed;
            else return false;
        }
        return key != 0;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && registered.TryGetValue((int)m.WParam, out var action))
        {
            fire(action);
            return;
        }
        base.WndProc(ref m);
    }

    private void Unregister()
    {
        foreach (int id in registered.Keys) UnregisterHotKey(Handle, id);
        registered.Clear();
    }

    public void Dispose() { Unregister(); DestroyHandle(); }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}
