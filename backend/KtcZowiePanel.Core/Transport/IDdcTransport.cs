using KtcZowiePanel.Core.Models;

namespace KtcZowiePanel.Core.Transport;

public sealed record DdcMonitor(string DevicePath, string DeviceId, string Description, int PhysicalIndex, bool HasPhysicalHandle);
public readonly record struct VcpReading(int Current, int Max, int Type);

public interface IDdcTransport : IDisposable
{
    IReadOnlyList<DdcMonitor> EnumerateMonitors();
    VcpReading Read(DdcMonitor monitor, byte code);
    void Write(DdcMonitor monitor, byte code, uint value);
    uint GetCapabilitiesLength(DdcMonitor monitor);
    string ReadCapabilities(DdcMonitor monitor, uint length);
    void ResetCurrentMode(DdcMonitor monitor);
    void FactoryReset(DdcMonitor monitor, bool confirmed);
}

public interface IDisplayInfoProvider
{
    MonitorIdentity GetDisplayInfo(DdcMonitor monitor);
}
