using MicroSharp;
using Microsoft.JSInterop;
using static MicroSharp.Browser.Tests.BrowserCaptureTestData;

namespace MicroSharp.Browser.Tests;

[Collection(nameof(BrowserCaptureControllerTests))]
public sealed class BrowserCaptureValidationTests
{
    [Fact]
    public async Task CallerSelectsTheSampleRate()
    {
        var module = new ScriptedJsModule();
        var controller = new BrowserCaptureController(module, new BrowserCaptureControllerOptions
        {
            Format = new PcmFormat(48_000, TimeSpan.FromMilliseconds(20)),
            KeepAudioContextAlive = false,
            EchoCancellation = false,
        });

        await using var lease = await controller.StartAsync(CancellationToken.None);

        Assert.Equal("audio/pcm;rate=48000", lease.MediaType);
        Assert.Equal(48_000, module.RequestedSampleRateHz);
        Assert.Equal(false, module.LastAcquirePreferences?["keepAudioContextAlive"]);
        Assert.Equal(false, module.LastAcquirePreferences?["echoCancellation"]);
    }

    [Fact]
    public async Task MalformedAcquisitionIsAnUnavailableFailureWithTheOriginalCause()
    {
        var module = new ScriptedJsModule { MalformedAcquire = true };
        var controller = new BrowserCaptureController(module);

        var failure = await Assert.ThrowsAsync<BrowserSourceOwnershipException>(() => controller.RequestAccessAsync(CancellationToken.None));

        Assert.Equal(BrowserSourceFailureKind.Unavailable, failure.Kind);
        var inner = Assert.IsType<InvalidOperationException>(failure.InnerException);
        Assert.Equal("The microphone acquisition result is malformed.", inner.Message);
    }

    [Theory]
    [InlineData("NotFoundError", BrowserSourceFailureKind.DeviceNotFound, "The microphone device is unavailable.")]
    [InlineData("DevicesNotFoundError", BrowserSourceFailureKind.DeviceNotFound, "The microphone device is unavailable.")]
    [InlineData("OverconstrainedError", BrowserSourceFailureKind.DeviceNotFound, "The microphone device is unavailable.")]
    [InlineData("NotAllowedError", BrowserSourceFailureKind.PermissionDenied, "Microphone access is not permitted.")]
    [InlineData("PermissionDeniedError", BrowserSourceFailureKind.PermissionDenied, "Microphone access is not permitted.")]
    [InlineData("SecurityError", BrowserSourceFailureKind.PermissionDenied, "Microphone access is not permitted.")]
    [InlineData("AbortError", BrowserSourceFailureKind.Unavailable, "Microphone acquisition failed.")]
    public async Task NamedBrowserErrorsKeepTheirKind(string errorName, BrowserSourceFailureKind kind, string message)
    {
        var module = new ScriptedJsModule { AcquireError = errorName };
        var controller = new BrowserCaptureController(module);

        var failure = await Assert.ThrowsAsync<BrowserSourceOwnershipException>(() => controller.RequestAccessAsync(CancellationToken.None));

        Assert.Equal(kind, failure.Kind);
        Assert.Equal(message, failure.Message);
        Assert.Null(failure.InnerException);
    }

    [Fact]
    public async Task ReportedRateMismatchStaysAnInvalidOperationInsideUnavailable()
    {
        var module = new ScriptedJsModule { StartSampleRateHz = 48_000 };
        var controller = new BrowserCaptureController(module);

        var failure = await Assert.ThrowsAsync<BrowserSourceOwnershipException>(() => controller.StartAsync(CancellationToken.None));

        Assert.Equal(BrowserSourceFailureKind.Unavailable, failure.Kind);
        var inner = Assert.IsType<InvalidOperationException>(failure.InnerException);
        Assert.Contains("rate=48000", inner.Message, StringComparison.Ordinal);
        Assert.Contains("rate=16000", inner.Message, StringComparison.Ordinal);
        Assert.Contains("release", module.Calls);
    }

    [Fact]
    public void QueueCapacityMustBePositive()
    {
        var module = new ScriptedJsModule();

        var failure = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new BrowserCaptureController(module, new BrowserCaptureControllerOptions { QueueCapacityChunks = 0 }));

        Assert.Contains("at least one", failure.Message, StringComparison.Ordinal);
    }
}
