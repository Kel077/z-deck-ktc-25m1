using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using KtcZowiePanel.Core.Protocol;
using Microsoft.Win32.SafeHandles;
using static KtcZowiePanel.Core.Transport.MonitorNative;

namespace KtcZowiePanel.Core.Transport;

public sealed class Win32DdcTransport : IDdcTransport
{
    private readonly object _gate = new();
    private readonly List<PhysicalGroup> _groups = [];
    private readonly Dictionary<DdcMonitor, nint> _handles = new(ReferenceEqualityComparer.Instance);
    private bool _disposed;

    private sealed class PhysicalGroup : SafeHandleZeroOrMinusOneIsInvalid
    {
        private readonly uint _count;
        private PhysicalGroup(uint count) : base(true) => _count = count;

        internal static PhysicalGroup? Open(nint logical, uint count)
        {
            int bytes = checked((int)count * Marshal.SizeOf<PhysicalMonitor>());
            nint buffer = Marshal.AllocHGlobal(bytes);
            if (!GetPhysicalMonitorsFromHMONITOR(logical, count, buffer))
            {
                Marshal.FreeHGlobal(buffer);
                return null;
            }
            var group = new PhysicalGroup(count);
            group.SetHandle(buffer);
            return group;
        }

        internal PhysicalMonitor At(int index) => Marshal.PtrToStructure<PhysicalMonitor>(
            handle + index * Marshal.SizeOf<PhysicalMonitor>());

        protected override bool ReleaseHandle()
        {
            bool ok = DestroyPhysicalMonitors(_count, handle);
            Marshal.FreeHGlobal(handle);
            return ok;
        }
    }

    public IReadOnlyList<DdcMonitor> EnumerateMonitors()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ReleaseGroups();
            if (!OperatingSystem.IsWindows()) return [];
            var logical = new List<nint>();
            if (!EnumDisplayMonitors(0, 0, (h, _, _, _) => { logical.Add(h); return true; }, 0))
                throw LastError();
            var monitors = new List<DdcMonitor>();
            try
            {
                foreach (var h in logical)
                {
                    var os = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
                    if (!GetMonitorInfo(h, ref os)) continue;
                    PhysicalGroup? group = null;
                    if (GetNumberOfPhysicalMonitorsFromHMONITOR(h, out var count) && count > 0)
                        group = PhysicalGroup.Open(h, count);
                    if (group != null) _groups.Add(group);
                    int devices = group == null ? 1 : checked((int)count);
                    for (int i = 0; i < devices; i++)
                    {
                        var child = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
                        EnumDisplayDevices(os.Device, (uint)i, ref child, 1); // EDD_GET_DEVICE_INTERFACE_NAME
                        var physical = group?.At(i);
                        var monitor = new DdcMonitor(os.Device, child.DeviceId ?? "",
                            physical?.Description ?? child.Description ?? "", i, physical.HasValue);
                        monitors.Add(monitor);
                        if (physical.HasValue) _handles.Add(monitor, physical.Value.Handle);
                    }
                }
                return monitors.OrderByDescending(m => WindowsDisplayInfoProvider.IsKtc25M1(m.DeviceId, m.Description))
                    .ThenByDescending(m => m.HasPhysicalHandle).ToArray();
            }
            catch
            {
                ReleaseGroups();
                throw;
            }
        }
    }

    public VcpReading Read(DdcMonitor monitor, byte code)
    {
        lock (_gate)
        {
            if (!GetVCPFeatureAndVCPFeatureReply(Resolve(monitor), code, out var type, out var current, out var max))
                throw LastError();
            return new(checked((int)current), checked((int)max), type);
        }
    }

    public void Write(DdcMonitor monitor, byte code, uint value)
    {
        if (!Ktc25M1VcpMap.ByCode.TryGetValue(code, out var field) || !field.IsWritable)
            throw new ArgumentException($"VCP 0x{code:X2} 不在通用写入白名单。", nameof(code));
        field.Validate(value);
        // KTC 25M1 firmware off-by-one workaround: writing 0xCB stores (value - 1), while mirror register 0x68 stores exact 0..5.
        if (code == 0xCB)
        {
            if (value <= 5) WriteNative(monitor, 0x68, value);
            else WriteNative(monitor, 0xCB, value + 1);
            return;
        }
        WriteNative(monitor, code, value);
    }

    public MonitorTimingReport? GetTimingReport(DdcMonitor monitor)
    {
        lock (_gate)
        {
            if (!MonitorNative.GetTimingReport(Resolve(monitor), out var r))
                throw LastError();
            return new MonitorTimingReport(checked((int)r.HorizontalFrequencyInHZ), checked((int)r.VerticalFrequencyInHZ), r.TimingStatusByte);
        }
    }

    public void ResetCurrentMode(DdcMonitor monitor) => WriteNative(monitor, 0x0A, 1);

    public void FactoryReset(DdcMonitor monitor, bool confirmed)
    {
        if (!confirmed) throw new ArgumentException("恢复出厂设置需要明确确认。", nameof(confirmed));
        WriteNative(monitor, 0x04, 1);
    }

    private void WriteNative(DdcMonitor monitor, byte code, uint value)
    {
        lock (_gate)
            if (!SetVCPFeature(Resolve(monitor), code, value)) throw LastError();
    }

    public uint GetCapabilitiesLength(DdcMonitor monitor)
    {
        lock (_gate)
        {
            if (!GetCapabilitiesStringLength(Resolve(monitor), out var length)) throw LastError();
            if (length is 0 or > 65536) throw new IOException($"Capabilities 长度异常 ({length})。");
            return length;
        }
    }

    public string ReadCapabilities(DdcMonitor monitor, uint length)
    {
        if (length is 0 or > 65536) throw new ArgumentOutOfRangeException(nameof(length));
        lock (_gate)
        {
            var bytes = new byte[length];
            if (!CapabilitiesRequestAndCapabilitiesReply(Resolve(monitor), bytes, length)) throw LastError();
            int end = Array.IndexOf(bytes, (byte)0);
            return Encoding.ASCII.GetString(bytes, 0, end < 0 ? bytes.Length : end);
        }
    }

    private nint Resolve(DdcMonitor monitor)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("DDC/CI 需要 Windows 交互桌面。");
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _handles.TryGetValue(monitor, out var h) ? h : throw new IOException("物理显示器已断开或句柄已失效。");
    }

    private static Win32Exception LastError() => new(Marshal.GetLastWin32Error());

    private void ReleaseGroups()
    {
        _handles.Clear();
        foreach (var group in _groups) group.Dispose();
        _groups.Clear();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            ReleaseGroups();
        }
    }
}
