using System.Diagnostics;
using KtcZowiePanel.Core.Protocol;
using static KtcZowiePanel.Core.Protocol.Ktc25M1VcpMap;

namespace KtcZowiePanel.Core.Engine;

public sealed class OsdSyncService : IAsyncDisposable
{
    private static readonly VcpFeatureDescriptor[] Slow = [.. ColorGroup.Concat(GamingGroup).Concat(SystemGroup)
        .Where(f => f.Code is not (0x60 or 0xE3 or 0xE9 or 0x01))];
    private static readonly VcpFeatureDescriptor[] Idle = [ByKey["displayMode"]];

    private readonly object _gate = new();
    private readonly MonitorController _controller;
    private readonly DdcTimings _timings;
    private string _mode = "active";
    private Task? _loop;
    private CancellationTokenSource? _phase;
    private bool _closed;
    private int _fastIndex, _slowIndex, _idleIndex;

    internal OsdSyncService(MonitorController controller, DdcTimings timings) =>
        (_controller, _timings) = (controller, timings);

    public string Mode { get { lock (_gate) return _mode; } }

    internal void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            _loop ??= Task.Run(RunAsync);
        }
    }

    internal void SetMode(string mode)
    {
        if (mode is not ("active" or "idle" or "paused")) throw new ArgumentOutOfRangeException(nameof(mode));
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (_mode == mode) return;
            _mode = mode;
            _phase?.Cancel();
        }
    }

    private async Task RunAsync()
    {
        while (true)
        {
            using var phase = new CancellationTokenSource();
            string mode;
            lock (_gate)
            {
                if (_closed) return;
                _phase = phase;
                mode = _mode;
            }
            try
            {
                if (mode == "paused") await Task.Delay(Timeout.Infinite, phase.Token).ConfigureAwait(false);
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(mode == "active" ? _timings.ActiveMs : _timings.IdleMs));
                while (await timer.WaitForNextTickAsync(phase.Token).ConfigureAwait(false))
                {
                    if (mode == "idle")
                    {
                        await _controller.PollAsync(Idle[_idleIndex], phase.Token, slotWatchOnly: true).ConfigureAwait(false);
                        _idleIndex = (_idleIndex + 1) % Idle.Length;
                        continue;
                    }
                    if (FastGroup[_fastIndex].Code == 0xBF && _controller.CurrentFeatures.Overdrive != 6) _fastIndex++;
                    await _controller.PollAsync(FastGroup[_fastIndex], phase.Token).ConfigureAwait(false);
                    _fastIndex = (_fastIndex + 1) % FastGroup.Count;
                    if (_fastIndex == 0)
                    {
                        await _controller.PollAsync(Slow[_slowIndex], phase.Token).ConfigureAwait(false);
                        _slowIndex = (_slowIndex + 1) % Slow.Length;
                    }
                }
            }
            catch (OperationCanceledException) when (phase.IsCancellationRequested) { }
            catch (Exception ex) { Trace.TraceError("OSD sync: {0}", ex); }
            finally { lock (_gate) _phase = null; }
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            _closed = true;
            _phase?.Cancel();
            return new(_loop ?? Task.CompletedTask);
        }
    }
}
