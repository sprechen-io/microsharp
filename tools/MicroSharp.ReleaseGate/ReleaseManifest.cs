using System.Text.Json;
using System.Text.Json.Nodes;
using static MicroSharp.ReleaseGate.ReleaseJson;

namespace MicroSharp.ReleaseGate;

/// <summary>Creates and validates the manifest that binds release files to a qualified run.</summary>
public static class ReleaseManifest
{
    private static readonly JsonSerializerOptions ManifestOptions = new() { WriteIndented = true };

    public static JsonObject WriteManifest(string packageDir, string propsPath, string commit, long runId, string output)
    {
        ReleaseGate.RequireCommit(commit);
        var version = ReleaseGate.ReadVersion(propsPath);
        var packages = new JsonArray();
        foreach (var record in ReleasePackages.FileRecords(packageDir, version))
        {
            packages.Add(new JsonObject
            {
                ["id"] = record.Id,
                ["file"] = record.File,
                ["sha256"] = record.Sha256,
            });
        }

        var document = new JsonObject
        {
            ["schema"] = 1,
            ["commit"] = commit,
            ["version"] = version,
            ["workflow"] = ReleaseCiQualification.WorkflowPath,
            ["runId"] = runId,
            ["packages"] = packages,
        };
        File.WriteAllText(output, document.ToJsonString(ManifestOptions) + "\n");
        return document;
    }

    internal static IReadOnlyList<string> Verify(
        JsonObject manifest,
        string packageDir,
        string version,
        string commit,
        long runId)
    {
        if (!TryLong(manifest["schema"], out var schema) || schema != 1)
        {
            throw new ReleaseGateException("release manifest schema is not 1");
        }

        if (GetString(manifest, "commit") != commit)
        {
            throw new ReleaseGateException("release manifest commit does not match the tagged commit");
        }

        if (GetString(manifest, "version") != version)
        {
            throw new ReleaseGateException("release manifest version does not match Directory.Build.props");
        }

        if (GetString(manifest, "workflow") != ReleaseCiQualification.WorkflowPath)
        {
            throw new ReleaseGateException("release manifest did not come from ci.yml");
        }

        if (!TryLong(manifest["runId"], out var manifestRun) || manifestRun != runId)
        {
            throw new ReleaseGateException("release manifest run does not match the qualifying CI run");
        }

        var expected = ReleasePackages.FileRecords(packageDir, version).ToDictionary(record => record.File, StringComparer.Ordinal);
        if (manifest["packages"] is not JsonArray listed)
        {
            throw new ReleaseGateException("release manifest has no package list");
        }

        var seen = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var node in listed)
        {
            if (node is not JsonObject record)
            {
                throw new ReleaseGateException("release manifest package list does not match the qualified files");
            }

            var file = GetString(record, "file");
            if (file is null)
            {
                throw new ReleaseGateException("release manifest package list does not match the qualified files");
            }

            seen[file] = record;
        }

        if (seen.Count != expected.Count || seen.Keys.Any(name => !expected.ContainsKey(name)))
        {
            throw new ReleaseGateException("release manifest package list does not match the qualified files");
        }

        foreach (var (name, record) in expected)
        {
            var listedRecord = seen[name];
            if (GetString(listedRecord, "id") != record.Id || GetString(listedRecord, "sha256") != record.Sha256)
            {
                throw new ReleaseGateException($"hash mismatch for {name}");
            }
        }

        var order = new List<string>(ReleasePackages.Ids.Length * 2);
        foreach (var packageId in ReleasePackages.Ids)
        {
            order.Add(Path.Combine(packageDir, $"{packageId}.{version}.nupkg"));
            order.Add(Path.Combine(packageDir, $"{packageId}.{version}.snupkg"));
        }

        return order;
    }

    public static (string PackageDir, string ManifestPath) LocateRelease(string root)
    {
        if (!Directory.Exists(root))
        {
            throw new ReleaseGateException($"{root} is not a directory");
        }

        var manifests = Directory.EnumerateFiles(root, "release-manifest.json", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (manifests.Count != 1)
        {
            throw new ReleaseGateException("expected one release manifest");
        }

        var manifestPath = manifests[0];
        var packageDir = Path.GetDirectoryName(manifestPath) ?? root;
        var packages = Directory.EnumerateFiles(packageDir)
            .Where(path => string.Equals(Path.GetExtension(path), ".nupkg", StringComparison.Ordinal))
            .ToList();
        if (packages.Count == 0)
        {
            throw new ReleaseGateException("release manifest is not beside the packages");
        }

        return (packageDir, manifestPath);
    }

    public static void StageUpload(string packageDir, string manifestPath, string destination)
    {
        var manifest = LoadJson(manifestPath);
        if (manifest["packages"] is not JsonArray packages)
        {
            throw new ReleaseGateException("release manifest has no package list");
        }

        Directory.CreateDirectory(destination);
        foreach (var node in packages)
        {
            if (node is not JsonObject record)
            {
                throw new ReleaseGateException("release manifest has no package list");
            }

            var file = GetString(record, "file");
            if (file is null)
            {
                throw new ReleaseGateException("release manifest package list does not match the qualified files");
            }

            var source = Path.Combine(packageDir, file);
            if (!File.Exists(source))
            {
                throw new ReleaseGateException($"required package file is missing: {file}");
            }

            File.Copy(source, Path.Combine(destination, file), overwrite: true);
        }

        File.Copy(manifestPath, Path.Combine(destination, "release-manifest.json"), overwrite: true);
    }
}
