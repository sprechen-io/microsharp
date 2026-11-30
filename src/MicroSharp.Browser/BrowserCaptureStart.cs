using Microsoft.JSInterop;

namespace MicroSharp.Browser;

/// <summary>Claims and connects the active recording, including failed-start recovery.</summary>
internal sealed class BrowserCaptureStart(
    BrowserCaptureLifecycle lifecycle,
    BrowserCaptureSource source,
    BrowserSourceConnection connection,
    BrowserCaptureAcquisition acquisitionOwner,
    BrowserSourcePublication publication,
    BrowserCaptureStop stop)
{
    private const string SampleRateParameter = "rate=";

    internal async Task<BrowserCaptureLease> StartAsync(
        PcmFormat format,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(format);

        var (recording, acquisition, lifecycleVersion) =
            await ClaimLifecycleAsync().ConfigureAwait(false);

        string sessionId;
        var browserConnectPending = false;
        try
        {
            sessionId = await acquisition.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            lock (lifecycle.Gate)
            {
                if (lifecycle.Owns(lifecycleVersion))
                {
                    lifecycle.Recording = null;
                    lifecycle.TransitionInProgress = false;
                }

                source.ForgetFailedAcquisitionLocked(acquisition);
            }

            recording.StartFailed(exception);
            throw;
        }

        bool stillOwned;
        lock (lifecycle.Gate)
        {
            stillOwned = lifecycle.Owns(lifecycleVersion);

            if (stillOwned)
            {
                source.PublishAcquisitionLocked(sessionId, acquisition);
            }
        }

        if (!stillOwned)
        {
            var stopped = new InvalidOperationException("Microphone recorder was stopped during start.");
            recording.StartFailed(stopped);
            throw stopped;
        }

        try
        {
            await publication.ReconcileAsync().ConfigureAwait(false);
            lock (lifecycle.Gate)
            {
                stillOwned = lifecycle.Owns(lifecycleVersion);
            }

            if (!stillOwned)
            {
                throw new InvalidOperationException("Microphone recorder was stopped during start.");
            }

            browserConnectPending = true;
            var mimeType = await connection.Registry.ConnectAsync(
                    sessionId,
                    recording,
                    format,
                    connection.Options.QueueCapacityChunks,
                    error => OnCaptureFaultedAsync(recording, error),
                    cancellationToken)
                .ConfigureAwait(false);

            browserConnectPending = false;
            AssertReportedSampleRate(mimeType, format.SampleRateHz);

            lock (lifecycle.Gate)
            {
                stillOwned = lifecycle.Owns(lifecycleVersion);
                if (stillOwned)
                {
                    lifecycle.TransitionInProgress = false;
                }
            }

            if (!stillOwned)
            {
                var stopped = new InvalidOperationException("Microphone recorder was stopped during start.");
                throw stopped;
            }

            recording.SetMediaType(mimeType);
            return recording;
        }
        catch (Exception exception)
        {
            var failure = await RecoverFailedStartAsync(
                    lifecycleVersion,
                    recording,
                    sessionId,
                    exception,
                    browserConnectPending,
                    cancellationToken)
                .ConfigureAwait(false);

            recording.StartFailed(failure);

            throw failure;
        }
    }

    private async Task OnCaptureFaultedAsync(BrowserCaptureLease recording, Exception exception)
    {
        _ = exception;
        await stop.StopRecordingAsync(recording, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<(BrowserCaptureLease Recording, Task<string> Acquisition, int LifecycleVersion)>
        ClaimLifecycleAsync()
    {
        while (true)
        {
            BrowserCaptureLease? retainedFailedStop;
            lock (lifecycle.Gate)
            {
                if (lifecycle.TransitionInProgress)
                {
                    throw new InvalidOperationException("Microphone recorder is already running.");
                }

                retainedFailedStop = lifecycle.RecordingNeedsStopRetry ? lifecycle.Recording : null;
                if (lifecycle.Recording is not null && retainedFailedStop is null)
                {
                    throw new InvalidOperationException("Microphone recorder is already running.");
                }

                if (retainedFailedStop is null)
                {
                    var recording = new BrowserCaptureLease(stop.StopRecordingAsync);
                    lifecycle.Recording = recording;
                    lifecycle.RecordingNeedsStopRetry = false;
                    lifecycle.TransitionInProgress = true;
                    var lifecycleVersion = lifecycle.Generation;
                    return (recording, acquisitionOwner.GetOrStartLocked(), lifecycleVersion);
                }
            }

            await stop.StopRecordingAsync(retainedFailedStop, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task<Exception> RecoverFailedStartAsync(
        int lifecycleVersion,
        BrowserCaptureLease recording,
        string sessionId,
        Exception exception,
        bool browserConnectPending,
        CancellationToken cancellationToken)
    {
        Task? supersedingRelease = null;
        Task? supersedingStop = null;
        var ownsFailedStartCleanup = false;
        var retainedForStopRetry = false;
        lock (lifecycle.Gate)
        {
            if (lifecycle.Owns(lifecycleVersion))
            {
                ownsFailedStartCleanup = true;
                lifecycle.Recording = null;
                lifecycle.TransitionInProgress = false;
            }
            else
            {
                supersedingRelease = lifecycle.ReleaseCompletion?.Task;
                supersedingStop = lifecycle.StopCompletion?.Task;
                retainedForStopRetry = supersedingRelease is null
                    && supersedingStop is null
                    && ReferenceEquals(lifecycle.Recording, recording)
                    && !lifecycle.TransitionInProgress;
            }
        }

        Exception failure;
        var recoverFailedSupersedingStop = retainedForStopRetry;
        if (ownsFailedStartCleanup)
        {
            failure = await source.ReleaseAfterFailedConnectionAsync(sessionId, exception).ConfigureAwait(false);
        }
        else
        {
            try
            {
                if (supersedingRelease is not null)
                {
                    await supersedingRelease.ConfigureAwait(false);
                }
                else if (supersedingStop is not null)
                {
                    await supersedingStop.ConfigureAwait(false);
                }

                failure = exception;
            }
            catch (Exception lifecycleFailure)
            {
                recoverFailedSupersedingStop = supersedingStop is not null;
                failure = new AggregateException(exception, lifecycleFailure);
            }
        }

        if (recoverFailedSupersedingStop)
        {
            failure = await stop.RecoverFailedSupersedingStopAsync(recording, failure).ConfigureAwait(false);
        }

        if (browserConnectPending
            && (exception is not OperationCanceledException
                || !cancellationToken.IsCancellationRequested))
        {
            failure = new BrowserSourceOwnershipException(
                BrowserSourceFailureKind.Unavailable,
                failure);
        }

        return failure;
    }

    private static void AssertReportedSampleRate(string? mimeType, int sampleRateHz)
    {
        if (ReadSampleRateHz(mimeType) == sampleRateHz)
        {
            return;
        }

        throw new BrowserSourceOwnershipException(
            BrowserSourceFailureKind.Unavailable,
            new InvalidOperationException(
                $"Microphone reported '{mimeType}'; capture requires {SampleRateParameter}{sampleRateHz}."));
    }

    private static int? ReadSampleRateHz(string? mimeType)
    {
        foreach (var parameter in (mimeType ?? string.Empty).Split(';', StringSplitOptions.TrimEntries))
        {
            if (parameter.StartsWith(SampleRateParameter, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(parameter.AsSpan(SampleRateParameter.Length), out var hertz))
            {
                return hertz;
            }
        }

        return null;
    }
}
