using System.Collections.Concurrent;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;

namespace KtcZowiePanel.Core.Tests;

public class OsdSyncTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task ActivePollingDetectsAPhysicalChangePreservingEventAndTelemetry()
    {
        await using var rig = await Rig.Open();
        var received = new TaskCompletionSource<MonitorStateChangedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Controller.StateChanged += (_, e) => { if (e.Source == "osd_external") received.TrySetResult(e); };
        rig.Device.Set(0x10, 29);
        rig.Controller.SetPollingMode("active");
        var change = await received.Task.WaitAsync(Deadline);
        Assert.Equal(29, change.Features.Brightness);
        Assert.Equal(new[] { "brightness" }, change.ChangedKeys);
        Assert.Equal(change.ChangedKeys, change.Telemetry.LastExternalChangedKeys);
        Assert.NotNull(change.Telemetry.LastExternalOsdChangeAt);
        Assert.Equal(29, rig.Controller.CurrentFeatures.Brightness);
        Assert.Contains(rig.Controller.GetRecentLogs(), l => l.Op == "OSD_POLL" && l.ActualValue == 29);
        Assert.Empty(rig.Writes);
    }

    [Fact]
    public async Task ActiveRotatesFastRegistersAndAddsOneSlowReadPerRound()
    {
        await using var rig = await Rig.Open();
        var polls = new ConcurrentQueue<string>();
        var twoRounds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Controller.BusLogAdded += (_, log) =>
        {
            if (log.Op != "OSD_POLL") return;
            polls.Enqueue(log.VcpHex);
            if (polls.Count == 16) twoRounds.TrySetResult();
        };
        rig.Controller.SetPollingMode("active");
        await twoRounds.Task.WaitAsync(Deadline);
        rig.Controller.SetPollingMode("paused");
        var fast = new[] { "0xDC", "0x10", "0x12", "0x2E", "0x87", "0xE0", "0xE1" };
        Assert.Equal(fast.Append("0x14").Concat(fast).Append("0x16"), polls.Take(16));
    }

    [Fact]
    public async Task PausedAndIdleModesChangeAnAlreadyRunningTimer()
    {
        await using var rig = await Rig.Open(timings: Rig.Fast with { IdleMs = 70 });
        rig.Device.Calls.Clear();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Controller.BusLogAdded += (_, log) => { if (log.Op == "OSD_POLL") first.TrySetResult(); };
        await Task.Delay(40);
        Assert.Empty(rig.Device.Calls);
        rig.Controller.SetPollingMode("idle");
        await first.Task.WaitAsync(Deadline);
        rig.Controller.SetPollingMode("paused");
        await rig.Controller.RawVcpGetAsync(0xC0); // Flush any transfer already in flight.
        int paused = rig.Device.Calls.Count;
        await Task.Delay(100);
        Assert.Equal(paused, rig.Device.Calls.Count);
        Assert.Equal("paused", rig.Controller.CurrentTelemetry.PollingMode);
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Controller.SetPollingMode("other"));
    }

    [Fact]
    public async Task WriteGraceIsPerRegisterAndDoesNotSwallowAPersistentExternalChange()
    {
        await using var rig = await Rig.Open(timings: Rig.Fast with { GraceMs = 100 });
        var events = new List<MonitorStateChangedEventArgs>();
        rig.Controller.StateChanged += (_, e) => { if (e.Source == "osd_external") events.Add(e); };
        await rig.Controller.SetFeatureAsync("brightness", 40);
        rig.Device.Set(0x10, 41);
        rig.Device.Set(0x12, 17);
        await rig.Controller.PollAsync(Ktc25M1VcpMap.ByKey["brightness"], default);
        Assert.Equal(40, rig.Controller.CurrentFeatures.Brightness);
        await rig.Controller.PollAsync(Ktc25M1VcpMap.ByKey["contrast"], default);
        Assert.Equal("contrast", Assert.Single(events).ChangedKeys.Single());
        await Task.Delay(110);
        await rig.Controller.PollAsync(Ktc25M1VcpMap.ByKey["brightness"], default);
        Assert.Equal(41, rig.Controller.CurrentFeatures.Brightness);
        Assert.Equal(2, events.Count);
        Assert.Equal("brightness", events[1].ChangedKeys.Single());
    }

    [Fact]
    public async Task ExternalMasterChangeAlsoRefreshesItsDependents()
    {
        await using var rig = await Rig.Open();
        var events = new List<MonitorStateChangedEventArgs>();
        rig.Controller.StateChanged += (_, e) => events.Add(e);
        rig.Device.Set(0xE1, 0);
        rig.Device.Set(0x10, 25);
        await rig.Controller.PollAsync(Ktc25M1VcpMap.ByKey["mprt"], default);
        Assert.Equal(new[] { "osd_external", "cascade" }, events.Select(e => e.Source));
        Assert.Equal(25, events[1].Features.Brightness);
        Assert.Contains("brightness", events[1].ChangedKeys);
        Assert.Empty(rig.Writes);
    }

    [Fact]
    public async Task DisconnectedControllerRediscoversTheMonitorReadOnly()
    {
        await using var rig = await Rig.Open(f => f.Devices = [], Rig.Fast with { ReconnectMs = 0 });
        var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Controller.ConnectionChanged += (_, change) =>
        {
            if (change.Monitor.DdcAvailable) reconnected.TrySetResult();
        };
        rig.Device.Devices = [FakeDdcTransport.Ktc];
        rig.Controller.SetPollingMode("active");
        await reconnected.Task.WaitAsync(Deadline);
        Assert.True(rig.Controller.CurrentMonitor.Connected);
        Assert.Equal("synced", rig.Controller.CurrentTelemetry.SyncState);
        Assert.Empty(rig.Writes);
    }

    [Fact]
    public async Task WindowsTimingAndHdrChangesArePushedEvenWhenNoVcpChanged()
    {
        var display = new FakeDisplayInfoProvider();
        var fake = new FakeDdcTransport();
        await using var controller = new MonitorController(fake, display, Rig.Fast with { ReconnectMs = 0 });
        controller.SetPollingMode("paused");
        await controller.InitializeAsync();
        var events = new List<MonitorConnectionChangedEventArgs>();
        controller.ConnectionChanged += (_, change) => events.Add(change);
        display.RefreshHz = 400;
        display.Hdr = true;
        await controller.PollAsync(Ktc25M1VcpMap.ByKey["brightness"], default);
        Assert.Equal(400, Assert.Single(events).Monitor.RefreshRateHz);
        Assert.True(controller.CurrentMonitor.WindowsHdrEnabled);
        Assert.Equal(688, controller.CurrentMonitor.UsageHours);
        Assert.NotNull(controller.CurrentMonitor.CapabilitiesRaw);
        Assert.Null(controller.CurrentTelemetry.LastExternalOsdChangeAt);
    }

    [Fact]
    public async Task IdleModeRediscoversAfterDisconnectAndIgnoresOutOfRangeDisplayMode()
    {
        await using var rig = await Rig.Open(f => f.Devices = [], Rig.Fast with { IdleMs = 20, IdleReconnectMs = 0 });
        var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Controller.ConnectionChanged += (_, change) =>
        {
            if (change.Monitor.DdcAvailable) reconnected.TrySetResult();
        };
        rig.Device.Devices = [FakeDdcTransport.Ktc];
        rig.Controller.SetPollingMode("idle");
        await reconnected.Task.WaitAsync(Deadline);
        rig.Controller.SetPollingMode("paused");
        Assert.True(rig.Controller.CurrentMonitor.DdcAvailable);
        Assert.Equal("synced", rig.Controller.CurrentTelemetry.SyncState);

        // Out-of-range 0xDC glitch must be rejected without emitting osd_external.
        var externalEvents = new List<MonitorStateChangedEventArgs>();
        rig.Controller.StateChanged += (_, e) => { if (e.Source == "osd_external") externalEvents.Add(e); };
        rig.Device.Set(0xDC, 0);
        await rig.Controller.PollAsync(Ktc25M1VcpMap.ByKey["displayMode"], default, slotWatchOnly: true);
        Assert.Empty(externalEvents);
    }

    [Fact]
    public async Task SuppressesModeCascadeReadsWhenHostTakesOverSlotSync()
    {
        await using var rig = await Rig.Open();
        rig.Controller.ShouldSuppressModeCascade = mode => mode is >= 1 and <= 3;
        var events = new List<MonitorStateChangedEventArgs>();
        rig.Controller.StateChanged += (_, e) => events.Add(e);
        rig.Device.Set(0xDC, 3);
        rig.Device.Calls.Clear();
        await rig.Controller.PollAsync(Ktc25M1VcpMap.ByKey["displayMode"], default, slotWatchOnly: false);
        Assert.Single(events);
        Assert.Equal("osd_external", events[0].Source);
        Assert.DoesNotContain(rig.Controller.GetRecentLogs(), l => l.Op == "CASCADE");
    }
}
