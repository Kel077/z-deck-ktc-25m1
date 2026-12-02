using System.Runtime.InteropServices;
using System.Text;

namespace KtcZowiePanel.App;

public sealed record QftPreset(
    string Id,
    string Name,
    string Subtitle,
    int Width,
    int Height,
    int TargetHz,
    int HFrontPorch,
    int HSyncWidth,
    int HTotal,
    int VFrontPorch,
    int VSyncWidth,
    int VTotal,
    uint PixelClock10kHz,
    int RefreshRateX1000,
    double NativeVBlankUs,
    double QftVBlankUs,
    bool Experimental,
    string? Warning = null)
{
    public double VBlankGain => NativeVBlankUs > 0 ? Math.Round(QftVBlankUs / NativeVBlankUs, 1) : 1.0;
}

public sealed record NvAdaptiveSyncStatus(
    bool Available,
    bool DisabledInDriver,
    bool FrameSplittingDisabled,
    uint MaxFrameIntervalUs);

public sealed record NvCapabilitiesSnapshot(
    bool Available,
    string? DisplayName,
    int? DigitalVibrance,
    int DigitalVibranceMin,
    int DigitalVibranceMax,
    int DigitalVibranceDefault,
    NvAdaptiveSyncStatus AdaptiveSync,
    int CustomModeCount,
    string? ActiveTrialPresetId,
    DateTimeOffset? TrialExpiresAtUtc);

/// <summary>
/// Pure user-mode NVAPI wrapper (nvapi64.dll!nvapi_QueryInterface).
/// Zero kernel drivers, zero process injection — 100% compatible with VAC and FACEIT AC.
/// </summary>
internal sealed class NvApiService : IDisposable
{
    private readonly object gate = new();
    private bool initialized;
    private bool available;
    private string? boundGdiName;
    private nint dispHandle;
    private uint displayId;
    private string? activeTrialPresetId;
    private DateTimeOffset? trialExpiresAtUtc;
    private System.Threading.Timer? trialRollbackTimer;
    public event Action<string>? TrialAutoReverted;

    /// <summary>
    /// Live-verified KTC 25M1 (SKG2513) timing presets tested on RTX 5090 + 25M1 hardware.
    /// </summary>
    public static IReadOnlyList<QftPreset> BuiltInPresets { get; } = Array.AsReadOnly(
    [
        new QftPreset("native-400", "400 Hz 原生时序", "EDID 出厂标准 · 935 MHz",
            1920, 1080, 400, 88, 44, 2080, 3, 5, 1125, 93500, 399573, 100.1, 100.1, false),
        new QftPreset("qft-360", "360 Hz QFT", "400Hz 扫描速度 · 3.4× VBlank",
            1920, 1080, 360, 88, 44, 2080, 3, 5, 1248, 93500, 360192, 111.1, 374.0, false),
        new QftPreset("qft-300", "300 Hz QFT", "400Hz 扫描速度 · 7.0× VBlank",
            1920, 1080, 300, 88, 44, 2080, 3, 5, 1498, 93500, 300080, 133.3, 930.0, false),
        new QftPreset("qft-240", "240 Hz QFT（频闪推荐）", "400Hz 扫描速度 · 7.6× VBlank 降串扰",
            1920, 1080, 240, 88, 44, 2080, 3, 5, 1872, 93500, 240128, 233.1, 1762.0, false),
        new QftPreset("qft-120", "120 Hz QFT", "400Hz 扫描速度 · 12.7× VBlank 桌面/视频",
            1920, 1080, 120, 88, 44, 2080, 3, 5, 3745, 93500, 120032, 466.3, 5929.0, false),
        new QftPreset("exp-400-vt1200", "400 Hz 大消隐 VT 1200", "实验档 · 998.4 MHz · 2.5× VBlank",
            1920, 1080, 400, 88, 44, 2080, 3, 5, 1200, 99840, 400000, 100.1, 250.0, true,
            "超过 EDID 声明的 940 MHz 像素时钟（行频 480 kHz），建议搭配 TestUFO 目视检查画质与稳定性。"),
        new QftPreset("exp-400-vt1250", "400 Hz 极限消隐 VT 1250", "实验档 · 1040 MHz · 3.4× VBlank",
            1920, 1080, 400, 88, 44, 2080, 3, 5, 1250, 104000, 400000, 100.1, 340.0, true,
            "占用 DP HBR3 链路 96.3% 带宽（24.96/25.92 Gbps），行扫描超频约 11%，线材较差时可能闪烁或掉线。")
    ]);

    public bool EnsureBound(string? gdiDeviceName)
    {
        if (!OperatingSystem.IsWindows()) return false;
        lock (gate)
        {
            string target = string.IsNullOrWhiteSpace(gdiDeviceName) ? @"\\.\DISPLAY1" : gdiDeviceName;
            if (initialized && available && string.Equals(boundGdiName, target, StringComparison.OrdinalIgnoreCase) && dispHandle != 0 && displayId != 0)
                return true;

            try
            {
                if (!initialized)
                {
                    var init = GetFunc<DInit>(0x0150E828);
                    if (init == null || init() != 0)
                    {
                        initialized = true;
                        available = false;
                        return false;
                    }
                    initialized = true;
                }

                dispHandle = 0;
                displayId = 0;
                var enumDisp = GetFunc<DEnumDispHandle>(0x9ABDD40D);
                var getName = GetFunc<DGetName>(0x22A78B05);
                var getId = GetFunc<DIdByName>(0xAE457190);
                if (enumDisp == null || getName == null || getId == null)
                {
                    available = false;
                    return false;
                }

                for (int i = 0; i < 16; i++)
                {
                    if (enumDisp(i, out nint h) != 0) break;
                    var buf = new byte[64];
                    if (getName(h, buf) != 0) continue;
                    string name = Encoding.ASCII.GetString(buf).TrimEnd('\0');
                    if (string.Equals(name, target, StringComparison.OrdinalIgnoreCase))
                    {
                        dispHandle = h;
                        break;
                    }
                }
                if (dispHandle != 0 && getId(target, out uint id) == 0 && id != 0)
                {
                    displayId = id;
                    boundGdiName = target;
                    available = true;
                    return true;
                }
                available = false;
                return false;
            }
            catch (DllNotFoundException)
            {
                initialized = true;
                available = false;
                return false;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("NVAPI", $"NVAPI bind failed for {gdiDeviceName}: {ex.Message}");
                available = false;
                return false;
            }
        }
    }

    public NvCapabilitiesSnapshot GetSnapshot(string? gdiDeviceName)
    {
        if (!EnsureBound(gdiDeviceName))
        {
            return new(false, gdiDeviceName, null, 0, 100, 50, new(false, false, false, 0), 0, null, null);
        }
        lock (gate)
        {
            var (dvcCur, dvcMin, dvcMax, dvcDef) = ReadDvcLocked();
            var asd = ReadAdaptiveSyncLocked();
            int customCount = CountCustomModesLocked();
            return new(true, boundGdiName, dvcCur, dvcMin, dvcMax, dvcDef, asd, customCount, activeTrialPresetId, trialExpiresAtUtc);
        }
    }

    public int? GetDigitalVibrance(string? gdiDeviceName)
    {
        if (!EnsureBound(gdiDeviceName)) return null;
        lock (gate) return ReadDvcLocked().Current;
    }

    public int SetDigitalVibrance(string? gdiDeviceName, int level)
    {
        int clamped = Math.Clamp(level, 0, 100);
        if (!EnsureBound(gdiDeviceName))
            throw new PanelException("NVAPI_UNAVAILABLE", "未检测到可用的 NVIDIA 显卡驱动（NVAPI）。");
        lock (gate)
        {
            var setFn = GetFunc<DDvcEx>(0x4A82C2B1)
                ?? throw new PanelException("NVAPI_UNAVAILABLE", "当前驱动不支持 Digital Vibrance Ex 接口。");
            var info = new DvcEx { Version = (uint)(Marshal.SizeOf<DvcEx>() | (1 << 16)), CurrentLevel = clamped };
            int rc = setFn(dispHandle, 0, ref info);
            if (rc != 0) throw new PanelException("NVAPI_ERROR", $"设置数字振动失败（{ErrorText(rc)}）。");
            if (ReadDvcLocked().Current is not { } actual || actual != clamped)
                throw new PanelException("NVAPI_VERIFY_FAILED", $"数字振动未读回目标值 {clamped}。");
            AppLogger.Info("NVAPI", $"Digital Vibrance -> {actual} (requested {clamped})");
            return actual;
        }
    }

    public (bool Ok, string Message, DateTimeOffset? ExpiresAtUtc) StartQftTrial(
        string? gdiDeviceName, string presetId, bool allowExperimental, int rollbackSeconds = 15)
    {
        var preset = BuiltInPresets.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase))
            ?? throw PanelException.Invalid($"未知时序预设：{presetId}");
        if (preset.Experimental && !allowExperimental)
            throw new PanelException("EXPERIMENTAL_LOCKED", "请先启用「高阶实验时序开关」再试用 400 Hz 超规范大消隐预设。");
        if (!EnsureBound(gdiDeviceName))
            throw new PanelException("NVAPI_UNAVAILABLE", "QFT 时序试用需要 NVIDIA 显卡驱动（NVAPI）。");

        lock (gate)
        {
            CancelTrialTimerLocked();
            if (preset.Id == "native-400")
            {
                RevertTrialLocked(boundGdiName!);
                return (true, "已恢复至原生 1920×1080 @ 400 Hz 时序。", null);
            }

            var tryFn = GetFunc<DTryCustom>(0x1F7DB630)
                ?? throw new PanelException("NVAPI_UNAVAILABLE", "当前驱动不支持自定义时序试用接口。");
            var custom = BuildCustomDisplay(preset);
            int rc = tryFn([displayId], 1, [custom]);
            if (rc != 0)
            {
                // Always restore clean registry timing if driver rejected trial.
                DisplayModeService.RestoreRegistryMode(boundGdiName!);
                throw new PanelException("NVAPI_QFT_FAILED", $"驱动拒绝该时序（{ErrorText(rc)}），已安全维持原时序。");
            }

            activeTrialPresetId = preset.Id;
            int seconds = Math.Clamp(rollbackSeconds, 8, 30);
            trialExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(seconds);
            string dev = boundGdiName!;
            trialRollbackTimer = new System.Threading.Timer(_ =>
            {
                string? revertedId = null;
                lock (gate)
                {
                    if (activeTrialPresetId == null) return;
                    revertedId = activeTrialPresetId;
                    RevertTrialLocked(dev);
                }
                AppLogger.Info("QFT", $"Auto-reverted unconfirmed trial '{revertedId}' after {seconds}s.");
                TrialAutoReverted?.Invoke(revertedId);
            }, null, TimeSpan.FromSeconds(seconds), Timeout.InfiniteTimeSpan);

            AppLogger.Info("QFT", $"Started trial '{preset.Id}' (VT={preset.VTotal}, pclk={preset.PixelClock10kHz / 100.0:F1} MHz), auto-rollback in {seconds}s.");
            return (true, $"已进入「{preset.Name}」试用，{seconds} 秒内未确认将自动回滚。", trialExpiresAtUtc);
        }
    }

    public (bool Ok, string Message) ConfirmQftTrial(string? gdiDeviceName, bool saveToDriver)
    {
        if (!EnsureBound(gdiDeviceName))
            throw new PanelException("NVAPI_UNAVAILABLE", "NVAPI 不可用。");
        lock (gate)
        {
            string? id = activeTrialPresetId;
            CancelTrialTimerLocked();
            activeTrialPresetId = null;
            trialExpiresAtUtc = null;
            if (id == null) return (true, "当前没有待确认的时序试用。");

            if (saveToDriver)
            {
                var saveFn = GetFunc<DSaveCustom>(0x49882876);
                if (saveFn != null)
                {
                    int rc = saveFn([displayId], 1, 1, 0);
                    if (rc == 0)
                    {
                        AppLogger.Info("QFT", $"Saved custom timing '{id}' to NVIDIA driver.");
                        return (true, $"已确认并保存「{id}」到 NVIDIA 驱动自定义模式。");
                    }
                    AppLogger.Warn("QFT", $"SaveCustomDisplay returned {ErrorText(rc)}; keeping active trial timing.");
                    return (true, $"已确认保留当前时序（驱动持久化返回 {ErrorText(rc)}，当前会话内保持生效）。");
                }
            }
            AppLogger.Info("QFT", $"Confirmed keeping trial timing '{id}' for current session.");
            return (true, "已取消自动回滚，当前时序将在本次会话内保持生效。");
        }
    }

    public (bool Ok, string Message) RevertQftTrial(string? gdiDeviceName)
    {
        string dev = string.IsNullOrWhiteSpace(gdiDeviceName) ? (boundGdiName ?? @"\\.\DISPLAY1") : gdiDeviceName;
        EnsureBound(dev);
        lock (gate)
        {
            RevertTrialLocked(dev);
            return (true, "已回滚并恢复注册表原生 1920×1080 @ 400 Hz 时序。");
        }
    }

    private void RevertTrialLocked(string gdiDeviceName)
    {
        CancelTrialTimerLocked();
        activeTrialPresetId = null;
        trialExpiresAtUtc = null;
        if (available && displayId != 0)
        {
            try
            {
                var revertFn = GetFunc<DRevert>(0xCBBD40F0);
                if (revertFn != null)
                {
                    int rc = revertFn([displayId], 1);
                    if (rc != 0) AppLogger.Warn("QFT", $"RevertCustomDisplayTrial returned {ErrorText(rc)}; forcing ChangeDisplaySettingsEx(NULL).");
                }
            }
            catch (Exception ex) { AppLogger.Warn("QFT", $"RevertCustomDisplayTrial threw: {ex.Message}"); }
        }
        // Guaranteed fallback verified on Tianchi RTX 5090: restores native registry timing even when NVAPI Revert returns NVAPI_ERROR.
        DisplayModeService.RestoreRegistryMode(gdiDeviceName);
    }

    private void CancelTrialTimerLocked()
    {
        trialRollbackTimer?.Dispose();
        trialRollbackTimer = null;
    }

    private (int? Current, int Min, int Max, int Default) ReadDvcLocked()
    {
        var getFn = GetFunc<DDvcEx>(0x0E45002D);
        if (getFn == null || dispHandle == 0) return (null, 0, 100, 50);
        var info = new DvcEx { Version = (uint)(Marshal.SizeOf<DvcEx>() | (1 << 16)) };
        int rc = getFn(dispHandle, 0, ref info);
        return rc == 0 ? (info.CurrentLevel, info.MinLevel, info.MaxLevel, info.DefaultLevel) : (null, 0, 100, 50);
    }

    private NvAdaptiveSyncStatus ReadAdaptiveSyncLocked()
    {
        var fn = GetFunc<DGetAsd>(0xB73D1EE9);
        if (fn == null || displayId == 0) return new(false, false, false, 0);
        var data = new Asd { Version = (uint)(Marshal.SizeOf<Asd>() | (1 << 16)) };
        int rc = fn(displayId, ref data);
        if (rc != 0) return new(false, false, false, 0);
        return new(true, (data.Flags & 1) != 0, ((data.Flags >> 1) & 1) != 0, data.MaxFrameInterval);
    }

    private int CountCustomModesLocked()
    {
        var fn = GetFunc<DEnumCustom>(0xA2072D59);
        if (fn == null || displayId == 0) return 0;
        int count = 0;
        for (uint i = 0; i < 32; i++)
        {
            var c = NewCustomDisplay();
            if (fn(displayId, i, ref c) != 0) break;
            count++;
        }
        return count;
    }

    private static CustomDisplay NewCustomDisplay() => new()
    {
        Version = (uint)(Marshal.SizeOf<CustomDisplay>() | (1 << 16)),
        Timing = new NvTiming { Etc = new NvTimingExt { Name = new byte[40] } }
    };

    private static CustomDisplay BuildCustomDisplay(QftPreset p)
    {
        var c = NewCustomDisplay();
        c.Width = (uint)p.Width;
        c.Height = (uint)p.Height;
        c.Depth = 32;
        c.ColorFormat = 21; // NVAPI_FORMAT_A8R8G8B8
        c.SpW = 1;
        c.SpH = 1;
        c.XRatio = 1;
        c.YRatio = 1;
        c.Timing.HVisible = (ushort)p.Width;
        c.Timing.HFrontPorch = (ushort)p.HFrontPorch;
        c.Timing.HSyncWidth = (ushort)p.HSyncWidth;
        c.Timing.HTotal = (ushort)p.HTotal;
        c.Timing.VVisible = (ushort)p.Height;
        c.Timing.VFrontPorch = (ushort)p.VFrontPorch;
        c.Timing.VSyncWidth = (ushort)p.VSyncWidth;
        c.Timing.VTotal = (ushort)p.VTotal;
        c.Timing.Pclk = p.PixelClock10kHz;
        c.Timing.Etc.Rr = (ushort)Math.Round(p.RefreshRateX1000 / 1000.0);
        c.Timing.Etc.RrX1k = (uint)p.RefreshRateX1000;
        c.Timing.Etc.Rep = 1;
        c.Timing.Etc.Status = 10;
        byte[] ascii = Encoding.ASCII.GetBytes($"ZDeck-{p.Id}");
        Array.Copy(ascii, c.Timing.Etc.Name, Math.Min(ascii.Length, 39));
        return c;
    }

    private static T? GetFunc<T>(uint id) where T : class
    {
        nint p = QueryInterface(id);
        return p == 0 ? null : Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    private static string ErrorText(int status)
    {
        var fn = GetFunc<DGetErr>(0x6C2D048C);
        if (fn == null) return status.ToString();
        var buf = new byte[64];
        fn(status, buf);
        string msg = Encoding.ASCII.GetString(buf).TrimEnd('\0');
        return string.IsNullOrWhiteSpace(msg) ? status.ToString() : $"{status} ({msg})";
    }

    public void Dispose()
    {
        lock (gate)
        {
            CancelTrialTimerLocked();
            if (activeTrialPresetId != null && !string.IsNullOrWhiteSpace(boundGdiName))
            {
                try { RevertTrialLocked(boundGdiName); } catch { }
            }
        }
    }

    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DInit();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DEnumDispHandle(int index, out nint handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DGetName(nint handle, [MarshalAs(UnmanagedType.LPArray, SizeConst = 64)] byte[] name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DDvcEx(nint handle, uint outputId, ref DvcEx info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DIdByName([MarshalAs(UnmanagedType.LPStr)] string name, out uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DGetAsd(uint displayId, ref Asd data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DTryCustom([MarshalAs(UnmanagedType.LPArray)] uint[] ids, uint count, [MarshalAs(UnmanagedType.LPArray)] CustomDisplay[] cd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DSaveCustom([MarshalAs(UnmanagedType.LPArray)] uint[] ids, uint count, uint isThis, uint isPredefined);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DRevert([MarshalAs(UnmanagedType.LPArray)] uint[] ids, uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DEnumCustom(uint displayId, uint index, ref CustomDisplay cd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DGetErr(int status, [MarshalAs(UnmanagedType.LPArray, SizeConst = 64)] byte[] msg);

    [StructLayout(LayoutKind.Sequential)] private struct DvcEx { public uint Version; public int CurrentLevel, MinLevel, MaxLevel, DefaultLevel; }
    [StructLayout(LayoutKind.Sequential)] private struct Asd { public uint Version, MaxFrameInterval, Flags, LastFlipRefreshCount; public ulong LastFlipTimeStamp; public uint R0, R1, R2, R3; }
    [StructLayout(LayoutKind.Sequential)] private struct NvTimingExt { public uint Flag; public ushort Rr; public uint RrX1k, Aspect; public ushort Rep; public uint Status; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 40)] public byte[] Name; }
    [StructLayout(LayoutKind.Sequential)] private struct NvTiming { public ushort HVisible, HBorder, HFrontPorch, HSyncWidth, HTotal; public byte HSyncPol; public ushort VVisible, VBorder, VFrontPorch, VSyncWidth, VTotal; public byte VSyncPol; public ushort Interlaced; public uint Pclk; public NvTimingExt Etc; }
    [StructLayout(LayoutKind.Sequential)] private struct CustomDisplay { public uint Version, Width, Height, Depth, ColorFormat; public float SpX, SpY, SpW, SpH, XRatio, YRatio; public NvTiming Timing; public uint HwModeSetOnly; }
}
