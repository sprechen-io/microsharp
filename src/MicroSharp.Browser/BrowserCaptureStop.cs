namespace MicroSharp.Browser;

/// <summary>Disconnects the active capture while retaining the source for reuse.</summary>
internal sealed class BrowserCaptureStop(
    BrowserCaptureLifecycle lifecycle,
    BrowserCaptureSource source,
    BrowserSourceConnection connection,
    BrowserCaptureRelease release)
{
    internal Task StopAsync(CancellationToken cancellationToken = default)
    {
        BrowserCaptureLease? recording;
        lock (lifecycle.Gate)
        {
            recording = lifecycle.Recording;
        }

        return recording is null
            ? Task.CompletedTask
            : StopRecordingAsync(recording, cancellationToken);
    }

    internal async Task StopRecordingAsync(BrowserCaptureLease recording, CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        Task? releaseTask;
        Task? activeStopTask;
        TaskCompletionSource? stopCompletion;
        Task<string>? acquisition;
        string? sessionId;
        int lifecycleVersion;

        lock (lifecycle.Gate)
        {
            releaseTask = lifecycle.ReleaseCompletion?.Task;
            activeStopTask = null;
            stopCompletion = null;
            if (releaseTask is not null)
            {
                acquisition = null;
                sessionId = null;
                lifecycleVersion = 0;
            }
            else if (lifecycle.StopCompletion is not null)
            {
                activeStopTask = lifecycle.StopCompletion.Task;
                acquisition = null;
                sessionId = null;
                lifecycleVersion = 0;
            }
            else
            {
                if (!ReferenceEquals(lifecycle.Recording, recording))
                {
                    recording.MarkStopped();
                    return;
                }

                lifecycleVersion = lifecycle.BeginTransitionLocked();
                stopCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                lifecycle.StopCompletion = stopCompletion;
                acquisition = source.Acquisition;
                sessionId = source.SessionId;
            }
        }

        if (activeStopTask is not null)
        {
            await activeStopTask.ConfigureAwait(false);
            return;
        }

        if (releaseTask is not null)
        {
            try
            {
                await releaseTask.ConfigureAwait(false);
                return;
            }
            catch (Exception)
            {
                await StopRecordingAsync(recording, CancellationToken.None).ConfigureAwait(false);
                return;
            }
        }

        if (acquisition is not null)
        {
            try
            {
                sessionId = await acquisition.ConfigureAwait(false);
                lock (lifecycle.Gate)
                {
                    if (lifecycle.Owns(lifecycleVersion))
                    {
                        source.PublishAcquisitionLocked(sessionId, acquisition);
                    }
                }
            }
            catch (Exception)
            {
                sessionId = null;
            }
        }

        var stopCompleted = false;
        Exception? stopFailure = null;
        try
        {
            if (sessionId is not null && lifecycleVersion == lifecycle.Generation)
            {
                await connection.DisconnectSessionAsync(sessionId).ConfigureAwait(false);
            }

            stopCompleted = true;
        }
        catch (Exception exception)
        {
            stopFailure = exception;
            throw;
        }
        finally
        {
            lock (lifecycle.Gate)
            {
                if (lifecycle.Owns(lifecycleVersion))
                {
                    if (stopCompleted)
                    {
                        lifecycle.Recording = null;
                        lifecycle.RecordingNeedsStopRetry = false;
                    }
                    else
                    {
                        lifecycle.RecordingNeedsStopRetry = true;
                    }

                    lifecycle.TransitionInProgress = false;
                }

                if (ReferenceEquals(lifecycle.StopCompletion, stopCompletion))
                {
                    if (stopFailure is null)
                    {
                        stopCompletion?.TrySetResult();
                    }
                    else
                    {
                        stopCompletion?.TrySetException(stopFailure);
                    }

                    lifecycle.StopCompletion = null;
                }
            }
        }

        if (stopCompleted)
        {
            recording.MarkStopped();
        }
    }

    internal async Task<Exception> RecoverFailedSupersedingStopAsync(
        BrowserCaptureLease recording,
        Exception startFailure)
    {
        try
        {
            await StopRecordingAsync(recording, CancellationToken.None).ConfigureAwait(false);
            return startFailure;
        }
        catch (Exception stopRetryFailure)
        {
            try
            {
                await release.ReleaseAsync(CancellationToken.None).ConfigureAwait(false);
                return new AggregateException(startFailure, stopRetryFailure);
            }
            catch (Exception releaseFailure)
            {
                return new AggregateException(startFailure, stopRetryFailure, releaseFailure);
            }
        }
    }
}
