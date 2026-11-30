namespace MicroSharp.Tests;

internal static class MicrophoneSessionTestData
{
    internal static MicrophoneSession CreateSession(int capacity, CaptureBackpressure backpressure = CaptureBackpressure.DropOldest)
        => new(PcmFormat.Default, backpressure, capacity, TimeProvider.System);

    internal static byte[] Bytes(byte value)
    {
        var bytes = new byte[PcmFormat.Default.BytesPerChunk];
        bytes[0] = value;
        return bytes;
    }

    internal static async Task<List<PcmChunk>> ReadAllAsync(MicrophoneSession session)
    {
        var chunks = new List<PcmChunk>();
        await foreach (var chunk in session.ReadChunksAsync())
        {
            chunks.Add(chunk);
        }

        return chunks;
    }

    internal static async Task<List<PcmChunk>> ReadAllAfterStopAsync(MicrophoneSession session)
    {
        session.Complete();
        return await ReadAllAsync(session);
    }
}
