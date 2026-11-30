using System.Text.Json.Nodes;
using static MicroSharp.ReleaseGate.ReleaseJson;

namespace MicroSharp.ReleaseGate;

/// <summary>Verifies restored release payloads and the configured source.</summary>
public static class ReleaseRestorePolicy
{
    public const string NugetOrg = "https://api.nuget.org/v3/index.json";

    public static void CompareRestoredPayloads(string packageDir, string cache, string version)
    {
        var shared = SharedPackagesFolder();
        var resolved = Path.GetFullPath(cache);
        if (string.Equals(resolved, shared, StringComparison.Ordinal) || IsUnder(shared, resolved))
        {
            throw new ReleaseGateException("refusing to compare against the shared NuGet global-packages folder");
        }

        foreach (var packageId in ReleasePackages.Ids)
        {
            var packagePath = Path.Combine(packageDir, $"{packageId}.{version}.nupkg");
            foreach (var (inner, digest) in ReleasePackages.PayloadDigests(packagePath))
            {
                var restored = Path.Combine(cache, packageId.ToLowerInvariant(), version, inner.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(restored))
                {
                    throw new ReleaseGateException($"restored payload is missing: {restored}");
                }

                var restoredDigest = ReleasePackages.Sha256(File.ReadAllBytes(restored));
                if (!string.Equals(restoredDigest, digest, StringComparison.Ordinal))
                {
                    throw new ReleaseGateException($"{packageId} {inner} restored {restoredDigest} does not match packed {digest}");
                }
            }
        }
    }

    public static void RequireNugetOrgOnly(string assetsPath, string? configPath)
    {
        var document = LoadJson(assetsPath);
        if (document["project"] is not JsonObject project || project["restore"] is not JsonObject restore)
        {
            throw new ReleaseGateException($"{assetsPath} does not restore from nuget.org");
        }

        if (restore["sources"] is not JsonObject sources || !sources.ContainsKey(NugetOrg))
        {
            throw new ReleaseGateException($"{assetsPath} does not restore from nuget.org");
        }

        foreach (var source in sources)
        {
            if (string.Equals(source.Key, NugetOrg, StringComparison.Ordinal))
            {
                continue;
            }

            if (Path.IsPathRooted(source.Key) && string.Equals(Path.GetFileName(source.Key), "library-packs", StringComparison.Ordinal))
            {
                continue;
            }

            throw new ReleaseGateException($"restore source is not nuget.org: {source.Key}");
        }

        if (configPath is null)
        {
            return;
        }

        var expected = Path.GetFullPath(configPath);
        var recorded = new List<string>();
        if (restore["configFilePaths"] is JsonArray configs)
        {
            foreach (var item in configs)
            {
                if (item is not JsonValue value || !value.TryGetValue<string>(out var text) || text is null)
                {
                    recorded.Clear();
                    break;
                }

                recorded.Add(Path.GetFullPath(text));
            }
        }

        if (recorded.Count != 1 || !string.Equals(recorded[0], expected, StringComparison.Ordinal))
        {
            throw new ReleaseGateException($"{assetsPath} did not use the nuget.org-only NuGet config");
        }
    }

    private static string SharedPackagesFolder()
    {
        return Path.GetFullPath(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".nuget",
            "packages"));
    }

    private static bool IsUnder(string parent, string candidate)
    {
        var prefix = parent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, StringComparison.Ordinal);
    }
}
