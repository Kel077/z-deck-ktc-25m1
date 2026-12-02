namespace KtcZowiePanel.Core.Models;

public sealed record PartialSixAxisValues
{
    public int? Red { get; set; }
    public int? Yellow { get; set; }
    public int? Green { get; set; }
    public int? Cyan { get; set; }
    public int? Blue { get; set; }
    public int? Magenta { get; set; }

    public static implicit operator PartialSixAxisValues(SixAxisValues values) => new()
    {
        Red = values.Red,
        Yellow = values.Yellow,
        Green = values.Green,
        Cyan = values.Cyan,
        Blue = values.Blue,
        Magenta = values.Magenta
    };
}

public sealed record ProfileSnapshot
{
    public int? DisplayMode { get; set; }
    public int? Brightness { get; set; }
    public int? Contrast { get; set; }
    public int? BlackEqualizer { get; set; }
    public int? Sharpness { get; set; }
    public int? Overdrive { get; set; }
    private int? _overdriveUser;
    internal bool HasOverdriveUser { get; private set; }
    public int? OverdriveUser
    {
        get => _overdriveUser;
        set { _overdriveUser = value; HasOverdriveUser = true; }
    }
    public bool? Mprt { get; set; }
    public int? ColorTemp { get; set; }
    public int? ColorTempRed { get; set; }
    public int? ColorTempGreen { get; set; }
    public int? ColorTempBlue { get; set; }
    public int? BlackLevelRed { get; set; }
    public int? BlackLevelGreen { get; set; }
    public int? BlackLevelBlue { get; set; }
    public int? Gamma { get; set; }
    public int? ColorSpace { get; set; }
    public int? BlueLightFilter { get; set; }
    public bool? Dcr { get; set; }
    public bool? AdaptiveSync { get; set; }
    public int? AspectRatio { get; set; }
    public PartialSixAxisValues? SixAxisHue { get; set; }
    public PartialSixAxisValues? SixAxisSaturation { get; set; }
}
