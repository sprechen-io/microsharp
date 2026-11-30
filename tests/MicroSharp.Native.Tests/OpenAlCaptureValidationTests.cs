using System.Buffers.Binary;
using Microsoft.Extensions.DependencyInjection;
using static MicroSharp.Native.Tests.OpenAlCaptureFixture;

namespace MicroSharp.Native.Tests;

public sealed class OpenAlCaptureValidationTests
{
    [Fact]
    public void EmptyDeviceNameIsRejectedBeforeOpenAl()
    {
        Assert.Throws<ArgumentException>(() => new OpenAlMicrophoneOptions(" "));
    }

    [Fact]
    public async Task UnsupportedFormatDoesNotOpenADevice()
    {
        var factory = Factory();
        var capture = Capture(factory);

        var error = await Assert.ThrowsAsync<MicrophoneException>(() => capture.StartAsync(new MicrophoneCaptureRequest
        {
            Format = new PcmFormat(22_050, TimeSpan.FromMilliseconds(20)),
        }));

        Assert.Equal(MicrophoneErrorCode.UnsupportedFormat, error.Code);
        Assert.Equal(0, factory.OpenCount);
    }

    [Fact]
    public async Task WaitBackpressureDoesNotOpenADevice()
    {
        var factory = Factory();
        var capture = Capture(factory);

        var error = await Assert.ThrowsAsync<MicrophoneException>(() => capture.StartAsync(new MicrophoneCaptureRequest
        {
            Backpressure = CaptureBackpressure.Wait,
        }));

        Assert.Equal(MicrophoneErrorCode.UnsupportedBackpressure, error.Code);
        Assert.Equal(0, factory.OpenCount);
    }

    [Fact]
    public async Task CancellingBeforeOpenDoesNotOpenADevice()
    {
        var factory = Factory();
        var capture = Capture(factory);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => capture.StartAsync(
            new MicrophoneCaptureRequest(),
            cancelled.Token));

        Assert.Equal(0, factory.OpenCount);
        Assert.Equal(0, factory.Handle.DisposeCount);
    }

    [Fact]
    public async Task PermissionFollowsTheNamedDevice()
    {
        var factory = Factory();
        var capture = Capture(factory, "named-device");

        var missing = await capture.GetPermissionAsync();
        factory.Devices.Add("named-device");
        var present = await capture.GetPermissionAsync();

        Assert.Equal(MicrophonePermissionState.Denied, missing.State);
        Assert.Equal(MicrophonePermissionState.Granted, present.State);
    }

    [Fact]
    public async Task RequestAccessDoesNotOpenWhenTheNameIsAbsent()
    {
        var factory = Factory();
        var capture = Capture(factory);

        var error = await Assert.ThrowsAsync<MicrophoneException>(() => capture.RequestAccessAsync());

        Assert.Equal(MicrophoneErrorCode.DeviceNotFound, error.Code);
        Assert.Equal(0, factory.OpenCount);
    }

    [Fact]
    public void DependencyInjectionRegistersTheOperatingSystemAdapter()
    {
        var services = new ServiceCollection();
        services.AddMicroSharpOpenAlMicrophone(new OpenAlMicrophoneOptions("named-device"));
        using var provider = services.BuildServiceProvider();

        var capture = provider.GetRequiredService<IMicrophoneCapture>();

        Assert.IsType<OpenAlMicrophoneCapture>(capture);
        Assert.True(capture.CapturesOperatingSystemDevice);
        Assert.False(capture.RequiresBrowserHost);
        Assert.Equal(OpenAlMicrophoneCapture.AdapterId, capture.AdapterName);
    }
}
