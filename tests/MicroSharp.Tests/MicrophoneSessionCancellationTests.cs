using static MicroSharp.Tests.MicrophoneSessionTestData;

namespace MicroSharp.Tests;

public sealed class MicrophoneSessionCancellationTests
{
    [Fact]
    public async Task CancellingTheReaderDoesNotStopTheSession()
    {
        await using var session = CreateSession(capacity: 2);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in session.ReadChunksAsync(cancelled.Token))
            {
            }
        });

        Assert.Equal(MicrophoneSessionState.Running, session.State);
        await session.WriteAsync(Bytes(7), CancellationToken.None);
        var chunks = await ReadAllAfterStopAsync(session);
        Assert.Equal(7, chunks[0].Payload[0]);
    }

    [Fact]
    public async Task ACancelledReaderDoesNotTakeTheNextQueuedChunk()
    {
        await using var session = CreateSession(capacity: 4);
        await session.WriteAsync(Bytes(1), CancellationToken.None);
        await session.WriteAsync(Bytes(2), CancellationToken.None);
        await session.WriteAsync(Bytes(3), CancellationToken.None);
        using var cts = new CancellationTokenSource();
        var reader = session.ReadChunksAsync(cts.Token).GetAsyncEnumerator();
        Assert.True(await reader.MoveNextAsync());
        Assert.Equal(1, reader.Current.Payload[0]);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await reader.MoveNextAsync());
        await reader.DisposeAsync();

        Assert.Equal(MicrophoneSessionState.Running, session.State);
        Assert.Equal(0, session.DroppedChunkCount);
        session.Complete();
        var chunks = await ReadAllAsync(session);
        Assert.Equal(new byte[] { 2, 3 }, chunks.Select(chunk => chunk.Payload[0]).ToArray());
    }

    [Fact]
    public async Task APreCancelledReadLeavesQueuedChunksOwnedByTheSession()
    {
        await using var session = CreateSession(capacity: 4);
        await session.WriteAsync(Bytes(4), CancellationToken.None);
        await session.WriteAsync(Bytes(5), CancellationToken.None);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in session.ReadChunksAsync(cts.Token))
            {
                throw new InvalidOperationException("A cancelled reader took a queued chunk.");
            }
        });

        Assert.Equal(MicrophoneSessionState.Running, session.State);
        session.Complete();
        var chunks = await ReadAllAsync(session);
        Assert.Equal(new byte[] { 4, 5 }, chunks.Select(chunk => chunk.Payload[0]).ToArray());
    }

    [Fact]
    public async Task CancellationEndsTheReaderWhileTheProducerKeepsWriting()
    {
        var format = PcmFormat.Default;
        await using var session = new MicrophoneSession(format, CaptureBackpressure.DropOldest, 4, TimeProvider.System);
        using var cts = new CancellationTokenSource();
        var seen = 0;
        var reader = Task.Run(async () =>
        {
            await foreach (var chunk in session.ReadChunksAsync(cts.Token))
            {
                if (chunk.Payload.Length != format.BytesPerChunk)
                {
                    throw new InvalidOperationException("The reader observed a short chunk.");
                }

                if (Interlocked.Increment(ref seen) == 1)
                {
                    cts.Cancel();
                }
            }
        });
        var source = new byte[format.BytesPerChunk];
        var writes = 0;
        var writer = Task.Run(async () =>
        {
            while (!reader.IsCompleted && writes < 10_000)
            {
                source[0] = (byte)writes;
                await session.WriteAsync(source, CancellationToken.None);
                writes++;
            }
        });

        var finished = await Task.WhenAny(reader, Task.Delay(TimeSpan.FromSeconds(15)));
        Assert.Same(reader, finished);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader);
        await writer;
        Assert.InRange(seen, 1, 10_000);
        Assert.InRange(writes, 1, 10_000);
        Assert.Equal(MicrophoneSessionState.Running, session.State);
        session.Complete();
        await foreach (var chunk in session.ReadChunksAsync())
        {
            Assert.Equal(format.BytesPerChunk, chunk.Payload.Length);
        }
    }
}
