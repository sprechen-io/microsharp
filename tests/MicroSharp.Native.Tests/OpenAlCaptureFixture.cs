namespace MicroSharp.Native.Tests;

internal static class OpenAlCaptureFixture
{
    internal static RecordingOpenAlFactory Factory(short sample = 1, int chunks = 1)
        => new(new RecordingOpenAlHandle(sample, chunks));

    internal static OpenAlMicrophoneCapture Capture(RecordingOpenAlFactory factory, string deviceName = "named-device")
        => new(new OpenAlMicrophoneOptions(deviceName), factory);
}
