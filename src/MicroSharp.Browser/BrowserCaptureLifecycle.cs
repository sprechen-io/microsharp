namespace MicroSharp.Browser;

/// <summary>Holds the shared lock and recording transitions for one controller.</summary>
internal sealed class BrowserCaptureLifecycle
{
    private int _generation;

    internal object Gate { get; } = new();

    internal int Generation => Volatile.Read(ref _generation);

    // Read and update the transition state under Gate.
    internal BrowserCaptureLease? Recording { get; set; }

    internal bool TransitionInProgress { get; set; }

    internal bool RecordingNeedsStopRetry { get; set; }

    internal TaskCompletionSource? ReleaseCompletion { get; set; }

    internal TaskCompletionSource? StopCompletion { get; set; }

    internal bool Owns(int generation) => generation == _generation;

    internal int BeginTransitionLocked()
    {
        var generation = ++_generation;
        TransitionInProgress = true;
        return generation;
    }
}
