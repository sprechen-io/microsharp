namespace MicroSharp.Browser;

/// <summary>Tracks the published capture and serializes stops for the current graph generation.</summary>
internal sealed class BrowserCaptureGraph(
    SemaphoreSlim ownership,
    Func<bool, CancellationToken, Task> stopBrowserGraph)
{
    private Task _graphStop = Task.CompletedTask;
    private int _graphGeneration;
    private int _graphStopIssuedFor;
    private bool _startInFlight;

    internal BrowserMicrophoneSession? Running { get; private set; }

    // Called while the source owner holds the ownership semaphore.
    internal (int Generation, Task PreviousStop) BeginStart()
    {
        if (_startInFlight || Running is { State: MicrophoneSessionState.Running })
        {
            throw new MicrophoneException(MicrophoneErrorCode.Unavailable, "A capture session is already running.");
        }

        _startInFlight = true;
        return (++_graphGeneration, _graphStop);
    }

    internal void Publish(BrowserMicrophoneSession session)
    {
        Running = session;
        EndStart();
    }

    internal void EndStart() => _startInFlight = false;

    internal void Forget(BrowserMicrophoneSession session)
    {
        if (ReferenceEquals(Running, session))
        {
            Running = null;
        }

        EndStart();
    }

    internal async Task AbandonPublishedAsync()
    {
        await ownership.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            var running = Running;
            Running = null;
            if (running is null)
            {
                return;
            }

            try
            {
                await running.AbandonWithoutBrowserCallAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
            }
        }
        finally
        {
            ownership.Release();
        }
    }

    internal async Task StopAsync(int generation, bool releaseDeviceOnStop, CancellationToken cancellationToken)
    {
        Task? alreadyIssued = null;
        TaskCompletionSource? completed = null;
        await ownership.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            // Only the capture published last disconnects the shared browser graph.
            if (generation != _graphGeneration)
            {
                return;
            }

            if (_graphStopIssuedFor == generation)
            {
                alreadyIssued = _graphStop;
            }
            else
            {
                completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _graphStop = completed.Task;
                _graphStopIssuedFor = generation;
            }
        }
        finally
        {
            ownership.Release();
        }

        if (completed is null)
        {
            await alreadyIssued!.ConfigureAwait(false);
            return;
        }

        var failed = false;
        try
        {
            await stopBrowserGraph(releaseDeviceOnStop, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            failed = true;
            throw;
        }
        finally
        {
            if (failed)
            {
                await ownership.WaitAsync(CancellationToken.None).ConfigureAwait(false);
                try
                {
                    if (_graphGeneration == generation && _graphStopIssuedFor == generation)
                    {
                        _graphStopIssuedFor = 0;
                    }
                }
                finally
                {
                    ownership.Release();
                }
            }

            completed.TrySetResult();
        }
    }
}
