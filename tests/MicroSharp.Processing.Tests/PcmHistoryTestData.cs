using MicroSharp.Processing;

namespace MicroSharp.Processing.Tests;

internal static class PcmHistoryTestData
{
    internal static readonly PcmFormat Format = PcmFormat.Default;

    internal static byte[] Pattern(int byteCount, int seed = 0)
    {
        var data = new byte[byteCount];
        for (var index = 0; index < data.Length; index++)
        {
            data[index] = (byte)((index + seed) & 0xFF);
        }

        return data;
    }
}
