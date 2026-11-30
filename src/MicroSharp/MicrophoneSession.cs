using System.Runtime.CompilerServices;

namespace MicroSharp;

/// <summary>
/// Buffers PCM chunks for exactly one reader. Adapters write and applications read.
/// </summary>
internal sealed class MicrophoneSession : IMicrophoneSession
{
    private readonly object _gate = new();
    private readonly PcmCaptureQueue _queue;
    private bool _readerActive;
    private Exception? _error;
    private bool _stopRequested;
    private bool _disposed;
    private MicrophoneSessionState _state;

    public MicrophoneSession(
        PcmFormat format,
        CaptureBackpressure backpressure,
        int capacity,
        TimeProvider? timeProvider)
    {
        Format = format ?? throw new ArgumentNullException(nameof(format));
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        if (!Enum.IsDefined(backpressure))
        {
            throw new ArgumentOutOfRangeException(nameof(backpressure));
        }

        _queue = new PcmCaptureQueue(capacity, backpressure, timeProvider ?? TimeProvider.System);
        _state = MicrophoneSessionState.Running;
    }

    public PcmFormat Format { get; }

    public MicrophoneSessionState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    public long DroppedChunkCount
    {
        get
        {
            lock (_gate)
            {
                return _queue.Dropped;
            }
        }
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (payload.Length != Format.BytesPerChunk)
        {
            var error = new MicrophoneException(
                MicrophoneErrorCode.InvalidChunk,
                $"Expected {Format.BytesPerChunk} bytes and received {payload.Length}.");
            Fault(error);
            throw error;
        }

        var copy = payload.ToArray();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task<bool>? wait;
            lock (_gate)
            {
                if (_disposed || _stopRequested || _error is not null)
                {
                    return;
                }

                wait = _queue.WriteOrWait(copy);
            }

            if (wait is null)
            {
                return;
            }

            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public void Complete(Exception? error = null)
    {
        lock (_gate)
        {
            if (_stopRequested || _disposed)
            {
                return;
            }

            _stopRequested = true;
            if (error is not null && _error is null)
            {
                _error = error as MicrophoneException
                    ?? new MicrophoneException(MicrophoneErrorCode.Unavailable, error.Message, error);
                _state = MicrophoneSessionState.Faulted;
            }
            else if (_error is null)
            {
                _state = MicrophoneSessionState.Stopped;
            }

            _queue.WakeAll();
        }
    }

    public async IAsyncEnumerable<PcmChunk> ReadChunksAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_readerActive)
            {
                throw new InvalidOperationException("The microphone session already has a reader.");
            }

            _readerActive = true;
        }

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Task<bool>? wait = null;
                PcmChunk? chunk = null;
                Exception? error = null;
                var ended = false;
                lock (_gate)
                {
                    chunk = _queue.Read();
                    if (chunk is null)
                    {
                        error = _error;
                        ended = _stopRequested || _disposed;
                        if (error is null && !ended)
                        {
                            wait = _queue.WaitForChunk();
                        }
                    }
                }

                if (chunk is not null)
                {
                    yield return chunk;
                    continue;
                }

                if (error is not null)
                {
                    throw error;
                }

                if (ended)
                {
                    yield break;
                }

                await wait!.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            lock (_gate)
            {
                _readerActive = false;
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Complete();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Complete();
        lock (_gate)
        {
            _disposed = true;
            _state = MicrophoneSessionState.Disposed;
            _queue.WakeAll();
        }

        return ValueTask.CompletedTask;
    }

    private void Fault(MicrophoneException error)
    {
        lock (_gate)
        {
            if (_error is null && !_disposed && !_stopRequested)
            {
                _error = error;
                _stopRequested = true;
                _state = MicrophoneSessionState.Faulted;
                _queue.WakeAll();
            }
        }
    }

}
