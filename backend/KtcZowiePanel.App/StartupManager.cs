using Microsoft.Win32;

namespace KtcZowiePanel.App;

internal static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, true)
            ?? throw new IOException("无法打开当前用户的开机自启注册表项。");
        if (enabled) key.SetValue("KtcZDeck", ExpectedCommand, RegistryValueKind.String);
        else key.DeleteValue("KtcZDeck", false);
    }

    public static void SyncIfEnabled(bool enabled)
    {
        if (!enabled) return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;
            var current = key.GetValue("KtcZDeck") as string;
            if (!string.Equals(current, ExpectedCommand, StringComparison.OrdinalIgnoreCase))
                key.SetValue("KtcZDeck", ExpectedCommand, RegistryValueKind.String);
        }
        catch { }
    }

    private static string ExpectedCommand => $"\"{Application.ExecutablePath}\" --minimized";
}
