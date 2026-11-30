using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using MicroSharp.ReleaseGate;

namespace MicroSharp.ReleaseGate.Tests;

public sealed class ReleasePreparedPackageTests : ReleaseGateFixture
{
    [Theory]
    [InlineData("MicroSharp.Native.0.1.0.nupkg")]
    [InlineData("MicroSharp.Processing.0.1.0.nupkg")]
    public void RefusesAMissingPackage(string packageFile)
    {
        File.Delete(Path.Combine(_packages, packageFile));
        var error = Assert.Throws<ReleaseGateException>(() => Manifest());
        Assert.Contains(packageFile, error.Message, StringComparison.Ordinal);
        Assert.Contains("missing", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAnExtraPackage()
    {
        var extra = Path.Combine(_packages, "MicroSharp.Extra.0.1.0.nupkg");
        using (var archive = ZipFile.Open(extra, ZipArchiveMode.Create))
        {
            using var stream = archive.CreateEntry("lib/net11.0/Extra.dll").Open();
            stream.Write("x"u8);
        }

        var error = Assert.Throws<ReleaseGateException>(() => Manifest());
        Assert.Contains("unexpected", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("runtimes/linux-x64/native/libopenal.so.1")]
    [InlineData("runtimes/win-x64/native/openal32.dll")]
    public void RefusesABundledNativeLibrary(string entry)
    {
        var path = Path.Combine(_packages, "MicroSharp.Native.0.1.0.nupkg");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            using var stream = archive.CreateEntry(entry).Open();
            stream.Write("native"u8);
        }

        var error = Assert.Throws<ReleaseGateException>(() => Manifest());
        Assert.Contains("OpenAL native library", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BrowserFileNameKeepsItsOwnId()
    {
        Assert.Equal("MicroSharp.Browser", ReleasePackages.PackageIdFromName("MicroSharp.Browser.0.1.0.nupkg"));
        Assert.Equal("MicroSharp.Native", ReleasePackages.PackageIdFromName("MicroSharp.Native.0.1.0.snupkg"));
        Assert.Equal("MicroSharp", ReleasePackages.PackageIdFromName("MicroSharp.0.1.0.nupkg"));
        Assert.Equal("MicroSharp.Processing", ReleasePackages.PackageIdFromName("MicroSharp.Processing.0.1.0.nupkg"));
        Assert.Equal("MicroSharp.Processing", ReleasePackages.PackageIdFromName("MicroSharp.Processing.0.1.0.snupkg"));
    }
}
