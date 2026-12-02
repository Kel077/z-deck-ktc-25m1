using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Transport;

namespace KtcZowiePanel.App;

public sealed record LinkHealthAlert(
    string Code,
    string Severity, // "ok" | "warn" | "error"
    string Title,
    string Detail);

public sealed record SelfHealStatus(
    bool Enabled,
    bool AutoApplyOnStartup,
    DateTimeOffset? LastHealAt,
    string? LastHealReason,
    string? LastHealProfileName,
    int LastHealMismatchCount,
    int TotalHealCount);

public sealed record LinkHealthSnapshot(
    MonitorIdentity Monitor,
    MonitorTimingReport? TimingReport,
    NvCapabilitiesSnapshot Nvidia,
    GpuLutStatus GpuLut,
    Mhc2Status Mhc2,
    CircadianStatus Circadian,
    SelfHealStatus SelfHeal,
    CurrentDisplayModeInfo? CurrentMode,
    IReadOnlyList<LinkHealthAlert> Alerts,
    bool IsGpuScaled43,
    double BandwidthGbps);

/// <summary>
/// Pure-logic DisplayPort / RTX 5090 / KTC 25M1 link health evaluator.
/// Cross-checks QueryDisplayConfig, DDC GetTimingReport, NVAPI Adaptive-Sync, and MonitorFeatures.
/// </summary>
internal static class LinkHealthEvaluator
{
    public static (IReadOnlyList<LinkHealthAlert> Alerts, bool IsGpuScaled43, double BandwidthGbps) Evaluate(
        MonitorIdentity monitor,
        MonitorFeatures features,
        MonitorTimingReport? timing,
        NvCapabilitiesSnapshot nvidia,
        AppPreferences prefs)
    {
        var alerts = new List<LinkHealthAlert>();
        int bpc = monitor.BitsPerChannel > 0 ? monitor.BitsPerChannel : 8;
        double bwGbps = monitor.PixelClockHz > 0
            ? Math.Round(monitor.PixelClockHz * (bpc * 3.0) / 1_000_000_000.0, 2)
            : 0;

        bool isGpuScaled43 = monitor.Width > 0 && monitor.TargetWidth > 0 &&
            (monitor.Width != monitor.TargetWidth || monitor.Height != monitor.TargetHeight) &&
            string.Equals(monitor.ScalingMode, "Stretched", StringComparison.OrdinalIgnoreCase);

        if (!monitor.Connected)
        {
            alerts.Add(new("disconnected", "error", "未检测到显示器连接", "请检查 DisplayPort 线缆与电源状态。"));
            return (alerts, isGpuScaled43, bwGbps);
        }

        // 1. Out-of-range / unstable timing check (GetTimingReport bit7 / bit6)
        if (timing is { OutOfRange: true })
        {
            alerts.Add(new("timing_out_of_range", "error", "显示器报告时序超出范围",
                $"GetTimingReport 状态字节 0x{timing.Value.StatusByte:X2} (bit7=1)，建议立即恢复原生 400 Hz。"));
        }

        // 2. Refresh rate drop check (allow intentional desktop power-save Hz or active QFT trial)
        bool qftOrIntentionalLower = nvidia.ActiveTrialPresetId != null ||
            (prefs.DesktopRefreshHz > 0 && Math.Abs(monitor.RefreshRateHz - prefs.DesktopRefreshHz) < 3.0) ||
            (monitor.VTotal > 1200 && monitor.PixelClockHz >= 930_000_000); // QFT timing active
        if (monitor.IsKtc25M1 && monitor.RefreshRateHz > 0 && monitor.RefreshRateHz < 395.0 && !qftOrIntentionalLower)
        {
            alerts.Add(new("refresh_below_400", "warn", $"当前刷新率 {monitor.RefreshRateHz:F1} Hz（低于 400 Hz）",
                "可能是线缆重握手或系统模式回落导致；可在「显卡与时序」一键恢复 1920×1080 @ 400 Hz。"));
        }

        // 3. Accidental Windows HDR enabled check (25M1 is 400nit SDR-first TN without local dimming)
        if (monitor.WindowsHdrEnabled)
        {
            alerts.Add(new("hdr_accidental", "warn", "Windows HDR 当前已开启",
                "KTC 25M1 峰值约 400 nit 且无局部调光，开 HDR 会引入 10-bit DSC 且影响 CS2 暗部观感；非 HDR 片源建议关闭。"));
        }

        // 4. VRR / MPRT hardware & NVAPI cross-check
        if (features.Mprt && features.AdaptiveSync)
        {
            alerts.Add(new("vrr_mprt_conflict", "error", "MPRT 与 Adaptive-Sync 同时标记开启",
                "两项硬件强互斥，请关闭其中一项后重新同步 OSD。"));
        }
        else if (features.AdaptiveSync && nvidia.AdaptiveSync.Available && nvidia.AdaptiveSync.DisabledInDriver)
        {
            alerts.Add(new("vrr_driver_disabled", "warn", "显示器已开 VRR，但 NVIDIA 驱动侧未启用 G-Sync",
                "显示器 0xCF=On 但 NVAPI 报告 Adaptive-Sync 已禁用，请在 NVIDIA App 中开启 G-Sync。"));
        }

        // 5. HBR3 bandwidth advisory for experimental 400 Hz high-VT overclock
        if (bwGbps > 24.5 && bpc == 8)
        {
            alerts.Add(new("hbr3_near_limit", "warn", $"链路带宽 {bwGbps:F2} Gbps（接近 HBR3 25.92 Gbps 上限）",
                "当前处于高像素时钟大消隐实验时序，若发现闪点或偶发黑屏请立即回滚至 935 MHz 原生时序。"));
        }

        // 6. Display-side 4:3 scaling warning vs GPU scaling
        if (monitor.Width > 0 && monitor.TargetWidth > 0 &&
            monitor.Width == monitor.TargetWidth && monitor.Width < 1920 &&
            monitor.IsKtc25M1)
        {
            alerts.Add(new("display_side_scaling", "warn", $"检测到显示器端缩放（{monitor.Width}×{monitor.Height}）",
                "显示器端缩放每次切屏都会触发 DP 重握手与 1–2s 黑屏并重载 RAM；推荐改用本面板的「GPU 拉伸 4:3」。"));
        }

        if (alerts.Count == 0)
        {
            string modeNote = monitor.VTotal > 1200 && monitor.PixelClockHz >= 930_000_000
                ? $"QFT 大消隐已锁定（VBlank {monitor.VBlankUs:F0} µs）"
                : isGpuScaled43
                    ? $"GPU 拉伸 {monitor.Width}×{monitor.Height} → {monitor.TargetWidth}×{monitor.TargetHeight}（零黑屏）"
                    : $"原生 {monitor.Width}×{monitor.Height} @ {monitor.RefreshRateHz:F2} Hz · {bpc} bpc {monitor.ColorEncoding}";
            alerts.Add(new("healthy", "ok", "DisplayPort 链路与驱动状态健康", modeNote));
        }

        return (alerts, isGpuScaled43, bwGbps);
    }
}
