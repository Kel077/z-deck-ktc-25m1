using static KtcZowiePanel.Core.Protocol.Ktc25M1VcpMap;

namespace KtcZowiePanel.Core.Protocol;

public static class CascadeMatrix
{
    private static readonly IReadOnlyDictionary<byte, IReadOnlyList<VcpFeatureDescriptor>> Dependencies =
        new Dictionary<byte, IReadOnlyList<VcpFeatureDescriptor>>
        {
            [0xDC] = Array.AsReadOnly(FastGroup.Concat(ColorGroup).Concat(GamingGroup).ToArray()),
            [0xE1] = Keys("adaptiveSync", "brightness", "dcr", "hdr", "overdrive"),
            [0xCF] = Keys("mprt", "aspectRatio"),
            [0xE9] = Keys("hdrActive", "brightness", "contrast", "blackEqualizer", "mprt", "colorSpace", "gamma", "colorTemp"),
            [0xF1] = Array.AsReadOnly(Keys("colorTemp", "gamma", "blueLightFilter").Concat(Hue).Concat(Saturation).ToArray()),
            [0x14] = Keys("colorTempRed", "colorTempGreen", "colorTempBlue", "blueLightFilter"),
            [0xF3] = Keys("brightness", "contrast", "mprt"),
            [0xE0] = Keys("overdriveUser"),
            [0x0A] = Readable,
            [0x04] = Readable
        };

    public static IReadOnlyList<VcpFeatureDescriptor> Get(byte code, int value) =>
        (code != 0xE0 || value == 6) && Dependencies.TryGetValue(code, out var fields) ? fields : [];

    public static int DelayMilliseconds(byte code) => code switch
    {
        0x04 or 0x0A => 1000,
        0xE9 => 600,
        0xE0 => 0,
        _ => 300
    };

    private static IReadOnlyList<VcpFeatureDescriptor> Keys(params string[] keys) =>
        Array.AsReadOnly(keys.Select(k => ByKey[k]).ToArray());
}
