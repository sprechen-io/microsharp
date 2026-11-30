namespace MicroSharp.Browser;

/// <summary>Shares in-flight work and releases quarantined sources before trying again.</summary>
internal sealed class BrowserCaptureAcquisition(
    BrowserCaptureLifecycle lifecycle,
    BrowserCaptureSource source,
    BrowserSourceConnection connection,
    BrowserSourceSetup setup)
{
    internal Task<string> GetOrStartLocked()
    {
        if (source.QuarantinedAcquisitionCleanup is not null)
        {
            return source.Acquisition ??= FinishQuarantinedAcquisitionCleanupAndAcquireAsync(
                source.QuarantinedAcquisitionCleanup);
        }

        if (source.QuarantinedAcquisition is not null)
        {
            return source.Acquisition ??= ReleaseQuarantinedAcquisitionAndAcquireAsync(
                source.QuarantinedAcquisition);
        }

        if (source.QuarantinedSessionId is not null)
        {
            return source.Acquisition ??= ReleaseQuarantinedSessionAndAcquireAsync(source.QuarantinedSessionId);
        }

        return source.Acquisition ??= source.SessionId is not null
            ? EnsureLiveSessionAsync(source.SessionId)
            : setup.AcquireAsync();
    }

    private async Task<string> FinishQuarantinedAcquisitionCleanupAndAcquireAsync(Task cleanup)
    {
        try
        {
            await cleanup
                .WaitAsync(connection.ReleaseProgressTimeout, connection.Clock)
                .ConfigureAwait(false);
        }
        catch (TimeoutException timeout)
        {
            throw new BrowserSourceOwnershipException(
                BrowserSourceFailureKind.Unavailable,
                timeout);
        }

        string? quarantinedSessionId;
        lock (lifecycle.Gate)
        {
            if (ReferenceEquals(source.QuarantinedAcquisitionCleanup, cleanup))
            {
                source.QuarantinedAcquisitionCleanup = null;
            }

            quarantinedSessionId = source.QuarantinedSessionId;
        }

        return quarantinedSessionId is not null
            ? await ReleaseQuarantinedSessionAndAcquireAsync(quarantinedSessionId).ConfigureAwait(false)
            : await setup.AcquireAsync().ConfigureAwait(false);
    }

    private async Task<string> ReleaseQuarantinedAcquisitionAndAcquireAsync(
        Task<string> acquisition)
    {
        string sessionId;
        try
        {
            sessionId = await acquisition
                .WaitAsync(connection.ReleaseProgressTimeout, connection.Clock)
                .ConfigureAwait(false);
        }
        catch (TimeoutException timeout)
        {
            throw new BrowserSourceOwnershipException(
                BrowserSourceFailureKind.Unavailable,
                timeout);
        }
        catch
        {
            lock (lifecycle.Gate)
            {
                if (ReferenceEquals(source.QuarantinedAcquisition, acquisition))
                {
                    source.QuarantinedAcquisition = null;
                }
            }

            throw;
        }

        lock (lifecycle.Gate)
        {
            if (ReferenceEquals(source.QuarantinedAcquisition, acquisition))
            {
                source.QuarantinedAcquisition = null;
            }

            source.SessionId = sessionId;
            source.QuarantinedSessionId = sessionId;
        }

        return await ReleaseQuarantinedSessionAndAcquireAsync(sessionId).ConfigureAwait(false);
    }

    private async Task<string> ReleaseQuarantinedSessionAndAcquireAsync(string sessionId)
    {
        try
        {
            await connection.ReleaseSessionAsync(sessionId).ConfigureAwait(false);
        }
        catch (Exception releaseFailure)
        {
            throw new BrowserSourceOwnershipException(
                BrowserSourceFailureKind.Unavailable,
                releaseFailure);
        }

        lock (lifecycle.Gate)
        {
            if (source.QuarantinedSessionId == sessionId)
            {
                source.QuarantinedSessionId = null;
            }

            if (source.SessionId == sessionId)
            {
                source.SessionId = null;
            }

            source.LastReleaseTimestamp = connection.Clock.GetTimestamp();
        }

        return await setup.AcquireAsync().ConfigureAwait(false);
    }

    private async Task<string> EnsureLiveSessionAsync(string sessionId)
    {
        bool isLive;
        try
        {
            isLive = await connection.Registry.IsLiveAsync(sessionId, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            throw new BrowserSourceOwnershipException(
                BrowserSourceFailureKind.Unavailable,
                failure);
        }

        if (isLive)
        {
            return sessionId;
        }

        lock (lifecycle.Gate)
        {
            source.QuarantinedSessionId = sessionId;
        }

        return await ReleaseQuarantinedSessionAndAcquireAsync(sessionId).ConfigureAwait(false);
    }
}
