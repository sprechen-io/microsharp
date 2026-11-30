using MicroSharp;
using Microsoft.JSInterop;
using static MicroSharp.Browser.Tests.BrowserCaptureTestData;

namespace MicroSharp.Browser.Tests;

[Collection(nameof(BrowserCaptureControllerTests))]
public sealed class BrowserCaptureReaderTests
{
    [Fact]
    public async Task EarlyBreakLeavesTheSessionRunningAndTheNextChunkReadable()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);
        await using var lease = await controller.StartAsync(CancellationToken.None);
        var session = module.SessionReference!.Value;
        var first = Sample();
        var second = Sample();
        second[0] = 0x11;
        session.OnPcmChunk(first);
        session.OnPcmChunk(second);

        byte[]? observed = null;
        await foreach (var chunk in lease.ReadPayloadsAsync())
        {
            observed = chunk;
            break;
        }

        Assert.Equal(first, observed);
        Assert.Equal(MicrophoneSessionState.Running, session.State);
        Assert.DoesNotContain("disconnect", module.Calls);
        await using var again = lease.ReadPayloadsAsync().GetAsyncEnumerator();
        Assert.True(await again.MoveNextAsync());
        Assert.Equal(second, again.Current);
    }

    [Fact]
    public async Task CancellingAPendingReadLeavesTheSessionRunning()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);
        await using var lease = await controller.StartAsync(CancellationToken.None);
        var session = module.SessionReference!.Value;
        using var cancellation = new CancellationTokenSource();
        var enumerator = lease.ReadPayloadsAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);
        var pending = enumerator.MoveNextAsync();
        await Task.Delay(30);
        await cancellation.CancelAsync();

        var canceled = await Record.ExceptionAsync(() => pending.AsTask());
        await enumerator.DisposeAsync();

        Assert.IsAssignableFrom<OperationCanceledException>(canceled);
        Assert.Equal(MicrophoneSessionState.Running, session.State);
        Assert.DoesNotContain("disconnect", module.Calls);
        var payload = Sample();
        session.OnPcmChunk(payload);
        await using var again = lease.ReadPayloadsAsync().GetAsyncEnumerator();
        Assert.True(await again.MoveNextAsync());
        Assert.Equal(payload, again.Current);
    }

    [Fact]
    public async Task StoppingWhileTheReaderWaitsEndsTheReadWithoutReleasingTheSource()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);
        await using var lease = await controller.StartAsync(CancellationToken.None);
        await using var enumerator = lease.ReadPayloadsAsync().GetAsyncEnumerator();
        var pending = enumerator.MoveNextAsync();
        await Task.Delay(30);

        await controller.StopAsync(CancellationToken.None);
        var moved = await pending.AsTask().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(moved);
        Assert.Equal(1, module.Calls.Count(call => call == "disconnect"));
        Assert.DoesNotContain("release", module.Calls);
    }

    [Fact]
    public async Task LeaseWithoutASessionHasNoInjectionMethod()
    {
        var lease = new BrowserCaptureLease(static (_, _) => Task.CompletedTask);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in lease.ReadPayloadsAsync())
            {
            }
        });

        Assert.Contains("no capture session", failure.Message, StringComparison.Ordinal);
        Assert.Null(typeof(BrowserCaptureLease).GetMethod("OnChunk"));
        Assert.DoesNotContain(
            typeof(BrowserCaptureLease).GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic),
            method => method.GetCustomAttributes(false).Any(attribute => attribute.GetType().Name == "JSInvokableAttribute"));
    }

    [Fact]
    public async Task LeaseWithoutASessionRejectsEnumeration()
    {
        await using var lease = new BrowserCaptureLease(static (_, _) => Task.CompletedTask);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in lease.ReadPayloadsAsync())
            {
            }
        });

        Assert.Contains("no capture session", failure.Message, StringComparison.Ordinal);
    }
}
