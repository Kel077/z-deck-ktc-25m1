using System.Runtime.InteropServices;

namespace KtcZowiePanel.App;

public sealed record GpuLutConfig
{
    public bool Enabled { get; init; }
    /// <summary>0..30: lifts deep shadow tones (0-20% input) smoothly without clipping highlights.</summary>
    public int ShadowLift { get; init; }
    /// <summary>-20..30: S-curve contrast shaping around mid-gray.</summary>
    public int ContrastCurve { get; init; }
    /// <summary>0.75..1.35: gamma power exponent (1.0 = neutral).</summary>
    public double Gamma { get; init; } = 1.0;

    public bool IsIdentity => !Enabled || (ShadowLift == 0 && ContrastCurve == 0 && Math.Abs(Gamma - 1.0) < 0.005);
}

public sealed record GpuLutStatus(
    bool Available,
    GpuLutConfig Config,
    int CircadianWarmth,
    int MaxDeviationFromIdentity,
    bool ExternallyOverridden);

/// <summary>
/// Pure user-mode GDI 1D Gamma Ramp controller (Get/SetDeviceGammaRamp).
/// Applies zero-latency hardware output LUT shaping (shadow lift, S-curve contrast, gamma, circadian warmth).
/// Always restores clean identity ramp on disable or application exit.
/// </summary>
internal sealed class GpuLutService : IDisposable
{
    private readonly object gate = new();
    private string? lastDevice;
    private GpuLutConfig activeConfig = new();
    private int circadianWarmth; // 0..100 smooth warm shift (independent of user's LUT curve)
    private ushort[]? lastAppliedRamp;

    public GpuLutConfig CurrentConfig { get { lock (gate) return activeConfig; } }
    public int CurrentCircadianWarmth { get { lock (gate) return circadianWarmth; } }

    public Action CaptureRollback(string device)
    {
        lock (gate)
        {
            var live = ReadRamp(device) ?? throw new PanelException("LUT_READ_FAILED", "无法备份当前 GPU Gamma Ramp。");
            AppLogger.Info("GpuLut", $"Captured live preview ramp on {device}, maxDeviation={MaxDeviationFromIdentity(live)}");
            var (config, warmth, expected, last) = (activeConfig, circadianWarmth, lastAppliedRamp, lastDevice);
            return () =>
            {
                lock (gate)
                {
                    if (ReadRamp(device) is not { } current || !live.AsSpan().SequenceEqual(current))
                    {
                        if (!WriteRamp(device, live) || ReadRamp(device) is not { } restored || !live.AsSpan().SequenceEqual(restored))
                            throw new PanelException("LUT_RESTORE_FAILED", "GPU 曲线未逐点还原。");
                    }
                    (activeConfig, circadianWarmth, lastAppliedRamp, lastDevice) = (config, warmth, expected, last);
                }
            };
        }
    }

    // On the 25M1 the WCS loader replaced a verified GDI ramp 114 ms after disassociation.
    // Keep the operation inside the session barrier until the delayed calibration load settles.
    public static async Task VerifyAfterWcsChangeAsync(Action reconcile)
    {
        foreach (int delay in new[] { 160, 400, 850 })
        {
            await Task.Delay(delay);
            reconcile();
        }
    }

    /// <summary>
    /// Computes a 768-entry (256 R + 256 G + 256 B) 16-bit GDI gamma ramp.
    /// Exposed as public static for deterministic unit testing.
    /// </summary>
    public static ushort[] BuildRamp(GpuLutConfig config, int warmth = 0)
    {
        var ramp = new ushort[768];
        int lift = config.Enabled ? Math.Clamp(config.ShadowLift, 0, 30) : 0;
        int contrast = config.Enabled ? Math.Clamp(config.ContrastCurve, -20, 30) : 0;
        double gamma = config.Enabled ? Math.Clamp(config.Gamma, 0.75, 1.35) : 1.0;
        int w = Math.Clamp(warmth, 0, 100);

        // Smooth circadian warm tint (reduces blue & slight green smoothly in 16-bit without coarse 25-step 0xFB jumps).
        double rScale = 1.0;
        double gScale = 1.0 - (w / 100.0) * 0.14;
        double bScale = 1.0 - (w / 100.0) * 0.34;

        bool pureIdentity = lift == 0 && contrast == 0 && Math.Abs(gamma - 1.0) < 0.005 && w == 0;
        if (pureIdentity)
        {
            for (int i = 0; i < 256; i++)
            {
                ushort v = (ushort)(i * 257);
                ramp[i] = v;
                ramp[256 + i] = v;
                ramp[512 + i] = v;
            }
            return ramp;
        }

        double liftAmt = lift / 100.0;       // 0..0.30
        double contrastAmt = contrast / 100.0; // -0.20..0.30
        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;
            // 1. Base gamma curve
            double y = Math.Abs(gamma - 1.0) < 0.005 ? x : Math.Pow(x, 1.0 / gamma);
            // 2. Shadow lift concentrated smoothly in 0..25% dark range: x * (1 - x)^3 peaks at x = 0.25
            if (liftAmt > 0)
                y += liftAmt * 1.85 * x * Math.Pow(1.0 - x, 3.0);
            // 3. Smooth S-curve contrast around 0.5 using sin(2*pi*x)
            if (Math.Abs(contrastAmt) > 0.001)
                y -= contrastAmt * 0.16 * Math.Sin(2.0 * Math.PI * y);
            y = Math.Clamp(y, 0.0, 1.0);

            ramp[i] = (ushort)Math.Round(Math.Clamp(y * rScale, 0.0, 1.0) * 65535.0);
            ramp[256 + i] = (ushort)Math.Round(Math.Clamp(y * gScale, 0.0, 1.0) * 65535.0);
            ramp[512 + i] = (ushort)Math.Round(Math.Clamp(y * bScale, 0.0, 1.0) * 65535.0);
        }
        return ramp;
    }

    public GpuLutStatus Apply(string? gdiDeviceName, GpuLutConfig config, int? warmth = null)
    {
        lock (gate)
        {
            var desired = config with
            {
                ShadowLift = Math.Clamp(config.ShadowLift, 0, 30),
                ContrastCurve = Math.Clamp(config.ContrastCurve, -20, 30),
                Gamma = Math.Round(Math.Clamp(config.Gamma, 0.75, 1.35), 2)
            };
            return ApplyCurrentLocked(gdiDeviceName, desired, warmth ?? circadianWarmth);
        }
    }

    public GpuLutStatus SetCircadianWarmth(string? gdiDeviceName, int warmth)
    {
        lock (gate)
        {
            return ApplyCurrentLocked(gdiDeviceName, activeConfig, Math.Clamp(warmth, 0, 100));
        }
    }

    public GpuLutStatus Reset(string? gdiDeviceName, bool resetWarmth = false)
    {
        lock (gate)
        {
            return ApplyCurrentLocked(gdiDeviceName, new(), resetWarmth ? 0 : circadianWarmth);
        }
    }

    public GpuLutStatus GetStatus(string? gdiDeviceName)
    {
        lock (gate)
        {
            if (!OperatingSystem.IsWindows())
                return new(false, activeConfig, circadianWarmth, 0, false);
            string dev = ResolveDevice(gdiDeviceName);
            var live = ReadRamp(dev);
            if (live == null) return new(false, activeConfig, circadianWarmth, 0, false);
            int maxDev = MaxDeviationFromIdentity(live);
            bool overridden = lastAppliedRamp == null ? maxDev > 256 : MaxDiff(live, lastAppliedRamp) > 256;
            return new(true, activeConfig, circadianWarmth, maxDev, overridden);
        }
    }

    private GpuLutStatus ApplyCurrentLocked(string? gdiDeviceName, GpuLutConfig config, int warmth)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, activeConfig, circadianWarmth, 0, false);

        string dev = ResolveDevice(gdiDeviceName);
        var ramp = BuildRamp(config, warmth);
        var live = ReadRamp(dev);
        if (live == null || MaxDiff(live, ramp) > 0)
        {
            if (!WriteRamp(dev, ramp) || (live = ReadRamp(dev)) == null || MaxDiff(live, ramp) > 256)
                throw new PanelException("LUT_VERIFY_FAILED", $"GPU 曲线写入或回读失败（{dev}）。");
        }
        lastDevice = dev;
        lastAppliedRamp = ramp;
        activeConfig = config;
        circadianWarmth = warmth;
        return new(true, activeConfig, circadianWarmth, MaxDeviationFromIdentity(live), false);
    }

    private string ResolveDevice(string? gdiDeviceName) =>
        !string.IsNullOrWhiteSpace(gdiDeviceName) ? gdiDeviceName : (lastDevice ?? @"\\.\DISPLAY1");

    private static ushort[]? ReadRamp(string dev)
    {
        nint dc = CreateDC(null, dev, null, 0);
        if (dc == 0) return null;
        try
        {
            var ramp = new ushort[768];
            return GetDeviceGammaRamp(dc, ramp) ? ramp : null;
        }
        finally { DeleteDC(dc); }
    }

    private static bool WriteRamp(string dev, ushort[] ramp)
    {
        nint dc = CreateDC(null, dev, null, 0);
        if (dc == 0) return false;
        try { return SetDeviceGammaRamp(dc, ramp); }
        finally { DeleteDC(dc); }
    }

    private static int MaxDeviationFromIdentity(ushort[] ramp)
    {
        int max = 0;
        for (int c = 0; c < 3; c++)
            for (int i = 0; i < 256; i++)
                max = Math.Max(max, Math.Abs(ramp[c * 256 + i] - i * 257));
        return max;
    }

    private static int MaxDiff(ushort[] a, ushort[] b)
    {
        int max = 0;
        for (int i = 0; i < 768; i++)
            max = Math.Max(max, Math.Abs(a[i] - b[i]));
        return max;
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (OperatingSystem.IsWindows() && lastDevice != null && (!activeConfig.IsIdentity || circadianWarmth > 0))
            {
                try { WriteRamp(lastDevice, BuildRamp(new GpuLutConfig(), 0)); } catch { }
            }
        }
    }

    [DllImport("gdi32.dll", EntryPoint = "CreateDCW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateDC(string? driver, string device, string? output, nint initData);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint hdc);
    [DllImport("gdi32.dll")] private static extern bool GetDeviceGammaRamp(nint hdc, [Out] ushort[] ramp);
    [DllImport("gdi32.dll")] private static extern bool SetDeviceGammaRamp(nint hdc, [In] ushort[] ramp);
}
