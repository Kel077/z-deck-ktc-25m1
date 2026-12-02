namespace KtcZowiePanel.Core.Models;

public sealed record MonitorIdentity
{
    public string Id { get; set; } = "";
    public string ModelName { get; set; } = "";
    public string DisplayTitle { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string DevicePath { get; set; } = "";
    public bool IsKtc25M1 { get; set; }
    public bool Connected { get; set; }
    public bool DdcAvailable { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int TargetWidth { get; set; }
    public int TargetHeight { get; set; }
    public double RefreshRateHz { get; set; }
    public long PixelClockHz { get; set; }
    public int HTotal { get; set; }
    public int VTotal { get; set; }
    public double VBlankUs { get; set; }
    public int BitsPerPixel { get; set; }
    public int BitsPerChannel { get; set; }
    public string ColorEncoding { get; set; } = "RGB";
    public string ScalingMode { get; set; } = "Identity";
    public bool HdrSupported { get; set; }
    public bool WindowsHdrEnabled { get; set; }
    public bool WcgSupported { get; set; }
    public bool WcgActive { get; set; }
    public double SdrWhiteLevelNits { get; set; }
    public string ConnectorType { get; set; } = "Unknown";
    public int? UsageHours { get; set; }
    public string? CapabilitiesRaw { get; set; }
}

public sealed record SixAxisValues
{
    public int Red { get; set; } = 50;
    public int Yellow { get; set; } = 50;
    public int Green { get; set; } = 50;
    public int Cyan { get; set; } = 50;
    public int Blue { get; set; } = 50;
    public int Magenta { get; set; } = 50;
}

public sealed record MonitorFeatures
{
    public int DisplayMode { get; set; }
    public int Brightness { get; set; }
    public int Contrast { get; set; }
    public int BlackEqualizer { get; set; }
    public int Sharpness { get; set; }
    public int Overdrive { get; set; }
    public int? OverdriveUser { get; set; }
    public bool Mprt { get; set; }
    public int ColorTemp { get; set; }
    public int ColorTempRed { get; set; }
    public int ColorTempGreen { get; set; }
    public int ColorTempBlue { get; set; }
    public int BlackLevelRed { get; set; } = 50;
    public int BlackLevelGreen { get; set; } = 50;
    public int BlackLevelBlue { get; set; } = 50;
    public int Gamma { get; set; }
    public int ColorSpace { get; set; }
    public int ColorDomain { get; set; }
    public int BlueLightFilter { get; set; }
    public bool Dcr { get; set; }
    public int Hdr { get; set; }
    public bool HdrActive { get; set; }
    public SixAxisValues SixAxisHue { get; set; } = new();
    public SixAxisValues SixAxisSaturation { get; set; } = new();
    public bool AdaptiveSync { get; set; }
    public bool Overclock { get; set; }
    public bool FpsCounter { get; set; }
    public int GameTimer { get; set; }
    public int Crosshair { get; set; }
    public int? InputSource { get; set; }
    public int AspectRatio { get; set; }
    public int Volume { get; set; }
    public bool Mute { get; set; }
    public bool IndicatorLight { get; set; }
    public int OsdHPos { get; set; }
    public int OsdVPos { get; set; }
    public int OsdTimeout { get; set; }
    public int OsdTransparency { get; set; }
    public int OsdStyle { get; set; }
    public int OsdLanguage { get; set; }

    public MonitorFeatures DeepClone() => this with
    {
        SixAxisHue = SixAxisHue with { },
        SixAxisSaturation = SixAxisSaturation with { }
    };

    public ProfileSnapshot ToProfileSnapshot() => new()
    {
        DisplayMode = DisplayMode,
        Brightness = Brightness,
        Contrast = Contrast,
        BlackEqualizer = BlackEqualizer,
        Sharpness = Sharpness,
        Overdrive = Overdrive,
        OverdriveUser = OverdriveUser,
        Mprt = Mprt,
        ColorTemp = ColorTemp,
        ColorTempRed = ColorTempRed,
        ColorTempGreen = ColorTempGreen,
        ColorTempBlue = ColorTempBlue,
        BlackLevelRed = BlackLevelRed,
        BlackLevelGreen = BlackLevelGreen,
        BlackLevelBlue = BlackLevelBlue,
        Gamma = Gamma,
        ColorSpace = ColorSpace,
        BlueLightFilter = BlueLightFilter,
        Dcr = Dcr,
        AdaptiveSync = AdaptiveSync,
        AspectRatio = AspectRatio,
        SixAxisHue = SixAxisHue,
        SixAxisSaturation = SixAxisSaturation
    };
}
