namespace MicroSharp.Native;

internal static class OpenAlMicrophoneSession
{
    internal static NativeMicrophoneSession Start(
        MicrophoneCaptureRequest request,
        IOpenAlCaptureHandle handle,
        TimeProvider time,
        Action released)
    {
        var session = NativeMicrophoneSession.CreateBuffer(request, time);
        var device = new OpenAlSessionDevice(handle);
        ArgumentNullException.ThrowIfNull(time);
        return new NativeMicrophoneSession(
            session,
            stop => ProduceAsync(session, device, time, stop),
            released,
            () => ReleaseDevice(session, device));
    }

    private static async Task ProduceAsync(
        MicrophoneSession session,
        OpenAlSessionDevice device,
        TimeProvider time,
        CancellationToken stop)
    {
        var format = session.Format;
        var samples = new short[format.SamplesPerChunk];
        try
        {
            while (!stop.IsCancellationRequested)
            {
                if (!device.TryRead(samples))
                {
                    await Task.Delay(format.ChunkDuration / 2, time, stop).ConfigureAwait(false);
                    continue;
                }

                await session.WriteAsync(PcmEncoding.FromSamples(samples), stop).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            session.Complete(exception);
        }
    }

    private static void ReleaseDevice(MicrophoneSession session, OpenAlSessionDevice device)
    {
        foreach (var payload in device.StopAndDrain(session.Format.SamplesPerChunk))
        {
            var write = session.WriteAsync(payload, CancellationToken.None);
            if (!write.IsCompletedSuccessfully)
            {
                write.AsTask().GetAwaiter().GetResult();
            }
        }
    }
}
