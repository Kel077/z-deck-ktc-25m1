using KtcZowiePanel.Core.Models;

namespace KtcZowiePanel.Core.Transport;

public sealed record DdcMonitor(string DevicePath, string DeviceId, string Description, int PhysicalIndex, bool HasPhysicalHandle);
public readonly record struct VcpReading(int Current, int Max, int Type);
public readonly record struct MonitorTimingReport(int HorizontalRaw, int VerticalCentiHz, byte StatusByte)
{
    public double HorizontalKhz => Math.Round(HorizontalRaw / 100.0, 2);
    public double VerticalHz => Math.Round(VerticalCentiHz / 100.0, 2);
    public bool OutOfRange => (StatusByte & 0x80) != 0;
    public bool Unstable => (StatusByte & 0x40) != 0;
    public bool Stable => !OutOfRange && !Unstable;
}

public interface IDdcTransport : IDisposable
{
    IReadOnlyList<DdcMonitor> EnumerateMonitors();
    VcpReading Read(DdcMonitor monitor, byte code);
    void Write(DdcMonitor monitor, byte code, uint value);
    uint GetCapabilitiesLength(DdcMonitor monitor);
    string ReadCapabilities(DdcMonitor monitor, uint length);
    void ResetCurrentMode(DdcMonitor monitor);
    void FactoryReset(DdcMonitor monitor, bool confirmed);
    MonitorTimingReport? GetTimingReport(DdcMonitor monitor) => null;
}

public interface IDisplayInfoProvider
{
    MonitorIdentity GetDisplayInfo(DdcMonitor monitor);
}
