using Microsoft.JSInterop;

namespace MicroSharp.Browser;

/// <summary>Applies the controller timeout and retry rules to browser calls.</summary>
internal sealed class BrowserSourceConnection(IJSRuntime jsRuntime, BrowserCaptureControllerOptions options)
{
    private static readonly TimeSpan DefaultReleaseProgressTimeout = TimeSpan.FromSeconds(5);

    internal BrowserCaptureControllerOptions Options { get; } = options;

    internal BrowserSourceRegistry Registry { get; } = new(jsRuntime, options);

    internal TimeProvider Clock { get; } = options.TimeProvider ?? TimeProvider.System;

    internal TimeSpan ReleaseProgressTimeout { get; } = options.ReleaseProgressTimeout > TimeSpan.Zero
        ? options.ReleaseProgressTimeout
        : DefaultReleaseProgressTimeout;

    internal async Task DisconnectSessionAsync(string sessionId)
    {
        try
        {
            await Registry.DisconnectAsync(sessionId, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (JSDisconnectedException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    internal async Task ReleaseSessionAsync(string sessionId)
    {
        try
        {
            await Registry.ReleaseAsync(sessionId, CancellationToken.None)
                .AsTask()
                .WaitAsync(ReleaseProgressTimeout, Clock)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Registry.DetachInFlightRelease(sessionId);
            throw;
        }
        catch (JSDisconnectedException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
