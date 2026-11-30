using MicroSharp.Processing;
using static MicroSharp.Processing.Tests.PcmHistoryTestData;

namespace MicroSharp.Processing.Tests;

[Collection(nameof(PcmHistoryRingTests))]
public sealed class PcmHistoryCapacityTests
{
    [Fact]
    public void Capacity_uses_the_format_rate()
    {
        var slow = new PcmFormat(8_000, TimeSpan.FromMilliseconds(20));
        var ring = new PcmHistoryRing(slow, TimeSpan.FromMilliseconds(100));

        Assert.Equal(100 * 8_000 * PcmFormat.BytesPerSample / 1000, ring.CapacityBytes);
        Assert.Equal(0, ring.CapacityBytes % PcmFormat.BytesPerSample);
    }

    [Fact]
    public void Capacity_rejects_non_positive_fractional_and_unaligned_history()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PcmHistoryRing.ByteCapacity(Format, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => PcmHistoryRing.ByteCapacity(Format, TimeSpan.FromMilliseconds(-5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PcmHistoryRing.ByteCapacity(Format, TimeSpan.FromMilliseconds(1.5)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PcmHistoryRing.ByteCapacity(Format, TimeSpan.FromMilliseconds(int.MaxValue)));

        var narrow = new PcmFormat(500, TimeSpan.FromMilliseconds(20));
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            PcmHistoryRing.ByteCapacity(narrow, TimeSpan.FromMilliseconds(1)));
        Assert.Contains("whole number of PCM frames", error.Message, StringComparison.Ordinal);

        var wide = new PcmFormat(44_100, TimeSpan.FromMilliseconds(20));
        var fractionalFrame = Assert.Throws<ArgumentOutOfRangeException>(() =>
            PcmHistoryRing.ByteCapacity(wide, TimeSpan.FromMilliseconds(1)));
        Assert.Contains("whole number of PCM frames", fractionalFrame.Message, StringComparison.Ordinal);
        Assert.Equal(10 * 44_100 * PcmFormat.BytesPerSample / 1000, PcmHistoryRing.ByteCapacity(wide, TimeSpan.FromMilliseconds(10)));
        Assert.Equal(20 * 44_100 * PcmFormat.BytesPerSample / 1000, PcmHistoryRing.ByteCapacity(wide, TimeSpan.FromMilliseconds(20)));

        var inexactTicks = Assert.Throws<ArgumentOutOfRangeException>(() =>
            PcmHistoryRing.ByteCapacity(Format, TimeSpan.FromTicks(10_001)));
        Assert.Contains("whole number of milliseconds", inexactTicks.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Capacity_rejects_a_null_format()
    {
        Assert.Throws<ArgumentNullException>(() => new PcmHistoryRing(null!, TimeSpan.FromMilliseconds(20)));
    }
}
