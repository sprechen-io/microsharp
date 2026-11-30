namespace MicroSharp.Native;

internal static class VirtualMicrophoneSession
{
    internal static NativeMicrophoneSession Start(
        MicrophoneCaptureRequest request,
        IPcmSource source,
        bool paceInRealTime,
        TimeProvider time,
        Action released)
    {
        var session = NativeMicrophoneSession.CreateBuffer(request, time);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(time);
        return new NativeMicrophoneSession(
            session,
            stop => ProduceAsync(session, source, paceInRealTime, time, stop),
            released);
    }

    private static async Task ProduceAsync(
        MicrophoneSession session,
        IPcmSource source,
        bool paceInRealTime,
        TimeProvider time,
        CancellationToken stop)
    {
        var format = session.Format;
        var samples = new short[format.SamplesPerChunk];
        var first = true;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                if (!first && paceInRealTime)
                {
                    await Task.Delay(format.ChunkDuration, time, stop).ConfigureAwait(false);
                }

                first = false;
                if (!source.TryReadChunk(samples))
                {
                    session.Complete();
                    return;
                }

                var payload = PcmEncoding.FromSamples(samples);
                await session.WriteAsync(payload, stop).ConfigureAwait(false);
            }

            session.Complete();
        }
        catch (OperationCanceledException)
        {
            session.Complete();
        }
        catch (Exception exception)
        {
            session.Complete(exception);
        }
    }
}
