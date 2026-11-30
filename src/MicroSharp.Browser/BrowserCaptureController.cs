using Microsoft.JSInterop;

namespace MicroSharp.Browser;

/// <summary>Owns acquisition, reuse, stop and release of one browser microphone source.</summary>
public sealed class BrowserCaptureController
{
    private readonly BrowserCaptureLifecycle _lifecycle = new();
    private readonly BrowserSourceConnection _connection;
    private readonly BrowserCaptureSource _source;
    private readonly BrowserCaptureAcquisition _acquisition;
    private readonly BrowserSourcePublication _publication;
    private readonly BrowserCaptureStart _start;
    private readonly BrowserCaptureStop _stop;
    private readonly BrowserCaptureRelease _release;

    /// <summary>
    /// Advances when stop or release supersedes a capture operation.
    /// </summary>
    public int SourceOwnershipGeneration => _lifecycle.Generation;

    /// <summary>Creates a controller for one browser host.</summary>
    public BrowserCaptureController(IJSRuntime jsRuntime, BrowserCaptureControllerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(jsRuntime);
        options ??= new BrowserCaptureControllerOptions();
        ArgumentNullException.ThrowIfNull(options.Format);
        if (options.QueueCapacityChunks < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.QueueCapacityChunks,
                "Queue capacity must be at least one chunk.");
        }

        _connection = new BrowserSourceConnection(jsRuntime, options);
        _source = new BrowserCaptureSource(_lifecycle, _connection);
        _release = new BrowserCaptureRelease(_lifecycle, _source, _connection);
        _publication = new BrowserSourcePublication(_lifecycle, _source, _connection, _release);
        var setup = new BrowserSourceSetup(_lifecycle, _source, _connection, _publication);
        _acquisition = new BrowserCaptureAcquisition(_lifecycle, _source, _connection, setup);
        _stop = new BrowserCaptureStop(_lifecycle, _source, _connection, _release);
        _start = new BrowserCaptureStart(_lifecycle, _source, _connection, _acquisition, _publication, _stop);
    }

    /// <summary>Starts capture with <see cref="BrowserCaptureControllerOptions.Format"/>.</summary>
    public Task<BrowserCaptureLease> StartAsync(CancellationToken cancellationToken = default)
        => StartAsync(_connection.Options.Format, cancellationToken);

    /// <summary>Starts capture in <paramref name="format"/> and returns the lease.</summary>
    public Task<BrowserCaptureLease> StartAsync(PcmFormat format, CancellationToken cancellationToken = default)
        => _start.StartAsync(format, cancellationToken);

    /// <summary>Stops the active capture and keeps the source.</summary>
    public Task StopAsync(CancellationToken cancellationToken = default)
        => _stop.StopAsync(cancellationToken);

    /// <summary>Releases the source. Concurrent callers share one release.</summary>
    public Task ReleaseAsync(CancellationToken cancellationToken = default)
        => _release.ReleaseAsync(cancellationToken);

    /// <summary>
    /// Publishes whether the source track is enabled.
    /// A stale failure does not release the source. Cancellation publishes
    /// <see cref="BrowserCaptureControllerOptions.SourceEnabledAfterCancellation"/>.
    /// </summary>
    public Task SetSourceEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
        => _publication.SetSourceEnabledAsync(enabled, cancellationToken);

    /// <summary>Acquires or reuses a live source and publishes the selected source state.</summary>
    public async Task RequestAccessAsync(CancellationToken cancellationToken = default)
    {
        Task<string> acquisition;
        int lifecycleVersion;

        lock (_lifecycle.Gate)
        {
            if (_lifecycle.TransitionInProgress)
            {
                throw new InvalidOperationException("Microphone recorder is changing lifecycle state.");
            }

            lifecycleVersion = _lifecycle.Generation;
            acquisition = _acquisition.GetOrStartLocked();
        }

        string sessionId;
        try
        {
            sessionId = await acquisition.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_lifecycle.Gate)
            {
                _source.ForgetFailedAcquisitionLocked(acquisition);
            }

            throw;
        }

        bool keepSession;
        lock (_lifecycle.Gate)
        {
            keepSession = _lifecycle.Owns(lifecycleVersion);
            if (keepSession)
            {
                _source.PublishAcquisitionLocked(sessionId, acquisition);
            }
        }

        if (keepSession)
        {
            await _publication.ReconcileAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Reads track processing for the open source, or an empty report when none is open.</summary>
    public async Task<BrowserTrackProcessing> ReadTrackProcessingAsync(CancellationToken cancellationToken = default)
    {
        string? sessionId;
        lock (_lifecycle.Gate)
        {
            sessionId = _source.SessionId;
        }

        if (sessionId is null)
        {
            return BrowserTrackProcessing.Unknown;
        }

        try
        {
            return await _connection.Registry
                .ReadTrackProcessingAsync(sessionId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JSException)
        {
            return BrowserTrackProcessing.Unknown;
        }
        catch (JSDisconnectedException)
        {
            return BrowserTrackProcessing.Unknown;
        }
        catch (ObjectDisposedException)
        {
            return BrowserTrackProcessing.Unknown;
        }
    }
}
