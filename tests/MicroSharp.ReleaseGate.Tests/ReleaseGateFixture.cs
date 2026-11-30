using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using MicroSharp.ReleaseGate;

namespace MicroSharp.ReleaseGate.Tests;

public abstract class ReleaseGateFixture : IDisposable
{
    protected const string Commit = "0123456789abcdef0123456789abcdef01234567";
    protected const string Other = "fedcba9876543210fedcba9876543210fedcba98";
    protected const long RunId = 43756866555;

    protected readonly string _root;
    protected readonly string _propsPath;
    protected readonly string _packages;

    public ReleaseGateFixture()
    {
        _root = Directory.CreateTempSubdirectory("microsharp-gate-").FullName;
        _propsPath = Path.Combine(_root, "Directory.Build.props");
        File.WriteAllText(_propsPath, Props());
        _packages = Path.Combine(_root, "packages");
        Directory.CreateDirectory(_packages);
        WritePackage("MicroSharp", "core-dll"u8.ToArray(), "core-symbols"u8.ToArray(), browserAssets: false);
        WritePackage("MicroSharp.Browser", "browser-dll"u8.ToArray(), "browser-symbols"u8.ToArray(), browserAssets: true);
        WritePackage("MicroSharp.Native", "native-dll"u8.ToArray(), "native-symbols"u8.ToArray(), browserAssets: false);
        WritePackage("MicroSharp.Processing", "processing-dll"u8.ToArray(), "processing-symbols"u8.ToArray(), browserAssets: false);
        WritePackage("MicroSharp.Browser.Playback", "playback-dll"u8.ToArray(), "playback-symbols"u8.ToArray(), browserAssets: false);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    internal static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MicroSharp.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("repository root was not found");
    }

    protected JsonObject Manifest(long runId = RunId, string commit = Commit)
    {
        return ReleaseManifest.WriteManifest(_packages, _propsPath, commit, runId, Path.Combine(_root, "release-manifest.json"));
    }

    protected IReadOnlyList<string> CheckCase(
        JsonObject runs,
        JsonObject jobs,
        JsonObject manifest,
        string tag = "v0.1.0",
        string commit = Commit,
        bool addTotal = true)
    {
        if (addTotal && runs["total_count"] is null && runs["workflow_runs"] is JsonArray listed)
        {
            runs["total_count"] = listed.Count;
        }

        return ReleaseGate.Check(tag, commit, _propsPath, runs, jobs, manifest, _packages);
    }

    protected static JsonObject Runs(params JsonObject[] items)
    {
        var array = new JsonArray();
        foreach (var item in items)
        {
            array.Add(item);
        }

        return new JsonObject
        {
            ["workflow_runs"] = array,
            ["total_count"] = array.Count,
        };
    }

    protected static JsonObject Run(
        long runId,
        string commit = Commit,
        string? createdAt = null,
        string? eventName = null,
        string? headBranch = null,
        string? path = null,
        string? conclusion = null)
    {
        return new JsonObject
        {
            ["id"] = runId,
            ["head_sha"] = commit,
            ["event"] = eventName ?? "push",
            ["head_branch"] = headBranch ?? "main",
            ["path"] = path ?? ReleaseCiQualification.WorkflowPath,
            ["status"] = "completed",
            ["conclusion"] = conclusion ?? "success",
            ["created_at"] = createdAt ?? $"2026-11-15T20:18:{runId % 60:00}Z",
        };
    }

    protected static JsonObject Jobs(
        long runId = RunId,
        string? net11 = "success",
        string? nativeLinux = "success",
        string? nativeWindows = "success",
        bool duplicateNet11 = false)
    {
        var rows = new JsonArray();
        Add(rows, "native-linux", nativeLinux, runId);
        Add(rows, "native-windows", nativeWindows, runId);
        Add(rows, "net11", net11, runId);
        if (duplicateNet11)
        {
            Add(rows, "net11", "success", runId);
        }

        return new JsonObject
        {
            ["jobs"] = rows,
            ["total_count"] = rows.Count,
        };

        static void Add(JsonArray rows, string name, string? conclusion, long runId)
        {
            if (conclusion is null)
            {
                return;
            }

            rows.Add(new JsonObject
            {
                ["name"] = name,
                ["run_id"] = runId,
                ["status"] = "completed",
                ["conclusion"] = conclusion,
            });
        }
    }

    private void WritePackage(string packageId, byte[] dll, byte[] symbols, bool browserAssets)
    {
        var payload = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [$"lib/net11.0/{packageId}.dll"] = dll,
            ["lib/net11.0/_._"] = [],
        };
        if (browserAssets)
        {
            payload["staticwebassets/microsharp-capture.js"] = "capture-js"u8.ToArray();
            payload["staticwebassets/pcm-recorder-processor.js"] = "processor-js"u8.ToArray();
        }

        if (packageId == "MicroSharp.Browser.Playback")
        {
            payload["staticwebassets/microsharp-playback.js"] = "playback-js"u8.ToArray();
            payload["staticwebassets/pcm-playback-processor.js"] = "playback-processor-js"u8.ToArray();
        }

        foreach (var symbolsPackage in new[] { false, true })
        {
            var suffix = symbolsPackage ? ".snupkg" : ".nupkg";
            var path = Path.Combine(_packages, $"{packageId}.0.1.0{suffix}");
            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach (var (name, data) in payload)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(symbolsPackage ? symbols : data);
            }

            if (symbolsPackage)
            {
                using (var stream = archive.CreateEntry("symbol.txt").Open())
                {
                    stream.Write(symbols);
                }

                if (packageId == "MicroSharp.Browser.Playback")
                {
                    using var pdb = archive.CreateEntry("lib/net11.0/MicroSharp.Browser.Playback.pdb").Open();
                    pdb.Write("BSJB"u8);
                    pdb.Write(symbols);
                }
            }
        }
    }

    protected static void WriteCache(string cache, string packageId, string inner, byte[] data)
    {
        var path = Path.Combine(cache, packageId, "0.1.0", inner.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
    }

    protected static string Props(string version = "0.1.0")
    {
        return $"<Project><PropertyGroup><Version>{version}</Version></PropertyGroup></Project>";
    }
}
