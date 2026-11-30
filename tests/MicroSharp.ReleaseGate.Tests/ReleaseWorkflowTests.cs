using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using MicroSharp.ReleaseGate;

namespace MicroSharp.ReleaseGate.Tests;

public sealed class ReleaseWorkflowTests : ReleaseGateFixture
{
    [Fact]
    public void CliCheckWritesOnlyAMatchingPushList()
    {
        Manifest();
        var runs = Path.Combine(_root, "runs.json");
        File.WriteAllText(runs, Runs(Run(RunId)).ToJsonString());
        var jobs = Path.Combine(_root, "jobs.json");
        File.WriteAllText(jobs, Jobs().ToJsonString());
        var push = Path.Combine(_root, "push.txt");
        var common = new List<string>
        {
            "check",
            "--commit", Commit,
            "--version-file", _propsPath,
            "--runs", runs,
            "--jobs", jobs,
            "--manifest", Path.Combine(_root, "release-manifest.json"),
            "--packages", _packages,
            "--push-list", push,
        };
        var error = new StringWriter();
        var previous = Console.Error;
        Console.SetError(error);
        try
        {
            var bad = Program.Main([.. common, "--tag", "v0.2.0"]);
            Assert.Equal(1, bad);
            Assert.False(File.Exists(push));
            error.GetStringBuilder().Clear();
            var good = Program.Main([.. common, "--tag", "v0.1.0"]);
            Assert.Equal(0, good);
        }
        finally
        {
            Console.SetError(previous);
        }

        Assert.Equal(10, File.ReadAllLines(push).Length);
    }

    [Fact]
    public void WorkflowChecksHashesBeforeRequestingAToken()
    {
        var root = RepositoryRoot();
        var text = File.ReadAllText(Path.Combine(root, ".github", "workflows", "nuget-release.yml"));
        var ci = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        Assert.DoesNotContain("--skip-duplicate", text, StringComparison.Ordinal);
        Assert.DoesNotContain("dotnet pack", text, StringComparison.Ordinal);
        Assert.DoesNotContain("fb7a1a913e98bec8097babf5755eaba61f609110", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0b31e45affc7cd5d2b07ac830cf99ebb39523245", text, StringComparison.Ordinal);
        Assert.DoesNotContain("54ab7b5df39481153afb1ed60767b196cb33e04a", text, StringComparison.Ordinal);
        Assert.Contains("NuGet/login@v1", text, StringComparison.Ordinal);
        Assert.True(text.IndexOf("Setup .NET", StringComparison.Ordinal) < text.IndexOf("Qualify the tagged commit", StringComparison.Ordinal));
        Assert.True(text.IndexOf("Qualify the tagged commit", StringComparison.Ordinal) < text.IndexOf("NuGet login", StringComparison.Ordinal));
        Assert.Contains("id-token: write", text, StringComparison.Ordinal);
        Assert.Contains("actions: read", text, StringComparison.Ordinal);
        Assert.Contains("verify-cache", text, StringComparison.Ordinal);
        Assert.Contains("https://api.nuget.org/v3/index.json", text, StringComparison.Ordinal);
        Assert.Contains("--no-symbols", text, StringComparison.Ordinal);
        Assert.Contains("microsharp-qualified-packages", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NUGET_API_KEY:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("--skip-duplicate", ci, StringComparison.Ordinal);
        Assert.DoesNotContain("runner.temp", ci, StringComparison.Ordinal);
        Assert.Contains("actions: write", ci, StringComparison.Ordinal);
        Assert.Contains(
            "dotnet test tests/MicroSharp.ReleaseGate.Tests/MicroSharp.ReleaseGate.Tests.csproj --configuration Release",
            ci,
            StringComparison.Ordinal);
        Assert.Contains("microsharp-qualified-packages", ci, StringComparison.Ordinal);
        Assert.Contains("refs/heads/main", ci, StringComparison.Ordinal);
        Assert.Contains("native-linux", ci, StringComparison.Ordinal);
        Assert.Contains("native-windows", ci, StringComparison.Ordinal);
        Assert.Contains("needs: [native-linux, native-windows]", ci, StringComparison.Ordinal);
        Assert.Contains("Category!=VirtualDevice", ci, StringComparison.Ordinal);
        Assert.Contains("MICROSHARP_REQUIRE_VIRTUAL_CAPTURE", ci, StringComparison.Ordinal);
        Assert.Contains("install-openal-soft-windows.ps1", ci, StringComparison.Ordinal);
        Assert.Contains("--job Dry", ci, StringComparison.Ordinal);
        Assert.Contains("NoSuchMeasurement", ci, StringComparison.Ordinal);
        Assert.Contains("microsharp_virtual_capture_stop", ci, StringComparison.Ordinal);
        Assert.Contains(
            "HasCriticalValidationErrors",
            File.ReadAllText(Path.Combine(root, "benchmarks", "MicroSharp.Benchmarks", "BenchmarkRunGate.cs")),
            StringComparison.Ordinal);
        Assert.DoesNotContain("openal32.dll", File.ReadAllText(Path.Combine(root, "src", "MicroSharp.Native", "MicroSharp.Native.csproj")), StringComparison.Ordinal);
        var benchmarks = File.ReadAllText(Path.Combine(root, ".github", "workflows", "benchmarks.yml"));
        Assert.Contains("workflow_dispatch", benchmarks, StringComparison.Ordinal);
        Assert.DoesNotContain("push:", benchmarks, StringComparison.Ordinal);
        Assert.Contains("ubuntu-latest", benchmarks, StringComparison.Ordinal);
        Assert.Contains("windows-latest", benchmarks, StringComparison.Ordinal);
        Assert.Contains("IsPackable>false", File.ReadAllText(Path.Combine(root, "benchmarks", "MicroSharp.Benchmarks", "MicroSharp.Benchmarks.csproj")), StringComparison.Ordinal);
    }
}
