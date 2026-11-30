using MicroSharp;
using Microsoft.JSInterop;
using static MicroSharp.Browser.Tests.BrowserCaptureTestData;

namespace MicroSharp.Browser.Tests;

[Collection(nameof(BrowserCaptureControllerTests))]
public sealed class BrowserSourcePublicationTests
{
    [Fact]
    public async Task CancelledSourceWritePublishesTheConfiguredValue()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module, new BrowserCaptureControllerOptions
        {
            SourceEnabledAfterCancellation = true,
        });
        await controller.RequestAccessAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var failure = await Record.ExceptionAsync(() => controller.SetSourceEnabledAsync(false, cancellation.Token));
        Assert.IsAssignableFrom<OperationCanceledException>(failure);
        var restored = await WaitUntilAsync(() => module.SourceEnabled.Count > 0 && module.SourceEnabled[^1]);

        Assert.True(restored);
        Assert.All(module.SourceEnabled, enabled => Assert.True(enabled));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PendingCancellationPublishesTheConfiguredSourceState(bool restore)
    {
        var module = new ScriptedJsModule { PauseSetSource = true };
        var controller = new BrowserCaptureController(module, new BrowserCaptureControllerOptions
        {
            SourceEnabledAfterCancellation = restore,
        });
        await controller.RequestAccessAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var pending = controller.SetSourceEnabledAsync(false, cancellation.Token);
        var entered = await WaitUntilAsync(() => module.Calls.Count(call => call == "setSourceEnabled") == 1);
        Assert.True(entered);

        await cancellation.CancelAsync();
        module.SetSourceGate.TrySetResult(true);
        var failure = await Record.ExceptionAsync(() => pending.WaitAsync(TimeSpan.FromSeconds(2)));
        var restored = await WaitUntilAsync(() => module.SourceEnabled.Count > 0 && module.SourceEnabled[^1] == restore);

        Assert.IsAssignableFrom<OperationCanceledException>(failure);
        Assert.True(restored);
        Assert.DoesNotContain("release", module.Calls);
    }

    [Fact]
    public async Task StaleSourceFailureDoesNotReleaseTheSource()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module);
        await controller.RequestAccessAsync(CancellationToken.None);
        module.PauseSetSource = true;
        module.FailNextSetSource = true;
        var first = controller.SetSourceEnabledAsync(false, CancellationToken.None);
        var entered = await WaitUntilAsync(() => module.Calls.Contains("setSourceEnabled"));
        Assert.True(entered);

        module.PauseSetSource = false;
        var second = controller.SetSourceEnabledAsync(true, CancellationToken.None);
        module.SetSourceGate.TrySetResult(true);
        await first.WaitAsync(TimeSpan.FromSeconds(2));
        await second.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.DoesNotContain("release", module.Calls);
        Assert.NotEmpty(module.SourceEnabled);
        Assert.All(module.SourceEnabled, enabled => Assert.True(enabled));
    }

    [Fact]
    public async Task SourceWriteFailureFromAReleasedGenerationKeepsTheReplacement()
    {
        var module = new ScriptedJsModule { PauseSetSource = true, FailNextSetSource = true };
        var controller = new BrowserCaptureController(module);
        await controller.RequestAccessAsync();
        var generation = controller.SourceOwnershipGeneration;

        var write = controller.SetSourceEnabledAsync(false);
        try
        {
            await module.SetSourceEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await controller.ReleaseAsync().WaitAsync(TimeSpan.FromSeconds(2));
            Assert.True(controller.SourceOwnershipGeneration > generation);

            module.AcquireSessionId = "session-2";
            var replacement = controller.RequestAccessAsync();
            module.SetSourceGate.TrySetResult(true);

            await write.WaitAsync(TimeSpan.FromSeconds(2));
            await replacement.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Single(module.Calls, call => call == "release");
            Assert.Equal(2, module.AcquireCount);
            Assert.Equal(["session-2"], module.SourceWriteSessionIds);
            Assert.Equal([false], module.SourceEnabled);
        }
        finally
        {
            module.SetSourceGate.TrySetResult(true);
        }
    }

    [Fact]
    public async Task CurrentSourceFailureReleasesTheSourceAndSurfacesTheBrowserError()
    {
        var module = new ScriptedJsModule { FailNextSetSource = true };
        var controller = new BrowserCaptureController(module);
        await controller.RequestAccessAsync(CancellationToken.None);

        var failure = await Assert.ThrowsAsync<JSException>(() => controller.SetSourceEnabledAsync(false, CancellationToken.None));

        Assert.Contains("rejected", failure.Message, StringComparison.Ordinal);
        Assert.Contains("release", module.Calls);
    }
}
