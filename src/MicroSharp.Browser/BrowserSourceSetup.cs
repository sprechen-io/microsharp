namespace MicroSharp.Browser;

/// <summary>Validates new browser acquisitions and publishes the current source switch before using them.</summary>
internal sealed class BrowserSourceSetup(
    BrowserCaptureLifecycle lifecycle,
    BrowserCaptureSource source,
    BrowserSourceConnection connection,
    BrowserSourcePublication publication)
{
    internal async Task<string> AcquireAsync()
    {
        BrowserAcquireResult acquisition;
        try
        {
            acquisition = await connection.Registry
                .AcquireAsync(connection.Options.KeepAudioContextAlive, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            throw new BrowserSourceOwnershipException(
                BrowserSourceFailureKind.Unavailable,
                failure);
        }

        if (acquisition is null)
        {
            throw CreateMalformedAcquisitionFailure();
        }

        var hasSession = acquisition.SessionId is not null;
        var sessionId = acquisition.SessionId;
        var hasErrorValue = acquisition.ErrorName is not null;
        var hasValidFailure = !hasSession && !string.IsNullOrWhiteSpace(acquisition.ErrorName);
        var hasValidSession = hasSession && !string.IsNullOrEmpty(sessionId) && !hasErrorValue;
        if (!hasValidSession && !hasValidFailure)
        {
            var malformedFailure = CreateMalformedAcquisitionFailure();
            if (!string.IsNullOrEmpty(sessionId))
            {
                try
                {
                    await ReleaseMalformedSessionAsync(sessionId).ConfigureAwait(false);
                }
                catch (Exception releaseFailure)
                {
                    throw new BrowserSourceOwnershipException(
                        BrowserSourceFailureKind.Unavailable,
                        new AggregateException(malformedFailure, releaseFailure));
                }
            }

            throw malformedFailure;
        }

        if (hasValidFailure)
        {
            throw CreateAcquisitionFailure(acquisition);
        }

        if (sessionId is null)
        {
            throw CreateMalformedAcquisitionFailure();
        }

        try
        {
            await publication.ReconcileAsync(sessionId).ConfigureAwait(false);
        }
        catch (Exception gateFailure)
        {
            lock (lifecycle.Gate)
            {
                source.QuarantinedSessionId = sessionId;
            }

            try
            {
                await connection.ReleaseSessionAsync(sessionId).ConfigureAwait(false);
            }
            catch (Exception releaseFailure)
            {
                throw new BrowserSourceOwnershipException(
                    BrowserSourceFailureKind.Unavailable,
                    new AggregateException(gateFailure, releaseFailure));
            }

            lock (lifecycle.Gate)
            {
                if (source.QuarantinedSessionId == sessionId)
                {
                    source.QuarantinedSessionId = null;
                    source.LastReleaseTimestamp = connection.Clock.GetTimestamp();
                }
            }

            throw new BrowserSourceOwnershipException(
                BrowserSourceFailureKind.Unavailable,
                gateFailure);
        }

        long? lastReleaseTimestamp;
        lock (lifecycle.Gate)
        {
            lastReleaseTimestamp = source.LastReleaseTimestamp;
        }

        if (lastReleaseTimestamp.HasValue)
        {
            var elapsed = connection.Clock.GetElapsedTime(lastReleaseTimestamp.Value, connection.Clock.GetTimestamp());
            connection.Options.SourceReclaimed?.Invoke(Math.Round(elapsed.TotalMilliseconds));
        }

        return sessionId;
    }

    private async Task ReleaseMalformedSessionAsync(string sessionId)
    {
        lock (lifecycle.Gate)
        {
            source.QuarantinedSessionId = sessionId;
        }

        await connection.ReleaseSessionAsync(sessionId).ConfigureAwait(false);

        lock (lifecycle.Gate)
        {
            if (source.QuarantinedSessionId == sessionId)
            {
                source.QuarantinedSessionId = null;
                source.LastReleaseTimestamp = connection.Clock.GetTimestamp();
            }
        }
    }

    private static BrowserSourceOwnershipException CreateAcquisitionFailure(BrowserAcquireResult acquisition)
    {
        var code = acquisition.ErrorName switch
        {
            "NotFoundError" or "DevicesNotFoundError" or "OverconstrainedError"
                => BrowserSourceFailureKind.DeviceNotFound,
            "NotAllowedError" or "PermissionDeniedError" or "SecurityError"
                => BrowserSourceFailureKind.PermissionDenied,
            _ => BrowserSourceFailureKind.Unavailable
        };

        return new BrowserSourceOwnershipException(code);
    }

    private static BrowserSourceOwnershipException CreateMalformedAcquisitionFailure() =>
        new(
            BrowserSourceFailureKind.Unavailable,
            new InvalidOperationException("The microphone acquisition result is malformed."));
}
