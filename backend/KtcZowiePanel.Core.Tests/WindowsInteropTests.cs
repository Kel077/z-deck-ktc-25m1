using System.Runtime.InteropServices;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Transport;
using static KtcZowiePanel.Core.Transport.DisplayConfigNative;

namespace KtcZowiePanel.Core.Tests;

public class WindowsInteropTests
{
    [Fact]
    public void InteropLayoutsMatchWindowsSdk()
    {
        Assert.Equal(220, Marshal.SizeOf<DeviceMode>());
        Assert.Equal(72, Marshal.SizeOf<DisplayPath>());
        Assert.Equal(64, Marshal.SizeOf<ModeInfo>());
        Assert.Equal(48, Marshal.SizeOf<Target>());
        Assert.Equal(20, Marshal.SizeOf<Header>());
        Assert.Equal(84, Marshal.SizeOf<SourceName>());
        Assert.Equal(420, Marshal.SizeOf<TargetName>());
        Assert.Equal(32, Marshal.SizeOf<AdvancedColor>());
        Assert.Equal(36, Marshal.SizeOf<AdvancedColor2>());
        Assert.Equal(104, Marshal.SizeOf<MonitorNative.MonitorInfo>());
        Assert.Equal(840, Marshal.SizeOf<MonitorNative.DisplayDevice>());
        Assert.Equal(256 + IntPtr.Size, Marshal.SizeOf<MonitorNative.PhysicalMonitor>());
        Assert.Equal(184, (int)Marshal.OffsetOf<DeviceMode>(nameof(DeviceMode.Frequency)));
    }

    [Fact]
    public void RefreshRateUsesPhysicalRationalThenPathThenDesktopMode()
    {
        var actual = new Rational { Numerator = 399980, Denominator = 1000 };
        var path = new Rational { Numerator = 400, Denominator = 1 };
        Assert.Equal(399.98, WindowsDisplayInfoProvider.RefreshRate(actual, path, 400), 8);
        Assert.Equal(400, WindowsDisplayInfoProvider.RefreshRate(default, path, 60));
        Assert.Equal(400, WindowsDisplayInfoProvider.RefreshRate(default, default, 400));
        Assert.Equal("DisplayPort", WindowsDisplayInfoProvider.Connector(10));
        Assert.Equal("HDMI", WindowsDisplayInfoProvider.Connector(5));
        Assert.Equal("Unknown", WindowsDisplayInfoProvider.Connector(-1));
        Assert.True(WindowsDisplayInfoProvider.IsKtc25M1(@"DISPLAY\SKG2513\1", "Generic Monitor"));
        Assert.True(WindowsDisplayInfoProvider.IsKtc25M1("", "KTC 25M1"));
        Assert.False(WindowsDisplayInfoProvider.IsKtc25M1(@"DISPLAY\SKG0001\1", "Generic Monitor"));
        Assert.Equal(@"DISPLAY\SKG2513\5&123", WindowsDisplayInfoProvider.PnpId(@"\\?\DISPLAY#SKG2513#5&123#{guid}"));
    }

    [Fact]
    public async Task NonWindowsDefaultControllerAndTransportNeverLoadWindowsDlls()
    {
        if (OperatingSystem.IsWindows()) return;
        using var transport = new Win32DdcTransport();
        var fakeDevice = FakeDdcTransport.Ktc;
        Assert.Empty(transport.EnumerateMonitors());
        Assert.False(new WindowsDisplayInfoProvider().GetDisplayInfo(fakeDevice).Connected);
        Assert.Throws<PlatformNotSupportedException>(() => transport.Read(fakeDevice, 0x10));
        Assert.Throws<PlatformNotSupportedException>(() => transport.Write(fakeDevice, 0x10, 1));
        Assert.Throws<PlatformNotSupportedException>(() => transport.GetCapabilitiesLength(fakeDevice));
        Assert.Throws<PlatformNotSupportedException>(() => transport.ReadCapabilities(fakeDevice, 5));
        Assert.Throws<ArgumentException>(() => transport.Write(fakeDevice, 0x04, 1));
        Assert.Throws<ArgumentException>(() => transport.Write(fakeDevice, 0xD6, 1));
        Assert.Throws<ArgumentException>(() => transport.FactoryReset(fakeDevice, false));
        await using var controller = MonitorController.CreateDefault();
        var data = await controller.SyncAllAsync();
        Assert.Equal("disconnected", data.Telemetry.SyncState);
        Assert.False(data.Monitor.Connected);
        Assert.Empty(controller.GetRecentLogs());
    }
}
