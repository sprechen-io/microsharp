namespace MicroSharp.Browser;

/// <summary>Owns the selected browser source and late acquisition cleanup.</summary>
internal sealed class BrowserCaptureSource(BrowserCaptureLifecycle lifecycle, BrowserSourceConnection connection)
{
    // Acquisition and session identities are shared with stop and release under lifecycle.Gate.
    internal Task<string>? Acquisition { get; set; }

    internal Task<string>? QuarantinedAcquisition { get; set; }

    internal Task? QuarantinedAcquisitionCleanup { get; set; }

    internal string? SessionId { get; set; }

    internal string? QuarantinedSessionId { get; set; }

    internal long? LastReleaseTimestamp { get; set; }

    internal void PublishAcquisitionLocked(string sessionId, Task<string> acquisition)
    {
        SessionId = sessionId;
        if (ReferenceEquals(Acquisition, acquisition))
        {
            Acquisition = null;
        }
    }

    internal void ForgetFailedAcquisitionLocked(Task<string> acquisition)
    {
        if (ReferenceEquals(Acquisition, acquisition) && (acquisition.IsFaulted || acquisition.IsCanceled))
        {
            Acquisition = null;
        }
    }

    internal void QuarantineAcquisitionLocked(Task<string> acquisition)
    {
        QuarantinedAcquisition ??= acquisition;
        if (!ReferenceEquals(QuarantinedAcquisition, acquisition)
            || QuarantinedAcquisitionCleanup is not null)
        {
            return;
        }

        QuarantinedAcquisitionCleanup = CompleteQuarantinedAcquisitionCleanupAsync(acquisition);
    }

    private async Task CompleteQuarantinedAcquisitionCleanupAsync(Task<string> acquisition)
    {
        string sessionId;
        try
        {
            sessionId = await acquisition.ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            lock (lifecycle.Gate)
            {
                if (ReferenceEquals(QuarantinedAcquisition, acquisition))
                {
                    QuarantinedAcquisition = null;
                }
            }

            connection.Options.Diagnostic?.Invoke(exception, "Late microphone acquisition ended without a browser session.");
            return;
        }

        var ownsSession = false;
        lock (lifecycle.Gate)
        {
            if (ReferenceEquals(QuarantinedAcquisition, acquisition))
            {
                QuarantinedAcquisition = null;
                SessionId = sessionId;
                QuarantinedSessionId = sessionId;
                ownsSession = true;
            }
        }

        if (!ownsSession)
        {
            return;
        }

        try
        {
            await connection.ReleaseSessionAsync(sessionId).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            connection.Options.Diagnostic?.Invoke(exception, "Late microphone session cleanup remains retryable.");
            return;
        }

        lock (lifecycle.Gate)
        {
            if (SessionId == sessionId)
            {
                SessionId = null;
            }

            if (QuarantinedSessionId == sessionId)
            {
                QuarantinedSessionId = null;
            }

            LastReleaseTimestamp = connection.Clock.GetTimestamp();
        }
    }

    internal async Task<Exception> ReleaseAfterFailedConnectionAsync(string sessionId, Exception connectionFailure)
    {
        lock (lifecycle.Gate)
        {
            QuarantinedSessionId = sessionId;
        }

        try
        {
            await connection.ReleaseSessionAsync(sessionId).ConfigureAwait(false);
        }
        catch (Exception cleanupFailure)
        {
            return new AggregateException(
                "Microphone connection failed and the browser session could not be released.",
                connectionFailure,
                cleanupFailure);
        }

        lock (lifecycle.Gate)
        {
            if (SessionId == sessionId)
            {
                SessionId = null;
            }

            if (QuarantinedSessionId == sessionId)
            {
                QuarantinedSessionId = null;
            }

            LastReleaseTimestamp = connection.Clock.GetTimestamp();
        }

        return connectionFailure;
    }
}
