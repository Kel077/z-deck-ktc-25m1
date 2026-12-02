using System.ComponentModel;
using System.Diagnostics;

namespace KtcZowiePanel.Core.Engine;

internal sealed record DdcTimings(int GapMs = 60, int RetryMs = 90, int VerifyMs = 180,
    int CascadeMs = 300, int HdrMs = 600, int ResetMs = 1000, int ActiveMs = 600,
    int IdleMs = 1200, int GraceMs = 1500, int ReconnectMs = 4000, int IdleReconnectMs = 12000);

public sealed class DdcCommandScheduler : IAsyncDisposable
{
    private interface ICommand
    {
        byte? Code { get; }
        void Execute(CancellationToken shutdown);
    }

    private sealed class Command<T>(byte? code) : ICommand
    {
        private readonly List<(Func<CancellationToken, T> Run, CancellationToken Token)> _requests = [];
        private readonly TaskCompletionSource<T> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public byte? Code => code;

        internal Task<T> Add(Func<CancellationToken, T> run, CancellationToken ct)
        {
            _requests.Add((run, ct));
            return _done.Task.WaitAsync(ct);
        }

        public void Execute(CancellationToken shutdown)
        {
            try
            {
                shutdown.ThrowIfCancellationRequested();
                var active = _requests.Where(r => !r.Token.IsCancellationRequested).ToArray();
                if (active.Length == 0) { _done.TrySetCanceled(); return; }
                // Cancelling one caller must not cancel the other callers' shared transfer.
                using var token = CancellationTokenSource.CreateLinkedTokenSource(shutdown,
                    active.Length == 1 ? active[0].Token : CancellationToken.None);
                _done.TrySetResult(active[^1].Run(token.Token));
            }
            catch (OperationCanceledException ex) { _done.TrySetCanceled(ex.CancellationToken); }
            catch (Exception ex) { _done.TrySetException(ex); }
        }
    }

    private readonly object _gate = new();
    private readonly LinkedList<ICommand> _high = new(), _low = new();
    private readonly Dictionary<byte, LinkedListNode<ICommand>> _pendingWrites = new();
    private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _stop = new();
    private readonly DdcTimings _timings;
    private bool _closing;
    private long _lastTransferEnd;
    private bool _lastTransferWasWrite;

    public DdcCommandScheduler() : this(new DdcTimings()) { }

    internal DdcCommandScheduler(DdcTimings timings)
    {
        _timings = timings;
        new Thread(Dispatch) { IsBackground = true, Name = "KTC DDC/CI" }.Start();
    }

    public int QueueDepth { get { lock (_gate) return _high.Count + _low.Count; } }
    internal CancellationToken Shutdown => _stop.Token;

    internal Task<T> Enqueue<T>(Func<CancellationToken, T> operation, CancellationToken ct,
        bool lowPriority = false, byte? coalesce = null)
    {
        if (ct.IsCancellationRequested) return Task.FromCanceled<T>(ct);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closing, this);
            if (coalesce is byte code && _pendingWrites.TryGetValue(code, out var pending))
            {
                // Retain order relative to the most recent write to other registers.
                _high.Remove(pending);
                _high.AddLast(pending);
                return ((Command<T>)pending.Value).Add(operation, ct);
            }
            var command = new Command<T>(coalesce);
            var task = command.Add(operation, ct);
            var node = (lowPriority ? _low : _high).AddLast(command);
            if (coalesce.HasValue) _pendingWrites.Add(coalesce.Value, node);
            else if (!lowPriority) _pendingWrites.Clear(); // A read or a batch observes an ordering boundary.
            Monitor.Pulse(_gate);
            return task;
        }
    }

    private void Dispatch()
    {
        try
        {
            while (true)
            {
                ICommand command;
                lock (_gate)
                {
                    while (!_closing && _high.Count + _low.Count == 0) Monitor.Wait(_gate);
                    var node = _high.First ?? _low.First;
                    if (node == null) return;
                    node.List!.Remove(node);
                    command = node.Value;
                    if (command.Code is byte code && _pendingWrites.GetValueOrDefault(code) == node)
                        _pendingWrites.Remove(code);
                }
                command.Execute(_stop.Token);
            }
        }
        finally
        {
            _stop.Dispose();
            _finished.TrySetResult();
        }
    }

    internal T Transfer<T>(Func<T> action, CancellationToken ct, Action<T, double, Exception?>? report = null,
        int maxAttempts = 3, bool isRead = false, Action<Exception>? onRetryableFailure = null)
    {
        int limit = Math.Max(1, maxAttempts);
        for (int attempt = 0; ; attempt++)
        {
            // Back-to-back reads already take ~63ms inside dxva2; keep a light 15ms floor between reads
            // while preserving the full GapMs (60ms) before/after any write or retry.
            int gap = attempt == 0
                ? (isRead && !_lastTransferWasWrite ? Math.Min(_timings.GapMs, 15) : _timings.GapMs)
                : Math.Max(_timings.GapMs, _timings.RetryMs);
            WaitSince(_lastTransferEnd, gap, ct);
            long start = Stopwatch.GetTimestamp();
            T result;
            try { result = action(); }
            catch (Exception ex) when (IsBusFailure(ex))
            {
                _lastTransferEnd = Stopwatch.GetTimestamp();
                _lastTransferWasWrite = !isRead;
                report?.Invoke(default!, Stopwatch.GetElapsedTime(start, _lastTransferEnd).TotalMilliseconds, ex);
                if (attempt + 1 >= limit) throw;
                onRetryableFailure?.Invoke(ex);
                continue;
            }
            _lastTransferEnd = Stopwatch.GetTimestamp();
            _lastTransferWasWrite = !isRead;
            report?.Invoke(result, Stopwatch.GetElapsedTime(start, _lastTransferEnd).TotalMilliseconds, null);
            return result;
        }
    }

    internal static bool IsBusFailure(Exception ex) => ex is IOException or Win32Exception or TimeoutException;

    internal static void WaitSince(long start, int milliseconds, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (start == 0 || milliseconds <= 0) return;
        double remaining;
        while ((remaining = milliseconds - Stopwatch.GetElapsedTime(start).TotalMilliseconds) > 0)
        {
            ct.WaitHandle.WaitOne((int)Math.Ceiling(remaining));
            ct.ThrowIfCancellationRequested();
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (!_closing)
            {
                _closing = true;
                _stop.Cancel();
                Monitor.PulseAll(_gate);
            }
            return new(_finished.Task);
        }
    }
}
