namespace MicroSharp;

/// <summary>Owns buffering and wakeups under the capture session's lock.</summary>
internal sealed class PcmCaptureQueue(int capacity, CaptureBackpressure backpressure, TimeProvider time)
{
    private readonly Queue<PcmChunk> _pending = [with(capacity: capacity)];
    private readonly (TimeProvider Provider, long Start) _clock = (time, time.GetTimestamp());
    private TaskCompletionSource<bool>? _readerReady;
    private TaskCompletionSource<bool>? _spaceReady;
    private long _sequence;

    internal long Dropped { get; private set; }

    /// <summary>Returns a space notification when the caller must retry the write.</summary>
    internal Task<bool>? WriteOrWait(byte[] ownedPayload)
    {
        if (_pending.Count >= capacity)
        {
            if (backpressure == CaptureBackpressure.Wait)
            {
                return (_spaceReady ??= CreateSignal()).Task;
            }

            _pending.Dequeue();
            Dropped++;
        }

        _pending.Enqueue(new PcmChunk(_sequence, _clock.Provider.GetElapsedTime(_clock.Start), ownedPayload));
        _sequence++;
        Wake(ref _readerReady);
        return null;
    }

    internal PcmChunk? Read()
    {
        if (!_pending.TryDequeue(out var chunk))
        {
            return null;
        }

        Wake(ref _spaceReady);
        return chunk;
    }

    internal Task<bool> WaitForChunk() => (_readerReady ??= CreateSignal()).Task;

    internal void WakeAll()
    {
        Wake(ref _readerReady);
        Wake(ref _spaceReady);
    }

    private static TaskCompletionSource<bool> CreateSignal()
        => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void Wake(ref TaskCompletionSource<bool>? signal)
    {
        signal?.TrySetResult(true);
        signal = null;
    }
}
