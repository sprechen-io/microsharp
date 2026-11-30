namespace MicroSharp.Native;

/// <summary>Owns the buffer and lifetime of a single native capture producer.</summary>
internal sealed class NativeMicrophoneSession : IMicrophoneSession
{
    private readonly MicrophoneSession _session;
    private readonly CancellationTokenSource _stop = new();
    private readonly Action _released;
    private readonly Action? _releaseDevice;
    private readonly Task _producer;
    private int _disposeState;

    internal NativeMicrophoneSession(
        MicrophoneSession session,
        Func<CancellationToken, Task> produce,
        Action released,
        Action? releaseDevice = null)
    {
        _session = session;
        _released = released ?? throw new ArgumentNullException(nameof(released));
        _releaseDevice = releaseDevice;
        _producer = Task.Run(() => produce(_stop.Token));
    }

    internal static MicrophoneSession CreateBuffer(MicrophoneCaptureRequest request, TimeProvider time)
        => new(request.Format, request.Backpressure, request.QueueCapacityChunks, time);

    public PcmFormat Format => _session.Format;

    public MicrophoneSessionState State => _session.State;

    public long DroppedChunkCount => _session.DroppedChunkCount;

    public IAsyncEnumerable<PcmChunk> ReadChunksAsync(CancellationToken cancellationToken = default)
        => _session.ReadChunksAsync(cancellationToken);

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        _stop.Cancel();
        await _producer.WaitAsync(cancellationToken).ConfigureAwait(false);
        _releaseDevice?.Invoke();
        await _session.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
        {
            return;
        }

        _stop.Cancel();
        try
        {
            await _producer.ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _session.Complete(exception);
        }

        _releaseDevice?.Invoke();
        await _session.DisposeAsync().ConfigureAwait(false);
        _stop.Dispose();
        _released();
    }
}
