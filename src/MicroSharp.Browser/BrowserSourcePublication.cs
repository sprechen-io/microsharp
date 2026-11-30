namespace MicroSharp.Browser;

/// <summary>Reconciles desired source state with the browser without applying stale writes.</summary>
internal sealed class BrowserSourcePublication(
    BrowserCaptureLifecycle lifecycle,
    BrowserCaptureSource source,
    BrowserSourceConnection connection,
    BrowserCaptureRelease release)
{
    private readonly SemaphoreSlim _sourceWriter = new(1, 1);
    private bool _desiredSourceEnabled = true;
    private long _desiredSourceVersion;
    private (int LifecycleVersion, string? SessionId, long DesiredVersion) _appliedSource = (-1, null, -1);
    private CancellationTokenRegistration _sourceCancellationRegistration;

    private bool StillOwnsSourceWriteLocked(
        int lifecycleVersion,
        long desiredVersion,
        string? unpublishedSessionId,
        string sessionId)
        => desiredVersion == _desiredSourceVersion
            && lifecycle.Owns(lifecycleVersion)
            && (unpublishedSessionId is not null || source.SessionId == sessionId);

    internal async Task SetSourceEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        long desiredVersion;
        CancellationTokenRegistration previousRegistration;
        lock (lifecycle.Gate)
        {
            previousRegistration = _sourceCancellationRegistration;
            _sourceCancellationRegistration = default;
            _desiredSourceEnabled = enabled;
            desiredVersion = ++_desiredSourceVersion;
        }

        previousRegistration.Dispose();
        var cancellationRegistration = cancellationToken.Register(
            () => CancelSourcePublication(desiredVersion));
        var registrationIsCurrent = false;
        lock (lifecycle.Gate)
        {
            if (desiredVersion == _desiredSourceVersion)
            {
                _sourceCancellationRegistration = cancellationRegistration;
                registrationIsCurrent = true;
            }
        }

        if (!registrationIsCurrent)
        {
            cancellationRegistration.Dispose();
        }

        await ReconcileAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private void CancelSourcePublication(long desiredVersion)
    {
        var restoreOpenState = false;
        lock (lifecycle.Gate)
        {
            if (desiredVersion == _desiredSourceVersion)
            {
                _sourceCancellationRegistration = default;
                _desiredSourceEnabled = connection.Options.SourceEnabledAfterCancellation;
                _desiredSourceVersion++;
                restoreOpenState = true;
            }
        }

        if (restoreOpenState)
        {
            _ = RestoreSourceAfterCancellationAsync();
        }
    }

    private async Task RestoreSourceAfterCancellationAsync()
    {
        try
        {
            await ReconcileAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            connection.Options.Diagnostic?.Invoke(exception, "Failed to restore the open microphone gate after cancellation.");
        }
    }

    internal async Task ReconcileAsync(
        string? unpublishedSessionId = null,
        CancellationToken cancellationToken = default)
    {
        var terminalFailure = await WriteSourceEnabledAsync(unpublishedSessionId, cancellationToken).ConfigureAwait(false);
        if (!terminalFailure.HasValue)
        {
            return;
        }

        try
        {
            await terminalFailure.Value.ReleaseTask.ConfigureAwait(false);
        }
        catch (Exception releaseException)
        {
            throw new AggregateException(terminalFailure.Value.GateException, releaseException);
        }

        System.Runtime.ExceptionServices.ExceptionDispatchInfo
            .Capture(terminalFailure.Value.GateException)
            .Throw();
        throw new InvalidOperationException("Unreachable after rethrowing the microphone gate failure.");
    }

    private async Task<(Exception GateException, Task ReleaseTask)?> WriteSourceEnabledAsync(
        string? unpublishedSessionId,
        CancellationToken cancellationToken)
    {
        int? unpublishedLifecycleVersion = null;
        if (unpublishedSessionId is not null)
        {
            lock (lifecycle.Gate)
            {
                unpublishedLifecycleVersion = lifecycle.Generation;
            }
        }

        await _sourceWriter.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            while (true)
            {
                string? sessionId;
                int lifecycleVersion;
                bool desiredEnabled;
                long desiredVersion;
                lock (lifecycle.Gate)
                {
                    if (unpublishedLifecycleVersion.HasValue
                        && unpublishedLifecycleVersion.Value != lifecycle.Generation)
                    {
                        return null;
                    }

                    sessionId = unpublishedSessionId ?? source.SessionId;
                    lifecycleVersion = lifecycle.Generation;
                    desiredEnabled = _desiredSourceEnabled;
                    desiredVersion = _desiredSourceVersion;

                    if (_appliedSource == (lifecycleVersion, sessionId, desiredVersion))
                    {
                        return null;
                    }
                }

                if (desiredVersion == 0)
                {
                    return null;
                }

                if (sessionId is null)
                {
                    return null;
                }

                try
                {
                    await connection.Registry
                        .SetSourceEnabledAsync(sessionId, desiredEnabled, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception gateException)
                {
                    var stillCurrent = false;
                    lock (lifecycle.Gate)
                    {
                        stillCurrent = StillOwnsSourceWriteLocked(
                            lifecycleVersion,
                            desiredVersion,
                            unpublishedSessionId,
                            sessionId);
                        if (stillCurrent && unpublishedSessionId is null)
                        {
                            source.QuarantinedSessionId = sessionId;
                        }
                    }

                    if (!stillCurrent)
                    {
                        continue;
                    }

                    if (unpublishedSessionId is not null)
                    {
                        throw;
                    }

                    var releaseTask = release.ReleaseAsync(CancellationToken.None);
                    return (gateException, releaseTask);
                }

                lock (lifecycle.Gate)
                {
                    if (StillOwnsSourceWriteLocked(
                            lifecycleVersion,
                            desiredVersion,
                            unpublishedSessionId,
                            sessionId))
                    {
                        _appliedSource = (lifecycleVersion, sessionId, desiredVersion);
                        return null;
                    }
                }
            }
        }
        finally
        {
            _sourceWriter.Release();
        }
    }
}
