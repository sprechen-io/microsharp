using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using MicroSharp.ReleaseGate;

namespace MicroSharp.ReleaseGate.Tests;

public sealed class ReleaseManifestTests : ReleaseGateFixture
{
    [Fact]
    public void AcceptsExactMainCiAndMatchingHashes()
    {
        var manifest = Manifest();
        var paths = CheckCase(Runs(Run(RunId)), Jobs(), manifest);
        string[] expected =
        [
            "MicroSharp.0.1.0.nupkg",
            "MicroSharp.0.1.0.snupkg",
            "MicroSharp.Browser.0.1.0.nupkg",
            "MicroSharp.Browser.0.1.0.snupkg",
            "MicroSharp.Native.0.1.0.nupkg",
            "MicroSharp.Native.0.1.0.snupkg",
            "MicroSharp.Processing.0.1.0.nupkg",
            "MicroSharp.Processing.0.1.0.snupkg",
            "MicroSharp.Browser.Playback.0.1.0.nupkg",
            "MicroSharp.Browser.Playback.0.1.0.snupkg",
        ];
        Assert.Equal(expected, paths.Select(path => Path.GetFileName(path) ?? string.Empty).ToArray());
    }

    [Fact]
    public void RefusesADifferentVersionTag()
    {
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId)), Jobs(), Manifest(), tag: "v0.2.0"));
        Assert.Contains("does not match", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAShortTag()
    {
        Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId)), Jobs(), Manifest(), tag: "v0.1"));
    }

    [Fact]
    public void RefusesAShortCommit()
    {
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId)), Jobs(), Manifest(), commit: "abc"));
        Assert.Contains("full SHA", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAManifestForAnotherCommit()
    {
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId)), Jobs(), Manifest(commit: Other)));
        Assert.Contains("commit", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAHashMismatch()
    {
        var manifest = Manifest();
        var packages = Assert.IsType<JsonArray>(manifest["packages"]);
        var first = Assert.IsType<JsonObject>(packages[0]);
        first["sha256"] = new string('0', 64);
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId)), Jobs(), manifest));
        Assert.Contains("hash mismatch", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LocateFindsANestedManifestAndRefusesTwo()
    {
        var nested = Path.Combine(_root, "download", "microsharp-qualified-packages");
        Directory.CreateDirectory(nested);
        Manifest();
        var manifestPath = Path.Combine(nested, "release-manifest.json");
        File.Copy(Path.Combine(_root, "release-manifest.json"), manifestPath);
        foreach (var path in Directory.EnumerateFiles(_packages))
        {
            File.Copy(path, Path.Combine(nested, Path.GetFileName(path)));
        }

        var found = ReleaseManifest.LocateRelease(Path.Combine(_root, "download"));
        Assert.Equal(Path.GetFullPath(nested), Path.GetFullPath(found.PackageDir));
        Assert.Equal(Path.GetFullPath(manifestPath), Path.GetFullPath(found.ManifestPath));
        var other = Path.Combine(_root, "download", "second");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "release-manifest.json"), "{}");
        var error = Assert.Throws<ReleaseGateException>(() => ReleaseManifest.LocateRelease(Path.Combine(_root, "download")));
        Assert.Contains("one release manifest", error.Message, StringComparison.Ordinal);
    }
}
