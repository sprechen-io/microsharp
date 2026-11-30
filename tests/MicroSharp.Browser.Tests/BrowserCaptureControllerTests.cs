using MicroSharp;
using Microsoft.JSInterop;
using static MicroSharp.Browser.Tests.BrowserCaptureTestData;

namespace MicroSharp.Browser.Tests;

[Collection(nameof(BrowserCaptureControllerTests))]
public sealed class BrowserCaptureControllerTests
{
    [Fact]
    public async Task StartDeliversPayloadsFromTheBrowserSession()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);

        await using var lease = await controller.StartAsync(CancellationToken.None);
        var payload = Sample();
        module.SessionReference!.Value.OnPcmChunk(payload);

        byte[]? observed = null;
        await foreach (var chunk in lease.ReadPayloadsAsync())
        {
            observed = chunk;
            break;
        }

        Assert.Equal(payload, observed);
        Assert.Equal("audio/pcm;rate=16000", lease.MediaType);
        Assert.Equal(true, module.LastAcquirePreferences?["keepAudioContextAlive"]);
        Assert.Equal(16_000, module.RequestedSampleRateHz);
    }

    [Fact]
    public async Task SecondStartWithoutStopIsRejected()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);
        await using var lease = await controller.StartAsync(CancellationToken.None);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => controller.StartAsync(CancellationToken.None));

        Assert.Contains("already running", failure.Message, StringComparison.Ordinal);
        Assert.Equal(MicrophoneSessionState.Running, module.SessionReference!.Value.State);
        _ = lease;
    }

    [Fact]
    public async Task StopKeepsTheSourceAndTheNextStartReusesIt()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);
        var first = await controller.StartAsync(CancellationToken.None);
        await controller.StopAsync(CancellationToken.None);
        await first.DisposeAsync();

        await using var second = await controller.StartAsync(CancellationToken.None);

        Assert.Equal(1, module.AcquireCount);
        Assert.Contains("disconnect", module.Calls);
        Assert.DoesNotContain("release", module.Calls);
        Assert.Equal(MicrophoneSessionState.Running, module.SessionReference!.Value.State);
    }

    [Fact]
    public async Task StartRetriesAFailedDisconnectBeforeConnectingAgain()
    {
        var module = new ScriptedJsModule { DisconnectFailuresRemaining = 1 };
        var controller = new BrowserCaptureController(module);
        await using var first = await controller.StartAsync();

        var failure = await Assert.ThrowsAsync<JSException>(() => controller.StopAsync());
        Assert.Contains("rejected disconnect", failure.Message, StringComparison.Ordinal);
        Assert.False(first.Completion.IsCompleted);

        await using var second = await controller.StartAsync().WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(first.Completion.IsCompletedSuccessfully);
        Assert.Equal(1, module.AcquireCount);
        Assert.Equal(
            ["start", "disconnect", "disconnect", "start"],
            module.Calls.Where(call => call is "start" or "disconnect"));
    }

    [Fact]
    public async Task ReleaseThenAccessReportsTheReclaimedIntervalAndOpensANewSource()
    {
        double? reclaimed = null;
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module, new BrowserCaptureControllerOptions
        {
            SourceReclaimed = value => reclaimed = value,
        });
        await controller.RequestAccessAsync(CancellationToken.None);
        await controller.ReleaseAsync(CancellationToken.None);
        await controller.RequestAccessAsync(CancellationToken.None);

        Assert.Equal(2, module.AcquireCount);
        Assert.Contains("release", module.Calls);
        Assert.NotNull(reclaimed);
        Assert.True(reclaimed >= 0);
    }

    [Fact]
    public async Task LateAcquireAfterAReleaseTimeoutIsStillReleased()
    {
        var module = new ScriptedJsModule { PauseAcquire = true };
        var controller = new BrowserCaptureController(module, new BrowserCaptureControllerOptions
        {
            ReleaseProgressTimeout = TimeSpan.FromMilliseconds(50),
        });
        var access = controller.RequestAccessAsync(CancellationToken.None);
        var sawAcquire = await WaitUntilAsync(() => module.AcquireCount == 1);
        Assert.True(sawAcquire);

        var releaseError = await Record.ExceptionAsync(() => controller.ReleaseAsync(CancellationToken.None));
        Assert.IsType<TimeoutException>(releaseError);

        module.AcquireGate.TrySetResult(true);
        var released = await WaitUntilAsync(() => module.Calls.Contains("release"));
        Assert.True(released);
        await access.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task BrowserReleaseErrorStaysAJsException()
    {
        var module = new ScriptedJsModule { ReleaseFailuresRemaining = 1 };
        var controller = new BrowserCaptureController(module);
        await controller.RequestAccessAsync(CancellationToken.None);

        var failure = await Assert.ThrowsAsync<JSException>(() => controller.ReleaseAsync(CancellationToken.None));

        Assert.Contains("rejected release", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CaptureFaultStopsTheSourceAndTheNextStartCanOpenAgain()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);
        var first = await controller.StartAsync(CancellationToken.None);
        var generation = controller.SourceOwnershipGeneration;

        await module.SessionReference!.Value.OnCaptureFault("MICROPHONE_TRACK_ENDED");

        Assert.True(first.Completion.IsCompleted);
        Assert.False(first.HasEnded);
        Assert.Contains("disconnect", module.Calls);
        Assert.True(controller.SourceOwnershipGeneration > generation);

        module.Live = false;
        await using var second = await controller.StartAsync(CancellationToken.None);

        Assert.Equal("audio/pcm;rate=16000", second.MediaType);
        Assert.Equal(2, module.AcquireCount);
        Assert.Contains("release", module.Calls);
    }

    [Fact]
    public async Task CaptureFaultDuringConnectRejectsTheStart()
    {
        var module = new ScriptedJsModule { PauseStart = true };
        var controller = new BrowserCaptureController(module);
        var start = controller.StartAsync(CancellationToken.None);
        var entered = await WaitUntilAsync(() => module.StartEntered.Task.IsCompleted);
        Assert.True(entered);

        await module.SessionReference!.Value.OnCaptureFault("MICROPHONE_TRACK_ENDED");
        module.StartGate.TrySetResult(true);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => start);
        Assert.Contains("stopped during start", failure.Message, StringComparison.Ordinal);
        Assert.Contains("disconnect", module.Calls);
    }

    [Fact]
    public async Task EmptyPayloadsAreSkippedAndAFaultCarriesTheBrowserMessage()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);
        await using var lease = await controller.StartAsync(CancellationToken.None);
        var session = module.SessionReference!.Value;
        session.OnPcmChunk(null);
        session.OnPcmChunk([]);
        session.OnPcmChunk(Sample());

        await using var reader = lease.ReadPayloadsAsync().GetAsyncEnumerator();
        Assert.True(await reader.MoveNextAsync());
        Assert.Equal(Sample(), reader.Current);

        await session.OnCaptureFault("   ");
        var failure = await Assert.ThrowsAsync<MicrophoneException>(async () => await reader.MoveNextAsync());
        Assert.Contains("Browser microphone capture failed.", failure.Message, StringComparison.Ordinal);
    }
}
