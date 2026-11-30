namespace MicroSharp.Browser.Tests;

internal static class BrowserCaptureTestData
{
    internal static byte[] Sample()
    {
        var bytes = new byte[PcmFormat.Default.BytesPerChunk];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)(index + 1);
        }

        return bytes;
    }

    internal static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(10);
        }

        return condition();
    }
}
