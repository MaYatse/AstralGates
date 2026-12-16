using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Render;
using System.Numerics;

namespace HybridSdfEngine.Terminal;

/// <summary>Interactive output only. Own two pixel arrays, serialize writes, replace only a waiting frame.</summary>
public sealed class BufferedTerminal(IFrameOutput terminal) : IFrameOutput, IOutputQueue, IAsyncDisposable
{
    private readonly Lock _sync = new();
    private Vector3[] _front = [], _back = [];
    private FrameImage? _waiting;
    private OutputTiming _completed;
    private Task _worker = Task.CompletedTask;
    private bool _running, _disposed;
    private int _dropped;

    public int Dropped { get { lock (_sync) return _dropped; } }
    public int Depth { get { lock (_sync) return _waiting.HasValue ? 1 : 0; } }
    public (int Width, int Height) GetResolution() => terminal.GetResolution();

    public ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_worker.Exception is { } failed)
                return ValueTask.FromException<OutputTiming>(failed.GetBaseException());
            if (_waiting.HasValue) _dropped++;
            if (_back.Length < frame.Pixels.Length) _back = new Vector3[frame.Pixels.Length];
            frame.Pixels.Span.CopyTo(_back);
            _waiting = frame with { Pixels = _back.AsMemory(0, frame.Pixels.Length) };
            if (!_running)
            {
                _running = true;
                _worker = Task.Run(WriteAsync, CancellationToken.None);
            }
            var completed = _completed;
            _completed = default;
            return ValueTask.FromResult(completed);
        }
    }

    private async Task WriteAsync()
    {
        while (true)
        {
            FrameImage frame;
            lock (_sync)
            {
                if (!_waiting.HasValue)
                {
                    _running = false;
                    return;
                }
                (_front, _back) = (_back, _front);
                frame = _waiting.Value;
                _waiting = null;
            }
            var timing = await terminal.PresentAsync(frame, CancellationToken.None).ConfigureAwait(false);
            lock (_sync) _completed = timing;
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            _disposed = true;
            return new ValueTask(_worker);
        }
    }
}
