using System.IO.Compression;
using System.Security.Cryptography;

namespace MicroSharp.ReleaseGate;

/// <summary>Defines the package cohort and the files required in it.</summary>
public static class ReleasePackages
{
    internal static readonly string[] Ids = ["MicroSharp", "MicroSharp.Browser", "MicroSharp.Native", "MicroSharp.Processing", "MicroSharp.Browser.Playback"];

    internal static readonly IReadOnlyDictionary<string, string[]> Payloads = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["MicroSharp"] = ["lib/net11.0/MicroSharp.dll"],
        ["MicroSharp.Browser"] =
        [
            "lib/net11.0/MicroSharp.Browser.dll",
            "staticwebassets/microsharp-capture.js",
            "staticwebassets/pcm-recorder-processor.js",
        ],
        ["MicroSharp.Native"] = ["lib/net11.0/MicroSharp.Native.dll"],
        ["MicroSharp.Processing"] = ["lib/net11.0/MicroSharp.Processing.dll"],
        ["MicroSharp.Browser.Playback"] =
        [
            "lib/net11.0/MicroSharp.Browser.Playback.dll",
            "staticwebassets/microsharp-playback.js",
            "staticwebassets/pcm-playback-processor.js",
        ],
    };

    public static string PackageIdFromName(string name)
    {
        string? selected = null;
        foreach (var packageId in Ids)
        {
            if (!name.StartsWith(packageId + ".", StringComparison.Ordinal))
            {
                continue;
            }

            if (selected is null || packageId.Length > selected.Length)
            {
                selected = packageId;
            }
        }

        if (selected is null)
        {
            throw new ReleaseGateException($"package file {name} is not one of the release ids");
        }

        return selected;
    }

    public static IReadOnlyDictionary<string, string> PayloadDigests(string packagePath)
    {
        var packageId = PackageIdFromName(Path.GetFileName(packagePath));
        var digests = new Dictionary<string, string>(StringComparer.Ordinal);
        using var archive = ZipFile.OpenRead(packagePath);
        foreach (var inner in Payloads[packageId])
        {
            var entry = archive.GetEntry(inner);
            if (entry is null)
            {
                throw new ReleaseGateException($"{Path.GetFileName(packagePath)} is missing {inner}");
            }

            using var stream = entry.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            digests[inner] = Sha256(memory.ToArray());
        }

        return digests;
    }

    public static string Sha256(byte[] data)
    {
        return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    }

    internal static List<PackageRecord> FileRecords(string packageDir, string version)
    {
        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var packageId in Ids)
        {
            expected[$"{packageId}.{version}.nupkg"] = packageId;
            expected[$"{packageId}.{version}.snupkg"] = packageId;
        }

        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(packageDir))
        {
            var extension = Path.GetExtension(path);
            if (!string.Equals(extension, ".nupkg", StringComparison.Ordinal)
                && !string.Equals(extension, ".snupkg", StringComparison.Ordinal))
            {
                continue;
            }

            found[Path.GetFileName(path)] = path;
        }

        var missing = expected.Keys.Except(found.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var extra = found.Keys.Except(expected.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            throw new ReleaseGateException("required package file is missing: " + string.Join(", ", missing));
        }

        if (extra.Count > 0)
        {
            throw new ReleaseGateException("unexpected package file: " + string.Join(", ", extra));
        }

        var records = new List<PackageRecord>(expected.Count);
        foreach (var name in expected.Keys.Order(StringComparer.Ordinal))
        {
            var path = found[name];
            RejectNativeLibrary(path);
            if (string.Equals(expected[name], "MicroSharp.Browser.Playback", StringComparison.Ordinal) &&
                name.EndsWith(".snupkg", StringComparison.Ordinal))
            {
                RequirePlaybackSymbols(path);
            }
            records.Add(new PackageRecord(expected[name], name, Sha256(File.ReadAllBytes(path))));
        }

        return records;
    }

    private static void RequirePlaybackSymbols(string path)
    {
        const string entryName = "lib/net11.0/MicroSharp.Browser.Playback.pdb";
        using var archive = ZipFile.OpenRead(path);
        if (archive.GetEntry(entryName) is not { Length: >= 4 } entry)
        {
            throw new ReleaseGateException($"{Path.GetFileName(path)} is missing {entryName}");
        }

        using var stream = entry.Open();
        Span<byte> signature = stackalloc byte[4];
        stream.ReadExactly(signature);
        if (!signature.SequenceEqual("BSJB"u8))
        {
            throw new ReleaseGateException($"{entryName} lacks the portable PDB signature");
        }
    }

    private static void RejectNativeLibrary(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        foreach (var entry in archive.Entries)
        {
            if (BundlesOpenAl(entry.FullName))
            {
                throw new ReleaseGateException($"{Path.GetFileName(path)} bundles an OpenAL native library");
            }
        }
    }

    private static bool BundlesOpenAl(string fullName)
    {
        var name = fullName.Replace('\\', '/');
        if (name.Contains("libopenal", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (name.Contains("soft_oal", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (name.EndsWith("openal32.dll", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return name.Contains("OpenAL.framework", StringComparison.OrdinalIgnoreCase);
    }

    internal readonly record struct PackageRecord(string Id, string File, string Sha256);
}
