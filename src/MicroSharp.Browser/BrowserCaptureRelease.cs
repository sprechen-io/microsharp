namespace MicroSharp.Browser;

/// <summary>Coalesces releases and settles or quarantines a pending acquisition.</summary>
internal sealed class BrowserCaptureRelease(BrowserCaptureLifecycle lifecycle, BrowserCaptureSource source, BrowserSourceConnection connection)
{
    internal Task ReleaseAsync(CancellationToken cancellationToken = default)
    {
        TaskCompletionSource completion;
        lock (lifecycle.Gate)
        {
            if (lifecycle.ReleaseCompletion is not null)
            {
                return WaitForLifecycleCompletionAsync(lifecycle.ReleaseCompletion.Task, cancellationToken);
            }

            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lifecycle.ReleaseCompletion = completion;
        }

        _ = CompleteReleaseAsync(completion);
        return WaitForLifecycleCompletionAsync(completion.Task, cancellationToken);
    }

    private static Task WaitForLifecycleCompletionAsync(Task completion, CancellationToken cancellationToken)
        => cancellationToken.CanBeCanceled ? completion.WaitAsync(cancellationToken) : completion;

    private async Task ReleaseCoreAsync()
    {
        Task<string>? acquisition;
        Task? quarantinedAcquisitionCleanup;
        string? sessionId;
        BrowserCaptureLease? recording;
        int lifecycleVersion;

        lock (lifecycle.Gate)
        {
            lifecycleVersion = lifecycle.BeginTransitionLocked();
            quarantinedAcquisitionCleanup = source.QuarantinedAcquisitionCleanup;
            acquisition = source.Acquisition
                ?? (quarantinedAcquisitionCleanup is null ? source.QuarantinedAcquisition : null);
            sessionId = source.QuarantinedSessionId ?? source.SessionId;
            recording = lifecycle.Recording;
        }

        var releaseCompleted = false;
        try
        {
            if (acquisition is not null)
            {
                try
                {
                    sessionId = await acquisition
                        .WaitAsync(connection.ReleaseProgressTimeout, connection.Clock)
                        .ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    QuarantineStalledAcquisition(lifecycleVersion, acquisition);

                    throw;
                }
                catch (Exception)
                {
                    var settlement = ReconcileFailedAcquisition(lifecycleVersion, acquisition);
                    sessionId = settlement.SessionId;

                    if (settlement.RecoveryStillPending)
                    {
                        throw;
                    }
                }
            }
            else if (quarantinedAcquisitionCleanup is not null)
            {
                await quarantinedAcquisitionCleanup
                    .WaitAsync(connection.ReleaseProgressTimeout, connection.Clock)
                    .ConfigureAwait(false);

                lock (lifecycle.Gate)
                {
                    if (ReferenceEquals(source.QuarantinedAcquisitionCleanup, quarantinedAcquisitionCleanup))
                    {
                        source.QuarantinedAcquisitionCleanup = null;
                    }

                    sessionId = source.QuarantinedSessionId ?? source.SessionId;
                }
            }

            if (sessionId is not null)
            {
                lock (lifecycle.Gate)
                {
                    if (lifecycle.Owns(lifecycleVersion))
                    {
                        if (source.QuarantinedSessionId != sessionId)
                        {
                            source.SessionId = sessionId;
                        }

                        if (ReferenceEquals(source.Acquisition, acquisition))
                        {
                            source.Acquisition = null;
                        }
                    }
                }

                await connection.ReleaseSessionAsync(sessionId).ConfigureAwait(false);
            }

            releaseCompleted = true;
        }
        finally
        {
            lock (lifecycle.Gate)
            {
                if (ReferenceEquals(lifecycle.Recording, recording))
                {
                    lifecycle.Recording = null;
                    lifecycle.RecordingNeedsStopRetry = false;
                }

                if (lifecycle.Owns(lifecycleVersion))
                {
                    if (releaseCompleted)
                    {
                        source.Acquisition = null;
                        source.QuarantinedAcquisition = null;
                        source.QuarantinedAcquisitionCleanup = null;
                        source.SessionId = null;
                        source.QuarantinedSessionId = null;
                        if (sessionId is not null)
                        {
                            source.LastReleaseTimestamp = connection.Clock.GetTimestamp();
                        }
                    }
                    else if (sessionId is not null)
                    {
                        source.SessionId = sessionId;
                        source.QuarantinedSessionId = sessionId;
                    }
                }
            }

            recording?.ReleaseCaptureEnded();
        }
    }

    private void QuarantineStalledAcquisition(int lifecycleVersion, Task<string> acquisition)
    {
        lock (lifecycle.Gate)
        {
            if (lifecycle.Owns(lifecycleVersion))
            {
                source.QuarantineAcquisitionLocked(acquisition);
                if (ReferenceEquals(source.Acquisition, acquisition))
                {
                    source.Acquisition = null;
                }
            }
        }
    }

    private (string? SessionId, bool RecoveryStillPending) ReconcileFailedAcquisition(
        int lifecycleVersion,
        Task<string> acquisition)
    {
        lock (lifecycle.Gate)
        {
            var recoveryStillPending = source.QuarantinedAcquisition is not null
                && !ReferenceEquals(source.QuarantinedAcquisition, acquisition);
            if (recoveryStillPending)
            {
                source.Acquisition = null;
            }

            if (!recoveryStillPending && lifecycle.Owns(lifecycleVersion))
            {
                source.Acquisition = null;
            }

            if (!recoveryStillPending
                && ReferenceEquals(source.QuarantinedAcquisition, acquisition))
            {
                source.QuarantinedAcquisition = null;
            }

            return (source.QuarantinedSessionId ?? source.SessionId, recoveryStillPending);
        }
    }

    private async Task CompleteReleaseAsync(TaskCompletionSource completion)
    {
        try
        {
            await ReleaseCoreAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            lock (lifecycle.Gate)
            {
                if (ReferenceEquals(lifecycle.ReleaseCompletion, completion))
                {
                    completion.TrySetException(exception);
                    lifecycle.ReleaseCompletion = null;
                    lifecycle.TransitionInProgress = false;
                }
            }

            return;
        }

        lock (lifecycle.Gate)
        {
            if (ReferenceEquals(lifecycle.ReleaseCompletion, completion))
            {
                completion.TrySetResult();
                lifecycle.ReleaseCompletion = null;
                lifecycle.TransitionInProgress = false;
            }
        }
    }
}
