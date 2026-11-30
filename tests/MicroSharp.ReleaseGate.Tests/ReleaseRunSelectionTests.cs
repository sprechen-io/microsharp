using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using MicroSharp.ReleaseGate;

namespace MicroSharp.ReleaseGate.Tests;

public sealed class ReleaseRunSelectionTests : ReleaseGateFixture
{
    [Fact]
    public void RefusesAnEmptyRunList()
    {
        var runs = new JsonObject { ["workflow_runs"] = new JsonArray(), ["total_count"] = 0 };
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(runs, Jobs(), Manifest(), addTotal: false));
        Assert.Contains("no successful", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAnIncompleteRunList()
    {
        var runs = new JsonObject { ["workflow_runs"] = new JsonArray(Run(RunId)), ["total_count"] = 2 };
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(runs, Jobs(), Manifest(), addTotal: false));
        Assert.Contains("incomplete", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesSuccessForAnotherCommit()
    {
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId, commit: Other)), Jobs(), Manifest()));
        Assert.Contains("no successful", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAPullRequestRun()
    {
        Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId, eventName: "pull_request")), Jobs(), Manifest()));
    }

    [Fact]
    public void RefusesANonMainBranch()
    {
        Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId, headBranch: "mic-001")), Jobs(), Manifest()));
    }

    [Fact]
    public void RefusesADifferentWorkflow()
    {
        Assert.Throws<ReleaseGateException>(() =>
            CheckCase(Runs(Run(RunId, path: ".github/workflows/nuget-release.yml")), Jobs(), Manifest()));
    }

    [Fact]
    public void RefusesAFailedRun()
    {
        Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId, conclusion: "failure")), Jobs(), Manifest()));
    }

    [Fact]
    public void UsesTheLatestSuccessAndIgnoresALaterFailure()
    {
        var older = Run(100, createdAt: "2026-11-15T20:00:00Z");
        var newerFailure = Run(200, createdAt: "2026-11-15T21:00:00Z", conclusion: "failure");
        var latest = Run(300, createdAt: "2026-11-15T20:30:00Z");
        var manifest = Manifest(runId: 300);
        var paths = CheckCase(Runs(older, newerFailure, latest), Jobs(300), manifest);
        Assert.Equal(10, paths.Count);
    }
}
