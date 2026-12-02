using System.Collections.Concurrent;
using System.Diagnostics;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;
using KtcZowiePanel.Core.Transport;

namespace KtcZowiePanel.Core.Tests;

internal sealed record BusCall(string Op, byte Code, int? Value, string DeviceId, long At, int ThreadId);

internal sealed class FakeDdcTransport : IDdcTransport
{
    internal static DdcMonitor Ktc { get; } = new("DISPLAY1", @"DISPLAY\SKG2513\A", "25M1", 0, true);
    internal DdcMonitor[] Devices { get; set; } = [Ktc];
    internal ConcurrentQueue<BusCall> Calls { get; } = new();
    internal Action<BusCall>? Before { get; set; }
    internal Action<BusCall>? AfterWrite { get; set; }
    internal Func<BusCall, bool> Accept { get; set; } = _ => true;
    internal bool Disposed { get; private set; }
    internal int Overlaps;
    private int _running;
    private readonly ConcurrentDictionary<(string, byte), VcpReading> _values = new();
    private readonly Dictionary<(string, byte), int> _failures = new();

    internal void Set(byte code, int value, string? device = null, int? max = null)
    {
        var field = Ktc25M1VcpMap.ByCode.GetValueOrDefault(code);
        _values[(device ?? Ktc.DeviceId, code)] = new(value, max ?? field?.Max ?? 100, 0);
    }

    internal void Fail(string op, byte code, int attempts)
    {
        lock (_failures) _failures[(op, code)] = attempts;
    }

    private T Call<T>(DdcMonitor d, string op, byte code, int? value, Func<BusCall, T> run)
    {
        if (Interlocked.Increment(ref _running) > 1) Interlocked.Increment(ref Overlaps);
        try
        {
            var call = new BusCall(op, code, value, d.DeviceId, Stopwatch.GetTimestamp(), Environment.CurrentManagedThreadId);
            Calls.Enqueue(call);
            Before?.Invoke(call);
            lock (_failures)
            {
                if (_failures.GetValueOrDefault((op, code)) > 0)
                {
                    _failures[(op, code)]--;
                    throw new IOException("模拟 DDC 传输失败");
                }
            }
            return run(call);
        }
        finally { Interlocked.Decrement(ref _running); }
    }

    public IReadOnlyList<DdcMonitor> EnumerateMonitors() => Devices.ToArray();

    public VcpReading Read(DdcMonitor monitor, byte code) => Call(monitor, "GET", code, null, _ =>
    {
        if (_values.TryGetValue((monitor.DeviceId, code), out var value)) return value;
        var field = Ktc25M1VcpMap.ByCode[code];
        int current = code switch
        {
            0xDC => 2, 0x10 => 80, 0x12 => 50, 0x2E => 65, 0x87 => 6, 0xE0 => 3, 0xE1 => 1,
            0x14 => 4, 0x16 => 43, 0x18 => 44, 0x1A => 50, 0x6C or 0x6E or 0x70 => 50, 0x72 => 4, 0xC0 => 688,
            0x7C => 144, 0xAE => 39502, 0x22 => 1920, 0x32 => 1080, 0x60 => 0,
            0xBD => monitor == Ktc ? 1428 : 0, >= 0x59 and <= 0x5E => 100, >= 0x9B and <= 0xA0 => 60,
            _ => field.Min
        };
        int max = code switch { 0x60 => 20672, 0xBD => 32224, _ => field.Max };
        return new VcpReading(current, max, 0);
    });

    public void Write(DdcMonitor monitor, byte code, uint value) => Call(monitor, "SET", code, (int)value, call =>
    {
        if (Accept(call))
        {
            Set(code, (int)value, monitor.DeviceId);
            if (code == 0xCF && value == 1) Set(0xE1, 0, monitor.DeviceId);
            if (code == 0xE1 && value == 1) Set(0xCF, 0, monitor.DeviceId);
            AfterWrite?.Invoke(call);
        }
        return true;
    });

    public uint GetCapabilitiesLength(DdcMonitor monitor) => Call(monitor, "CAP_LEN", 0, null, _ => 40u);
    public string ReadCapabilities(DdcMonitor monitor, uint length) => Call(monitor, "CAP", 0, null, _ => "(prot(monitor)vcp(10 12))");
    public void ResetCurrentMode(DdcMonitor monitor) => Command(monitor, 0x0A);
    public void FactoryReset(DdcMonitor monitor, bool confirmed)
    {
        if (!confirmed) throw new InvalidOperationException();
        Command(monitor, 0x04);
    }

    private void Command(DdcMonitor d, byte code) => Call(d, "RESET", code, 1, call => { AfterWrite?.Invoke(call); return true; });
    internal MonitorTimingReport? TimingReportValue { get; set; } = new(44440, 39502, 0x03);
    public MonitorTimingReport? GetTimingReport(DdcMonitor monitor) => TimingReportValue;
    public void Dispose() => Disposed = true;
}

internal sealed class FakeDisplayInfoProvider : IDisplayInfoProvider
{
    internal double RefreshHz { get; set; } = 399.98;
    internal bool Hdr { get; set; }
    public MonitorIdentity GetDisplayInfo(DdcMonitor monitor) => new()
    {
        Id = monitor.DeviceId, ModelName = monitor.Description, DevicePath = monitor.DevicePath,
        IsKtc25M1 = monitor == FakeDdcTransport.Ktc, Connected = true, Width = 1920, Height = 1080,
        RefreshRateHz = RefreshHz, WindowsHdrEnabled = Hdr, ConnectorType = "DisplayPort", BitsPerPixel = 10
    };
}

internal sealed record Rig(FakeDdcTransport Device, MonitorController Controller) : IAsyncDisposable
{
    internal static DdcTimings Fast { get; } = new(0, 0, 0, 0, 0, 0, 5, 50, 30, 20);
    internal static async Task<Rig> Open(Action<FakeDdcTransport>? setup = null, DdcTimings? timings = null)
    {
        var fake = new FakeDdcTransport();
        setup?.Invoke(fake);
        var controller = new MonitorController(fake, new FakeDisplayInfoProvider(), timings ?? Fast);
        controller.SetPollingMode("paused");
        await controller.InitializeAsync();
        return new(fake, controller);
    }

    public ValueTask DisposeAsync() => Controller.DisposeAsync();
    internal BusCall[] Writes => Device.Calls.Where(c => c.Op is "SET" or "RESET").ToArray();
}
