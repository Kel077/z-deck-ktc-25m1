using System.Diagnostics;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Protocol;

namespace KtcZowiePanel.Core.Tests;

public class SchedulerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private sealed class BusGate : IDisposable
    {
        private readonly ManualResetEventSlim _release = new();
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task Started => _started.Task.WaitAsync(Timeout);
        internal BusGate(FakeDdcTransport fake, string op, byte code)
        {
            fake.Before = call =>
            {
                if (call.Op != op || call.Code != code) return;
                _started.TrySetResult();
                if (!_release.Wait(Timeout)) throw new TimeoutException("test bus gate");
            };
        }
        internal void Release() => _release.Set();
        public void Dispose() { _release.Set(); _release.Dispose(); }
    }

    [Fact]
    public async Task CoalescesPendingSliderWritesAndCompletesEveryCallerWithActualReadback()
    {
        await using var rig = await Rig.Open();
        using var gate = new BusGate(rig.Device, "GET", 0xC0);
        var hold = rig.Controller.RawVcpGetAsync(0xC0);
        await gate.Started;
        var writes = Enumerable.Range(10, 30).Select(x => rig.Controller.SetFeatureAsync("brightness", x)).ToArray();
        Assert.Equal(1, rig.Controller.CurrentTelemetry.QueueDepth);
        gate.Release();
        await hold;
        var results = await Task.WhenAll(writes);
        Assert.Equal(39, Assert.Single(rig.Writes).Value);
        Assert.All(results, r => Assert.Equal(39, r.ActualValue));
        Assert.All(results[..^1], r => { Assert.False(r.Accepted); Assert.Null(r.LockedReason); Assert.True(r.Superseded); });
        Assert.Equal(Enumerable.Range(10, 30), results.Select(r => (int)r.RequestedValue));
        Assert.True(results[^1].Accepted);
        Assert.False(results[^1].Superseded);
        Assert.Empty(rig.Controller.CurrentTelemetry.HardwareLocks);
    }

    [Fact]
    public async Task CancelledLatestWriteDoesNotOverwriteALiveCaller()
    {
        await using var rig = await Rig.Open();
        using var gate = new BusGate(rig.Device, "GET", 0xC0);
        var hold = rig.Controller.RawVcpGetAsync(0xC0);
        await gate.Started;
        var first = rig.Controller.SetFeatureAsync("brightness", 11);
        using var cancel = new CancellationTokenSource();
        var latest = rig.Controller.SetFeatureAsync("brightness", 22, cancel.Token);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => latest);
        gate.Release();
        await hold;
        Assert.True((await first).Accepted);
        Assert.Equal(11, Assert.Single(rig.Writes).Value);
    }

    [Fact]
    public async Task PendingUserTransferPreemptsLowPriorityPollsOnOneThread()
    {
        await using var rig = await Rig.Open();
        rig.Device.Calls.Clear();
        using var gate = new BusGate(rig.Device, "GET", 0xC0);
        var hold = rig.Controller.RawVcpGetAsync(0xC0);
        await gate.Started;
        var low1 = rig.Controller.PollAsync(Ktc25M1VcpMap.ByKey["contrast"], default);
        var low2 = rig.Controller.PollAsync(Ktc25M1VcpMap.ByKey["blackEqualizer"], default);
        var user = rig.Controller.SetFeatureAsync("brightness", 25);
        gate.Release();
        await Task.WhenAll(hold, low1, low2, user);
        Assert.Equal(new byte[] { 0xC0, 0x10, 0x10, 0x12, 0x2E }, rig.Device.Calls.Select(c => c.Code));
        Assert.Single(rig.Device.Calls.Select(c => c.ThreadId).Distinct());
        Assert.Equal(0, rig.Device.Overlaps);
    }

    [Fact]
    public async Task AnExplicitReadIsABarrierForCoalescing()
    {
        await using var rig = await Rig.Open();
        using var gate = new BusGate(rig.Device, "GET", 0xC0);
        var hold = rig.Controller.RawVcpGetAsync(0xC0);
        await gate.Started;
        var first = rig.Controller.SetFeatureAsync("brightness", 30);
        var read = rig.Controller.RawVcpGetAsync(0x10);
        var last = rig.Controller.SetFeatureAsync("brightness", 70);
        gate.Release();
        await Task.WhenAll(hold, first, read, last);
        Assert.Equal(30, (await read).Current);
        Assert.Equal(new int?[] { 30, 70 }, rig.Writes.Select(c => c.Value));
    }

    [Fact]
    public async Task DefaultGapAndRetryBackoffApplyToEachPhysicalAttempt()
    {
        var times = new List<long>();
        var ends = new List<long>();
        await using var queue = new DdcCommandScheduler();
        await queue.Enqueue(token =>
        {
            queue.Transfer(() =>
            {
                times.Add(Stopwatch.GetTimestamp());
                Thread.Sleep(3);
                ends.Add(Stopwatch.GetTimestamp());
                if (times.Count < 3) throw new IOException();
                return true;
            }, token);
            return queue.Transfer(() => { times.Add(Stopwatch.GetTimestamp()); return true; }, token);
        }, default);
        Assert.Equal(4, times.Count);
        Assert.True(Stopwatch.GetElapsedTime(ends[0], times[1]).TotalMilliseconds >= 90);
        Assert.True(Stopwatch.GetElapsedTime(ends[1], times[2]).TotalMilliseconds >= 90);
        Assert.True(Stopwatch.GetElapsedTime(ends[2], times[3]).TotalMilliseconds >= 60);
        Assert.Equal(new DdcTimings(60, 90, 180, 300, 600, 1000, 600, 1200, 1500, 4000, 12000), new DdcTimings());
    }

    [Fact]
    public async Task RealVerifyAndHdrSettleDeadlinesAreHonoured()
    {
        await using var rig = await Rig.Open(timings: Rig.Fast with { VerifyMs = 120, HdrMs = 600 });
        rig.Device.Calls.Clear();
        await rig.Controller.SetFeatureAsync("hdr", 1);
        var calls = rig.Device.Calls.ToArray();
        Assert.True(Stopwatch.GetElapsedTime(calls[0].At, calls[1].At).TotalMilliseconds >= 120);
        Assert.True(Stopwatch.GetElapsedTime(calls[0].At, calls[2].At).TotalMilliseconds >= 600);
    }

    [Fact]
    public async Task TransientTransportFailuresRetryExactlyTwiceAndAreIndividuallyLogged()
    {
        await using var rig = await Rig.Open();
        rig.Device.Calls.Clear();
        rig.Device.Fail("GET", 0x10, 2);
        Assert.Equal(80, (await rig.Controller.RawVcpGetAsync(0x10)).Current);
        Assert.Equal(new[] { false, false, true }, rig.Controller.GetRecentLogs(3).Select(l => l.Ok));
        rig.Device.Fail("SET", 0x10, 10);
        await Assert.ThrowsAsync<IOException>(() => rig.Controller.SetFeatureAsync("brightness", 1));
        Assert.Equal(3, rig.Writes.Length);
        Assert.Equal(80, rig.Controller.CurrentFeatures.Brightness);
        Assert.Empty(rig.Controller.CurrentTelemetry.HardwareLocks);
    }

    [Fact]
    public async Task RingRetainsLast300EntriesInOrderAndPushesEveryTransfer()
    {
        await using var rig = await Rig.Open();
        var ids = new List<long>();
        rig.Controller.BusLogAdded += (_, log) => ids.Add(log.Id);
        for (int i = 0; i < 310; i++) await rig.Controller.RawVcpGetAsync(0x10);
        var ring = rig.Controller.GetRecentLogs(999);
        Assert.Equal(ids.TakeLast(300), ring.Select(l => l.Id));
        Assert.Equal(200, rig.Controller.GetRecentLogs().Count);
        Assert.Empty(rig.Controller.GetRecentLogs(0));
        Assert.Equal(310, ids.Count);
        Assert.InRange(Math.Abs(ring.Average(l => l.LatencyMs) - rig.Controller.CurrentTelemetry.AvgBusLatencyMs), 0, 0.000001);
    }
}
