using System.Runtime.InteropServices;
using KtcZowiePanel.Core.Models;
using static KtcZowiePanel.Core.Transport.DisplayConfigNative;

namespace KtcZowiePanel.Core.Transport;

public sealed class WindowsDisplayInfoProvider : IDisplayInfoProvider
{
    public MonitorIdentity GetDisplayInfo(DdcMonitor monitor)
    {
        if (!OperatingSystem.IsWindows()) return new();
        var identity = new MonitorIdentity { DevicePath = monitor.DevicePath, Connected = true };
        var mode = new DeviceMode { Size = (ushort)Marshal.SizeOf<DeviceMode>() };
        bool hasMode = EnumDisplaySettingsEx(monitor.DevicePath, -1, ref mode, 0);
        if (hasMode)
        {
            identity.Width = (int)mode.Width;
            identity.Height = (int)mode.Height;
            identity.BitsPerPixel = (int)mode.BitsPerPixel;
            identity.RefreshRateHz = mode.Frequency > 1 ? mode.Frequency : 0;
        }

        string name = monitor.Description, pnp = PnpId(monitor.DeviceId);
        if (FindPath(monitor, pnp) is { } match)
        {
            var (target, targetName, signal, width, height) = match;
            if (!string.IsNullOrWhiteSpace(targetName.FriendlyName)) name = targetName.FriendlyName;
            if (!string.IsNullOrWhiteSpace(targetName.DevicePath)) pnp = PnpId(targetName.DevicePath);
            identity.RefreshRateHz = RefreshRate(signal, target.RefreshRate, identity.RefreshRateHz);
            if (identity.Width == 0) identity.Width = (int)width;
            if (identity.Height == 0) identity.Height = (int)height;
            identity.ConnectorType = Connector(target.OutputTechnology);
            var color = new AdvancedColor { Header = Header.For<AdvancedColor>(9, target.Adapter, target.Id) };
            if (DisplayConfigGetDeviceInfo(ref color) == 0)
            {
                identity.WindowsHdrEnabled = (color.Flags & 2) != 0 && (color.Flags & 4) == 0;
                if (identity.BitsPerPixel == 0 && color.BitsPerChannel != 0) identity.BitsPerPixel = (int)color.BitsPerChannel * 4;
            }
            // Recent Windows 11 releases distinguish HDR (ActiveColorMode == 2) from wide-gamut SDR.
            var color2 = new AdvancedColor2 { Header = Header.For<AdvancedColor2>(15, target.Adapter, target.Id) };
            if (DisplayConfigGetDeviceInfo(ref color2) == 0)
            {
                identity.WindowsHdrEnabled = color2.ActiveColorMode == 2;
                if (identity.BitsPerPixel == 0 && color2.BitsPerChannel != 0) identity.BitsPerPixel = (int)color2.BitsPerChannel * 4;
            }
        }
        else if (!hasMode)
        {
            identity.Connected = false;
        }
        string[] parts = pnp.Split('\\');
        string product = parts.Length > 1 ? parts[1] : "";
        identity.Id = pnp.Length > 0 ? pnp : $"{monitor.DevicePath}#{monitor.PhysicalIndex}";
        identity.Manufacturer = product.Length >= 3 ? product[..3] : "";
        identity.IsKtc25M1 = IsKtc25M1(pnp, name);
        if (identity.IsKtc25M1 && identity.Manufacturer.Length == 0) identity.Manufacturer = "SKG";
        identity.ModelName = identity.IsKtc25M1 ? "25M1" : name;
        identity.DisplayTitle = identity.IsKtc25M1 ? "KTC 25M1 (400Hz Fast-TN)" : name;
        return identity;
    }

    internal static string PnpId(string path)
    {
        var parts = path.Split('#');
        if (parts.Length >= 3 && parts[0].EndsWith("DISPLAY", StringComparison.OrdinalIgnoreCase))
            return $@"DISPLAY\{parts[1]}\{parts[2]}";
        return path;
    }

    internal static bool IsKtc25M1(string deviceId, string name) =>
        PnpId(deviceId).Split('\\').ElementAtOrDefault(1)?.Equals("SKG2513", StringComparison.OrdinalIgnoreCase) == true ||
        name.Contains("25M1", StringComparison.OrdinalIgnoreCase);

    internal static string Connector(int technology) => technology switch
    {
        5 => "HDMI",
        10 or 11 or 18 => "DisplayPort", // external, embedded, or DisplayPort USB tunnel
        _ => "Unknown"
    };

    internal static double RefreshRate(Rational signal, Rational path, double fallback) =>
        signal.Hertz > 0 ? signal.Hertz : path.Hertz > 0 ? path.Hertz : fallback;

    private static (Target, TargetName, Rational, uint, uint)? FindPath(DdcMonitor monitor, string pnp)
    {
        const uint activePaths = 2;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (GetDisplayConfigBufferSizes(activePaths, out var pc, out var mc) != 0) break;
            var paths = new DisplayPath[pc];
            var modes = new ModeInfo[mc];
            int result = QueryDisplayConfig(activePaths, ref pc, paths, ref mc, modes, 0);
            if (result == 122) continue; // ERROR_INSUFFICIENT_BUFFER: topology changed between calls.
            if (result != 0) break;
            var matches = new List<(Target, TargetName, Rational, uint, uint)>();
            for (int i = 0; i < pc; i++)
            {
                var source = paths[i].Source;
                var sourceName = new SourceName { Header = Header.For<SourceName>(1, source.Adapter, source.Id) };
                if (DisplayConfigGetDeviceInfo(ref sourceName) != 0 ||
                    !string.Equals(sourceName.Name, monitor.DevicePath, StringComparison.OrdinalIgnoreCase)) continue;

                var target = paths[i].Target;
                var name = new TargetName { Header = Header.For<TargetName>(2, target.Adapter, target.Id) };
                DisplayConfigGetDeviceInfo(ref name);
                uint index = target.ModeIndex; // QDC_ONLY_ACTIVE_PATHS uses legacy mode indices.
                var targetMode = index < mc && modes[index].Type == 2 ? modes[index] : default;
                var sourceMode = source.ModeIndex < mc && modes[source.ModeIndex].Type == 1 ? modes[source.ModeIndex] : default;
                uint width = sourceMode.SourceWidth != 0 ? sourceMode.SourceWidth : targetMode.ActiveWidth;
                uint height = sourceMode.SourceHeight != 0 ? sourceMode.SourceHeight : targetMode.ActiveHeight;
                var match = (target, name, targetMode.VSyncFrequency, width, height);
                if (pnp.Length > 0 && pnp.Equals(PnpId(name.DevicePath ?? ""), StringComparison.OrdinalIgnoreCase))
                    return match;
                matches.Add(match);
            }
            if (monitor.PhysicalIndex < matches.Count) return matches[monitor.PhysicalIndex];
            break;
        }
        return null;
    }
}
