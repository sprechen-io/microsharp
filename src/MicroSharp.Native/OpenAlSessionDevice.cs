namespace MicroSharp.Native;

/// <summary>Serializes capture reads with the final stop, drain and close of the device.</summary>
internal sealed class OpenAlSessionDevice
{
    private readonly IOpenAlCaptureHandle _handle;
    private readonly object _gate = new();
    private bool _closed;

    internal OpenAlSessionDevice(IOpenAlCaptureHandle handle)
    {
        _handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    internal bool TryRead(short[] samples)
    {
        lock (_gate)
        {
            if (_closed || _handle.AvailableSamples < samples.Length)
            {
                return false;
            }

            _handle.Read(samples);
            return true;
        }
    }

    internal IReadOnlyList<byte[]> StopAndDrain(int samplesPerChunk)
    {
        lock (_gate)
        {
            if (_closed)
            {
                return [];
            }

            List<byte[]> drained = [];
            try
            {
                _handle.Stop();
                var samples = new short[samplesPerChunk];
                while (_handle.AvailableSamples >= samples.Length)
                {
                    _handle.Read(samples);
                    drained.Add(PcmEncoding.FromSamples(samples));
                }
            }
            finally
            {
                try
                {
                    _handle.Dispose();
                }
                finally
                {
                    _closed = true;
                }
            }

            return drained;
        }
    }
}
