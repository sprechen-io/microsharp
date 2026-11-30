using System.Buffers.Binary;
using Microsoft.Extensions.DependencyInjection;
using static MicroSharp.Native.Tests.OpenAlCaptureFixture;

namespace MicroSharp.Native.Tests;

public sealed class OpenAlMicrophoneLifecycleTests
{
    [Fact]
    public async Task CancellingAfterStartClosesTheDevice()
    {
        var factory = Factory();
        var capture = Capture(factory);
        using var cts = new CancellationTokenSource();
        factory.Handle.OnStart = () => cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => capture.StartAsync(
            new MicrophoneCaptureRequest(),
            cts.Token));

        Assert.Equal(1, factory.Handle.StartCount);
        Assert.Equal(1, factory.Handle.StopCount);
        Assert.Equal(1, factory.Handle.DisposeCount);

        await using var again = await capture.StartAsync(new MicrophoneCaptureRequest());
        Assert.Equal(2, factory.OpenCount);
        Assert.Equal(MicrophoneSessionState.Running, again.State);
    }

    [Fact]
    public async Task CapturedChunksMatchTheRequestedPcmFormat()
    {
        var factory = Factory(sample: 99, chunks: 2);
        var capture = Capture(factory, "named-device");

        await using var session = await capture.StartAsync(new MicrophoneCaptureRequest());
        var chunks = new List<PcmChunk>();
        await foreach (var chunk in session.ReadChunksAsync())
        {
            chunks.Add(chunk);
            if (chunks.Count == 2)
            {
                break;
            }
        }

        await session.StopAsync();

        Assert.Equal("named-device", factory.OpenedName);
        Assert.Equal(16_000, factory.OpenedRate);
        Assert.Equal(16_000, factory.OpenedBuffer);
        Assert.Equal(2, chunks.Count);
        Assert.All(chunks, chunk => Assert.Equal(PcmFormat.Default.BytesPerChunk, chunk.Payload.Length));
        Assert.Equal(99, BinaryPrimitives.ReadInt16LittleEndian(chunks[0].Payload));
        Assert.Equal(1, factory.Handle.StopCount);
        Assert.Equal(1, factory.Handle.DisposeCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FinalDeviceChunkRemainsReadableAfterRelease(bool dispose)
    {
        var factory = Factory(sample: -1234);
        factory.Handle.ExposeChunksAfterStop = true;
        var capture = Capture(factory);
        await using var session = await capture.StartAsync(new MicrophoneCaptureRequest());

        if (dispose)
        {
            await session.DisposeAsync();
        }
        else
        {
            await session.StopAsync();
            await session.StopAsync();
        }

        Assert.Equal(dispose ? MicrophoneSessionState.Disposed : MicrophoneSessionState.Stopped, session.State);
        Assert.Equal(1, factory.Handle.StopCount);
        Assert.Equal(1, factory.Handle.ReadCount);
        Assert.Equal(1, factory.Handle.DisposeCount);

        await using var reader = session.ReadChunksAsync().GetAsyncEnumerator();
        Assert.True(await reader.MoveNextAsync());
        Assert.All(PcmEncoding.ToSamples(reader.Current.Payload), sample => Assert.Equal((short)-1234, sample));
        Assert.False(await reader.MoveNextAsync());
    }

    [Fact]
    public async Task DisposeIsIdempotent()
    {
        var factory = Factory(chunks: 1);
        var capture = Capture(factory);
        var session = await capture.StartAsync(new MicrophoneCaptureRequest());

        await session.DisposeAsync();
        await session.DisposeAsync();

        Assert.Equal(1, factory.Handle.DisposeCount);
        Assert.Equal(MicrophoneSessionState.Disposed, session.State);
    }

    [Fact]
    public async Task ASecondStartWhileRunningIsRejected()
    {
        var factory = Factory(chunks: 4);
        var capture = Capture(factory);
        await using var session = await capture.StartAsync(new MicrophoneCaptureRequest());

        var error = await Assert.ThrowsAsync<MicrophoneException>(() => capture.StartAsync(new MicrophoneCaptureRequest()));

        Assert.Equal(MicrophoneErrorCode.Unavailable, error.Code);
        Assert.Equal(1, factory.OpenCount);
    }
}
