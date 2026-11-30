using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using MicroSharp.ReleaseGate;

namespace MicroSharp.ReleaseGate.Tests;

public sealed class ReleaseRestoreTests : ReleaseGateFixture
{
    [Fact]
    public void PackedRestoreBindsAssetsSha512ToTheArchive()
    {
        const string packageId = "MicroSharp.Browser.Playback";
        var cache = Path.Combine(_root, "playback-restore-cache");
        WriteCache(cache, packageId.ToLowerInvariant(), "lib/net11.0/MicroSharp.Browser.Playback.dll", "playback-dll"u8.ToArray());
        WriteCache(cache, packageId.ToLowerInvariant(), "staticwebassets/microsharp-playback.js", "playback-js"u8.ToArray());
        WriteCache(cache, packageId.ToLowerInvariant(), "staticwebassets/pcm-playback-processor.js", "playback-processor-js"u8.ToArray());
        var archive = File.ReadAllBytes(Path.Combine(_packages, $"{packageId}.0.1.0.nupkg"));
        var library = new JsonObject { ["sha512"] = Convert.ToBase64String(SHA512.HashData(archive)) };
        var document = new JsonObject
        {
            ["packageFolders"] = new JsonObject { [cache] = new JsonObject() },
            ["libraries"] = new JsonObject { [$"{packageId}/0.1.0"] = library },
        };
        var assets = Path.Combine(_root, "MicroSharp.PlaybackWasm.project.assets.json");
        File.WriteAllText(assets, document.ToJsonString());

        PackedRestoreChecker.Verify(_packages, cache, _propsPath, [assets], []);

        library["sha512"] = Convert.ToBase64String(SHA512.HashData("unrelated archive"u8));
        File.WriteAllText(assets, document.ToJsonString());
        var error = Assert.Throws<ReleaseGateException>(
            () => PackedRestoreChecker.Verify(_packages, cache, _propsPath, [assets], []));
        Assert.Contains($"sha512 for {packageId}", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PayloadMatchIgnoresZipWrapperBytes()
    {
        var first = Path.Combine(_packages, "MicroSharp.0.1.0.nupkg");
        var second = Path.Combine(_root, "MicroSharp.0.1.0.nupkg");
        using (var source = ZipFile.OpenRead(first))
        using (var target = ZipFile.Open(second, ZipArchiveMode.Create))
        {
            foreach (var entry in source.Entries)
            {
                var created = target.CreateEntry(entry.FullName, CompressionLevel.NoCompression);
                created.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var input = entry.Open();
                using var output = created.Open();
                input.CopyTo(output);
            }
        }

        Assert.NotEqual(File.ReadAllBytes(first), File.ReadAllBytes(second));
        Assert.Equal(ReleasePackages.PayloadDigests(first), ReleasePackages.PayloadDigests(second));
    }

    [Theory]
    [InlineData("MicroSharp.Browser", "staticwebassets/pcm-recorder-processor.js")]
    [InlineData("MicroSharp.Processing", "lib/net11.0/MicroSharp.Processing.dll")]
    public void RestoredPayloadMismatchFails(string packageId, string payload)
    {
        var cache = Path.Combine(_root, "restore-cache");
        WriteCache(cache, "microsharp", "lib/net11.0/MicroSharp.dll", "core-dll"u8.ToArray());
        WriteCache(cache, "microsharp.browser", "lib/net11.0/MicroSharp.Browser.dll", "browser-dll"u8.ToArray());
        WriteCache(cache, "microsharp.browser", "staticwebassets/microsharp-capture.js", "capture-js"u8.ToArray());
        WriteCache(cache, "microsharp.browser", "staticwebassets/pcm-recorder-processor.js", "processor-js"u8.ToArray());
        WriteCache(cache, "microsharp.native", "lib/net11.0/MicroSharp.Native.dll", "native-dll"u8.ToArray());
        WriteCache(cache, "microsharp.processing", "lib/net11.0/MicroSharp.Processing.dll", "processing-dll"u8.ToArray());
        WriteCache(cache, packageId.ToLowerInvariant(), payload, "changed"u8.ToArray());
        var error = Assert.Throws<ReleaseGateException>(() => ReleaseRestorePolicy.CompareRestoredPayloads(_packages, cache, "0.1.0"));
        Assert.Contains(packageId, error.Message, StringComparison.Ordinal);
        Assert.Contains(payload, error.Message, StringComparison.Ordinal);
        Assert.Contains("does not match", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MicroSharp.Browser", "browser-dll", "microsharp-capture.js", "capture-js", "pcm-recorder-processor.js", "processor-js", "playback-js")]
    [InlineData("MicroSharp.Browser.Playback", "playback-dll", "microsharp-playback.js", "playback-js", "pcm-playback-processor.js", "playback-processor-js", "capture-js")]
    public void PublishedCopyIsValidatedAgainstItsOwningPackage(
        string packageId, string dll, string moduleName, string moduleContents,
        string processorName, string processorContents, string otherPackageContents)
    {
        var cache = Path.Combine(_root, "published-copy-cache");
        var id = packageId.ToLowerInvariant();
        var module = $"staticwebassets/{moduleName}";
        WriteCache(cache, id, $"lib/net11.0/{packageId}.dll", Encoding.UTF8.GetBytes(dll));
        WriteCache(cache, id, module, Encoding.UTF8.GetBytes(moduleContents));
        WriteCache(cache, id, $"staticwebassets/{processorName}", Encoding.UTF8.GetBytes(processorContents));
        var published = Path.Combine(_root, "published.js");
        File.WriteAllText(published, moduleContents);

        PackedRestoreChecker.Verify(_packages, cache, _propsPath, [], [$"{published}={module}"]);
        File.WriteAllText(published, otherPackageContents);

        var error = Assert.Throws<ReleaseGateException>(
            () => PackedRestoreChecker.Verify(_packages, cache, _propsPath, [], [$"{published}={module}"]));
        Assert.Contains("does not match packed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AcceptsNugetOrgBesideTheSdkLibraryPacks()
    {
        var config = Path.Combine(_root, "nuget.org-only.config");
        File.WriteAllText(config, "<configuration />");
        var assets = Path.Combine(_root, "project.assets.json");
        var document = new JsonObject
        {
            ["project"] = new JsonObject
            {
                ["restore"] = new JsonObject
                {
                    ["sources"] = new JsonObject
                    {
                        [ReleaseRestorePolicy.NugetOrg] = new JsonObject(),
                        ["/usr/share/dotnet/library-packs"] = new JsonObject(),
                    },
                    ["configFilePaths"] = new JsonArray(Path.GetFullPath(config)),
                },
            },
        };
        File.WriteAllText(assets, document.ToJsonString());
        ReleaseRestorePolicy.RequireNugetOrgOnly(assets, config);
    }

    [Fact]
    public void RefusesALocalFeedSource()
    {
        var assets = Path.Combine(_root, "project.assets.json");
        var document = new JsonObject
        {
            ["project"] = new JsonObject
            {
                ["restore"] = new JsonObject
                {
                    ["sources"] = new JsonObject
                    {
                        [ReleaseRestorePolicy.NugetOrg] = new JsonObject(),
                        ["../artifacts/packages"] = new JsonObject(),
                    },
                },
            },
        };
        File.WriteAllText(assets, document.ToJsonString());
        var error = Assert.Throws<ReleaseGateException>(() => ReleaseRestorePolicy.RequireNugetOrgOnly(assets, null));
        Assert.Contains("not nuget.org", error.Message, StringComparison.Ordinal);
    }
}
