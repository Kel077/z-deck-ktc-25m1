using System.Collections.Frozen;

namespace KtcZowiePanel.Core.Protocol;

public static class Ktc25M1VcpMap
{
    public const int DeviceIdCurrent = 1428;
    public const int DeviceIdMaximum = 32224;
    private static readonly string[] Toggle = ["Off", "On"];

    public static readonly IReadOnlyList<VcpFeatureDescriptor> All = Array.AsReadOnly<VcpFeatureDescriptor>(
    [
        new("displayMode", 0xDC, VcpGroup.Fast, VcpAccess.ReadWrite, 1, 8, labels: ["Player 1", "Player 2", "Player 3", "Standard", "Movie", "RTS", "FPS1", "FPS2"],
            get: f => f.DisplayMode, set: (f, v) => f.DisplayMode = v!.Value),
        new("brightness", 0x10, VcpGroup.Fast, VcpAccess.ReadWrite, 0, 100,
            get: f => f.Brightness, set: (f, v) => f.Brightness = v!.Value),
        new("contrast", 0x12, VcpGroup.Fast, VcpAccess.ReadWrite, 0, 100,
            get: f => f.Contrast, set: (f, v) => f.Contrast = v!.Value),
        new("blackEqualizer", 0x2E, VcpGroup.Fast, VcpAccess.ReadWrite, 0, 100, step: 5,
            get: f => f.BlackEqualizer, set: (f, v) => f.BlackEqualizer = v!.Value),
        new("sharpness", 0x87, VcpGroup.Fast, VcpAccess.ReadWrite, 0, 10,
            get: f => f.Sharpness, set: (f, v) => f.Sharpness = v!.Value),
        new("overdrive", 0xE0, VcpGroup.Fast, VcpAccess.ReadWrite, 1, 6, labels: ["Off", "Standard", "Advanced", "Ultra Fast", "Auto", "User"],
            get: f => f.Overdrive, set: (f, v) => f.Overdrive = v!.Value),
        new("overdriveUser", 0xBF, VcpGroup.Fast, VcpAccess.Conditional, 0, 100,
            get: f => f.OverdriveUser, set: (f, v) => f.OverdriveUser = v),
        new("mprt", 0xE1, VcpGroup.Fast, VcpAccess.ReadWrite, 0, 1, boolean: true, labels: Toggle,
            get: f => f.Mprt ? 1 : 0, set: (f, v) => f.Mprt = v!.Value != 0),
        new("colorTemp", 0x14, VcpGroup.Color, VcpAccess.ReadWrite, 1, 5, labels: ["Preset", "Normal", "Warm", "Cool", "User"],
            get: f => f.ColorTemp, set: (f, v) => f.ColorTemp = v!.Value),
        new("colorTempRed", 0x16, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.ColorTempRed, set: (f, v) => f.ColorTempRed = v!.Value),
        new("colorTempGreen", 0x18, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.ColorTempGreen, set: (f, v) => f.ColorTempGreen = v!.Value),
        new("colorTempBlue", 0x1A, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.ColorTempBlue, set: (f, v) => f.ColorTempBlue = v!.Value),
        new("blackLevelRed", 0x6C, VcpGroup.Color, VcpAccess.ReadWrite, 0, 255,
            get: f => f.BlackLevelRed, set: (f, v) => f.BlackLevelRed = v!.Value),
        new("blackLevelGreen", 0x6E, VcpGroup.Color, VcpAccess.ReadWrite, 0, 255,
            get: f => f.BlackLevelGreen, set: (f, v) => f.BlackLevelGreen = v!.Value),
        new("blackLevelBlue", 0x70, VcpGroup.Color, VcpAccess.ReadWrite, 0, 255,
            get: f => f.BlackLevelBlue, set: (f, v) => f.BlackLevelBlue = v!.Value),
        new("gamma", 0x72, VcpGroup.Color, VcpAccess.ReadWrite, 0, 4, labels: ["Off", "1.8", "2.0", "2.2", "2.4"],
            get: f => f.Gamma, set: (f, v) => f.Gamma = v!.Value),
        new("colorSpace", 0xF1, VcpGroup.Color, VcpAccess.ReadWrite, 0, 2, labels: ["Native", "sRGB", "DCI-P3"],
            get: f => f.ColorSpace, set: (f, v) => f.ColorSpace = v!.Value),
        new("colorDomain", 0xFD, VcpGroup.Color, VcpAccess.ReadWrite, 0, 2, labels: ["Auto", "RGB", "YUV"],
            get: f => f.ColorDomain, set: (f, v) => f.ColorDomain = v!.Value),
        new("blueLightFilter", 0xFB, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100, step: 25,
            get: f => f.BlueLightFilter, set: (f, v) => f.BlueLightFilter = v!.Value),
        new("dcr", 0xF3, VcpGroup.Color, VcpAccess.ReadWrite, 0, 1, boolean: true, labels: Toggle,
            get: f => f.Dcr ? 1 : 0, set: (f, v) => f.Dcr = v!.Value != 0),
        new("hdr", 0xE9, VcpGroup.Color, VcpAccess.ReadWrite, 0, 1, labels: ["Off", "Auto/On"],
            get: f => f.Hdr, set: (f, v) => f.Hdr = v!.Value),
        new("hdrActive", 0x01, VcpGroup.Color, VcpAccess.ReadOnly, 0, 1, boolean: true, labels: ["Off", "On"],
            get: f => f.HdrActive ? 1 : 0, set: (f, v) => f.HdrActive = v!.Value != 0),
        new("sixAxisHue.red", 0x9B, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisHue.Red, set: (f, v) => f.SixAxisHue.Red = v!.Value),
        new("sixAxisHue.yellow", 0x9C, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisHue.Yellow, set: (f, v) => f.SixAxisHue.Yellow = v!.Value),
        new("sixAxisHue.green", 0x9D, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisHue.Green, set: (f, v) => f.SixAxisHue.Green = v!.Value),
        new("sixAxisHue.cyan", 0x9E, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisHue.Cyan, set: (f, v) => f.SixAxisHue.Cyan = v!.Value),
        new("sixAxisHue.blue", 0x9F, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisHue.Blue, set: (f, v) => f.SixAxisHue.Blue = v!.Value),
        new("sixAxisHue.magenta", 0xA0, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisHue.Magenta, set: (f, v) => f.SixAxisHue.Magenta = v!.Value),
        new("sixAxisSaturation.red", 0x59, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisSaturation.Red, set: (f, v) => f.SixAxisSaturation.Red = v!.Value),
        new("sixAxisSaturation.yellow", 0x5A, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisSaturation.Yellow, set: (f, v) => f.SixAxisSaturation.Yellow = v!.Value),
        new("sixAxisSaturation.green", 0x5B, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisSaturation.Green, set: (f, v) => f.SixAxisSaturation.Green = v!.Value),
        new("sixAxisSaturation.cyan", 0x5C, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisSaturation.Cyan, set: (f, v) => f.SixAxisSaturation.Cyan = v!.Value),
        new("sixAxisSaturation.blue", 0x5D, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisSaturation.Blue, set: (f, v) => f.SixAxisSaturation.Blue = v!.Value),
        new("sixAxisSaturation.magenta", 0x5E, VcpGroup.Color, VcpAccess.ReadWrite, 0, 100,
            get: f => f.SixAxisSaturation.Magenta, set: (f, v) => f.SixAxisSaturation.Magenta = v!.Value),
        new("adaptiveSync", 0xCF, VcpGroup.Gaming, VcpAccess.ReadWrite, 0, 1, boolean: true, labels: Toggle,
            get: f => f.AdaptiveSync ? 1 : 0, set: (f, v) => f.AdaptiveSync = v!.Value != 0),
        new("overclock", 0xE3, VcpGroup.Gaming, VcpAccess.ReadWrite, 0, 1, boolean: true, labels: Toggle,
            get: f => f.Overclock ? 1 : 0, set: (f, v) => f.Overclock = v!.Value != 0),
        new("fpsCounter", 0xE4, VcpGroup.Gaming, VcpAccess.ReadWrite, 0, 1, boolean: true, labels: Toggle,
            get: f => f.FpsCounter ? 1 : 0, set: (f, v) => f.FpsCounter = v!.Value != 0),
        new("gameTimer", 0xAF, VcpGroup.Gaming, VcpAccess.ReadWrite, 0, 5, labels: ["Off", "15:00", "30:00", "45:00", "60:00", "90:00"],
            get: f => f.GameTimer, set: (f, v) => f.GameTimer = v!.Value),
        new("crosshair", 0xD8, VcpGroup.Gaming, VcpAccess.ReadWrite, 0, 10, labels: ["Off", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10"],
            get: f => f.Crosshair, set: (f, v) => f.Crosshair = v!.Value),
        new("inputSource", 0x60, VcpGroup.System, VcpAccess.Conditional, 15, 18, labels: ["DP1", "DP2", "HDMI1", "HDMI2"],
            get: f => f.InputSource, set: (f, v) => f.InputSource = v),
        new("aspectRatio", 0xDB, VcpGroup.System, VcpAccess.ReadWrite, 0, 2, labels: ["Full", "Aspect", "4:3 / 1:1"],
            get: f => f.AspectRatio, set: (f, v) => f.AspectRatio = v!.Value),
        new("volume", 0x63, VcpGroup.System, VcpAccess.ReadWrite, 0, 100,
            get: f => f.Volume, set: (f, v) => f.Volume = v!.Value),
        new("mute", 0x8D, VcpGroup.System, VcpAccess.ReadWrite, 0, 1, boolean: true, labels: Toggle,
            get: f => f.Mute ? 1 : 0, set: (f, v) => f.Mute = v!.Value != 0),
        new("indicatorLight", 0xEA, VcpGroup.System, VcpAccess.ReadWrite, 0, 1, boolean: true, labels: Toggle,
            get: f => f.IndicatorLight ? 1 : 0, set: (f, v) => f.IndicatorLight = v!.Value != 0),
        new("osdHPos", 0x90, VcpGroup.System, VcpAccess.ReadWrite, 0, 100,
            get: f => f.OsdHPos, set: (f, v) => f.OsdHPos = v!.Value),
        new("osdVPos", 0xAD, VcpGroup.System, VcpAccess.ReadWrite, 0, 100,
            get: f => f.OsdVPos, set: (f, v) => f.OsdVPos = v!.Value),
        new("osdTimeout", 0x3F, VcpGroup.System, VcpAccess.ReadWrite, 5, 60, step: 5,
            get: f => f.OsdTimeout, set: (f, v) => f.OsdTimeout = v!.Value),
        new("osdTransparency", 0xA7, VcpGroup.System, VcpAccess.ReadWrite, 0, 5, labels: ["0%", "20%", "40%", "60%", "80%", "100%"],
            get: f => f.OsdTransparency, set: (f, v) => f.OsdTransparency = v!.Value),
        new("osdStyle", 0xBE, VcpGroup.System, VcpAccess.ReadWrite, 0, 5, labels: ["霞光橙", "晶石蓝", "海棠红", "松柏绿", "4", "5"],
            get: f => f.OsdStyle, set: (f, v) => f.OsdStyle = v!.Value),
        new("osdLanguage", 0xCB, VcpGroup.System, VcpAccess.ReadWrite, 0, 8,
            get: f => f.OsdLanguage, set: (f, v) => f.OsdLanguage = v!.Value),
        new("resWidth", 0x22, VcpGroup.Telemetry, VcpAccess.ReadOnly, 0, 65535),
        new("resHeight", 0x32, VcpGroup.Telemetry, VcpAccess.ReadOnly, 0, 65535),
        new("usageHours", 0xC0, VcpGroup.Telemetry, VcpAccess.ReadOnly, 0, 65535),
        new("deviceId", 0xBD, VcpGroup.Telemetry, VcpAccess.ReadOnly, 0, 65535),
        new("verticalFrequency", 0xAE, VcpGroup.Telemetry, VcpAccess.ReadOnly, 0, 65535),
        new("displayFrequency", 0x7C, VcpGroup.Telemetry, VcpAccess.ReadOnly, 0, 255),
        new("powerMode", 0xD6, VcpGroup.Telemetry, VcpAccess.ReadOnly, 1, 5, labels: ["On", "", "", "Standby", "Off"]),
        new("resetCurrentMode", 0x0A, VcpGroup.Action, VcpAccess.Action, 1, 1),
        new("factoryReset", 0x04, VcpGroup.Action, VcpAccess.Action, 1, 1)
    ]);

    public static IReadOnlyDictionary<string, VcpFeatureDescriptor> ByKey { get; } =
        All.ToFrozenDictionary(d => d.Key, StringComparer.Ordinal);
    public static IReadOnlyDictionary<byte, VcpFeatureDescriptor> ByCode { get; } =
        All.ToFrozenDictionary(d => d.Code);

    public static IReadOnlyList<VcpFeatureDescriptor> FastGroup { get; } = Group(VcpGroup.Fast);
    public static IReadOnlyList<VcpFeatureDescriptor> ColorGroup { get; } = Group(VcpGroup.Color);
    public static IReadOnlyList<VcpFeatureDescriptor> GamingGroup { get; } = Group(VcpGroup.Gaming);
    public static IReadOnlyList<VcpFeatureDescriptor> SystemGroup { get; } = Group(VcpGroup.System);
    public static IReadOnlyList<VcpFeatureDescriptor> Readable { get; } = Array.AsReadOnly(All.Where(d => d.IsReadable).ToArray());
    public static IReadOnlyList<VcpFeatureDescriptor> Hue { get; } = Axes("sixAxisHue.");
    public static IReadOnlyList<VcpFeatureDescriptor> Saturation { get; } = Axes("sixAxisSaturation.");

    private static IReadOnlyList<VcpFeatureDescriptor> Group(VcpGroup group) =>
        Array.AsReadOnly(All.Where(d => d.Group == group).ToArray());
    private static IReadOnlyList<VcpFeatureDescriptor> Axes(string prefix) =>
        Array.AsReadOnly(All.Where(d => d.Key.StartsWith(prefix, StringComparison.Ordinal)).ToArray());
}
