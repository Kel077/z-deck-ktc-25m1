namespace KtcZowiePanel.App;

public sealed record CircadianConfig
{
    public bool Enabled { get; init; }
    /// <summary>Daytime start hour (0..23), e.g. 8 = 08:00.</summary>
    public int DayStartHour { get; init; } = 8;
    /// <summary>Nighttime transition start hour (0..23), e.g. 20 = 20:00.</summary>
    public int NightStartHour { get; init; } = 20;
    /// <summary>Smooth cosine ramp duration in minutes (15..180).</summary>
    public int TransitionMinutes { get; init; } = 60;
    public int DayBrightness { get; init; } = 76;
    public int NightBrightness { get; init; } = 42;
    /// <summary>0..100 smooth GPU 16-bit ramp warmth at night (avoids coarse 25-step 0xFB jumps).</summary>
    public int NightWarmth { get; init; } = 40;
    public bool PauseInGame { get; init; } = true;
}

public sealed record CircadianStatus(
    bool Enabled,
    bool PausedForGame,
    double NightFactor,
    int TargetBrightness,
    int TargetWarmth,
    string PhaseLabel,
    DateTimeOffset? LastAppliedAt);

/// <summary>
/// Smooth time-of-day brightness (DDC 0x10 RAM-only, zero NVRAM wear) and warmth (GPU 16-bit LUT) scheduler.
/// Automatically pauses while a game is matched by AutoGameMode.
/// </summary>
internal sealed class CircadianService
{
    /// <summary>
    /// Computes smooth cosine-eased night factor (0.0 = full day, 1.0 = full night) for a given local time.
    /// Exposed as public static for unit testing.
    /// </summary>
    public static (double NightFactor, int TargetBrightness, int TargetWarmth, string Phase) Evaluate(
        CircadianConfig cfg, TimeSpan localTime)
    {
        int dayMin = Math.Clamp(cfg.DayStartHour, 0, 23) * 60;
        int nightMin = Math.Clamp(cfg.NightStartHour, 0, 23) * 60;
        int ramp = Math.Clamp(cfg.TransitionMinutes, 15, 180);
        double now = localTime.TotalMinutes;

        double factor;
        string phase;
        if (dayMin == nightMin)
        {
            factor = 0;
            phase = "日间";
        }
        else if (dayMin < nightMin)
        {
            // Typical schedule: day 08:00 -> night 20:00
            if (now >= dayMin + ramp && now < nightMin)
            {
                factor = 0;
                phase = "日间";
            }
            else if (now >= nightMin + ramp || now < dayMin)
            {
                factor = 1;
                phase = "夜间护眼";
            }
            else if (now >= nightMin && now < nightMin + ramp)
            {
                double t = (now - nightMin) / ramp;
                factor = 0.5 - 0.5 * Math.Cos(Math.PI * t);
                phase = "日落过渡";
            }
            else
            {
                // Dawn ramp: dayMin .. dayMin + ramp
                double t = (now - dayMin) / ramp;
                factor = 0.5 + 0.5 * Math.Cos(Math.PI * t);
                phase = "日出过渡";
            }
        }
        else
        {
            // Inverted schedule (e.g. night shift): nightStart < dayStart
            if (now >= nightMin + ramp && now < dayMin)
            {
                factor = 1;
                phase = "夜间护眼";
            }
            else if (now >= dayMin + ramp || now < nightMin)
            {
                factor = 0;
                phase = "日间";
            }
            else if (now >= dayMin && now < dayMin + ramp)
            {
                double t = (now - dayMin) / ramp;
                factor = 0.5 + 0.5 * Math.Cos(Math.PI * t);
                phase = "日出过渡";
            }
            else
            {
                double t = (now - nightMin) / ramp;
                factor = 0.5 - 0.5 * Math.Cos(Math.PI * t);
                phase = "日落过渡";
            }
        }

        factor = Math.Clamp(factor, 0.0, 1.0);
        int dayB = Math.Clamp(cfg.DayBrightness, 0, 100);
        int nightB = Math.Clamp(cfg.NightBrightness, 0, 100);
        int targetB = (int)Math.Round(dayB + (nightB - dayB) * factor);
        int targetW = (int)Math.Round(Math.Clamp(cfg.NightWarmth, 0, 100) * factor);
        return (Math.Round(factor, 3), targetB, targetW, phase);
    }
}
