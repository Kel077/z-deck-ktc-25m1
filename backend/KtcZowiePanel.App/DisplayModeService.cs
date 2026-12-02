using System.Runtime.InteropServices;

namespace KtcZowiePanel.App;

public sealed record DisplayModePreset(
    string Id,
    string Label,
    int Width,
    int Height,
    int RefreshHz,
    bool GpuStretched,
    string Description);

public sealed record CurrentDisplayModeInfo(
    int Width,
    int Height,
    int RefreshHz,
    int BitsPerPel,
    int FixedOutput);

/// <summary>
/// Dynamic Windows display mode switcher using ChangeDisplaySettingsEx(flags=0).
/// Never mutates persistent registry display settings, and prefers GPU stretching (DMDFO_STRETCH)
/// so 4:3 esports modes like 1280x960@400Hz switch with zero DP re-handshake and zero black screen.
/// </summary>
internal static class DisplayModeService
{
    public const int FixedOutputDefault = 0;
    public const int FixedOutputStretch = 1;
    public const int FixedOutputCenter = 2;

    public static IReadOnlyList<DisplayModePreset> EsportsPresets { get; } = Array.AsReadOnly(
    [
        new DisplayModePreset("native-1080-400", "1920×1080 @ 400 Hz", 1920, 1080, 400, false, "原生 16:9 满血 400 Hz"),
        new DisplayModePreset("cs2-1280x960-400", "1280×960 @ 400 Hz (4:3 拉伸)", 1280, 960, 400, true, "CS2 职业最常用 4:3 · GPU 拉伸零黑屏"),
        new DisplayModePreset("cs2-1440x1080-400", "1440×1080 @ 400 Hz (4:3 高清)", 1440, 1080, 400, true, "原生 1080p 垂直清晰度 · GPU 拉伸零黑屏"),
        new DisplayModePreset("cs2-1152x864-400", "1152×864 @ 400 Hz (4:3)", 1152, 864, 400, true, "经典 4:3 视野 · GPU 拉伸零黑屏"),
        new DisplayModePreset("cs2-1280x1024-400", "1280×1024 @ 400 Hz (5:4)", 1280, 1024, 400, true, "5:4 宽人物模型 · GPU 拉伸零黑屏"),
        new DisplayModePreset("desktop-1080-240", "1920×1080 @ 240 Hz", 1920, 1080, 240, false, "桌面轻量节能档（会触发时序重握手，配合自愈）"),
        new DisplayModePreset("desktop-1080-120", "1920×1080 @ 120 Hz", 1920, 1080, 120, false, "桌面低功耗节能档（会触发时序重握手，配合自愈）")
    ]);

    public static CurrentDisplayModeInfo? GetCurrentMode(string? gdiDeviceName)
    {
        if (!OperatingSystem.IsWindows()) return null;
        string dev = string.IsNullOrWhiteSpace(gdiDeviceName) ? @"\\.\DISPLAY1" : gdiDeviceName;
        var dm = new DevMode { DmSize = (short)Marshal.SizeOf<DevMode>() };
        if (!EnumDisplaySettingsEx(dev, -1, ref dm, 0)) return null;
        return new(dm.DmPelsWidth, dm.DmPelsHeight, dm.DmDisplayFrequency, dm.DmBitsPerPel, dm.DmDisplayFixedOutput);
    }

    public static (bool Ok, string Message) ApplyDynamicMode(string? gdiDeviceName, int width, int height, int refreshHz, bool gpuStretched)
    {
        if (!OperatingSystem.IsWindows())
            return (false, "仅支持在 Windows 系统上切换显示模式。");
        string dev = string.IsNullOrWhiteSpace(gdiDeviceName) ? @"\\.\DISPLAY1" : gdiDeviceName;
        var dm = new DevMode { DmSize = (short)Marshal.SizeOf<DevMode>() };
        if (!EnumDisplaySettingsEx(dev, -1, ref dm, 0))
            return (false, $"无法读取显示器 {dev} 当前模式。");

        dm.DmPelsWidth = width;
        dm.DmPelsHeight = height;
        dm.DmDisplayFrequency = refreshHz;
        dm.DmDisplayFixedOutput = gpuStretched ? FixedOutputStretch : FixedOutputDefault;
        dm.DmFields = 0x80000 | 0x100000 | 0x400000 | 0x20000000; // PELSWIDTH | PELSHEIGHT | DISPLAYFREQUENCY | DISPLAYFIXEDOUTPUT

        int rc = ChangeDisplaySettingsEx(dev, ref dm, 0, 0, 0);
        if (rc != 0)
        {
            AppLogger.Warn("DisplayMode", $"ChangeDisplaySettingsEx({dev}, {width}x{height}@{refreshHz}, stretch={gpuStretched}) failed rc={rc}");
            return (false, $"切换显示模式失败（Win32 错误码 {rc}），请确认该分辨率/刷新率受显卡驱动支持。");
        }
        AppLogger.Info("DisplayMode", $"Switched {dev} dynamically -> {width}x{height}@{refreshHz}Hz (gpuStretch={gpuStretched})");
        return (true, $"已切换至 {width}×{height} @ {refreshHz} Hz{(gpuStretched ? "（GPU 拉伸）" : "")}。");
    }

    public static (bool Ok, string Message) RestoreRegistryMode(string? gdiDeviceName)
    {
        if (!OperatingSystem.IsWindows()) return (false, "仅支持 Windows。");
        string dev = string.IsNullOrWhiteSpace(gdiDeviceName) ? @"\\.\DISPLAY1" : gdiDeviceName;
        int rc = ChangeDisplaySettingsExNull(dev, 0, 0, 0, 0);
        AppLogger.Info("DisplayMode", $"RestoreRegistryMode({dev}) rc={rc}");
        return rc == 0
            ? (true, "已恢复系统默认显示分辨率与刷新率。")
            : (false, $"恢复默认模式返回错误码 {rc}。");
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DmDeviceName;
        public short DmSpecVersion, DmDriverVersion, DmSize, DmDriverExtra;
        public int DmFields;
        public int DmPositionX, DmPositionY, DmDisplayOrientation, DmDisplayFixedOutput;
        public short DmColor, DmDuplex, DmYResolution, DmTTOption, DmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DmFormName;
        public short DmLogPixels;
        public int DmBitsPerPel, DmPelsWidth, DmPelsHeight, DmDisplayFlags, DmDisplayFrequency;
        public int DmIcmMethod, DmIcmIntent, DmMediaType, DmDitherType, DmReserved1, DmReserved2, DmPanningWidth, DmPanningHeight;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool EnumDisplaySettingsEx(string device, int modeNum, ref DevMode devMode, uint flags);

    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ChangeDisplaySettingsEx(string device, ref DevMode devMode, nint hwnd, uint flags, nint lParam);

    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ChangeDisplaySettingsExNull(string device, nint devMode, nint hwnd, uint flags, nint lParam);
}
