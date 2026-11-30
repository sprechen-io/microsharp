using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using MicroSharp.ReleaseGate;

namespace MicroSharp.ReleaseGate.Tests;

public sealed class ReleaseJobQualificationTests : ReleaseGateFixture
{
    [Fact]
    public void RefusesAFailedNet11Job()
    {
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId)), Jobs(net11: "failure"), Manifest()));
        Assert.Contains("net11 did not succeed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAnEmptyJobList()
    {
        var error = Assert.Throws<ReleaseGateException>(() =>
            CheckCase(Runs(Run(RunId)), new JsonObject { ["jobs"] = new JsonArray() }, Manifest()));
        Assert.Contains("empty", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAnIncompleteJobList()
    {
        var document = Jobs();
        document["total_count"] = 2;
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId)), document, Manifest()));
        Assert.Contains("incomplete", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesJobsFromAnotherRun()
    {
        var error = Assert.Throws<ReleaseGateException>(() => CheckCase(Runs(Run(RunId)), Jobs(runId: 1), Manifest()));
        Assert.Contains("different run", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAMissingWindowsJob()
    {
        var error = Assert.Throws<ReleaseGateException>(() =>
            CheckCase(Runs(Run(RunId)), Jobs(nativeWindows: null), Manifest()));
        Assert.Contains("native-windows is missing", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAFailedLinuxJobBesideSuccessfulJobs()
    {
        var error = Assert.Throws<ReleaseGateException>(() =>
            CheckCase(Runs(Run(RunId)), Jobs(nativeLinux: "failure"), Manifest()));
        Assert.Contains("native-linux did not succeed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesOneSuccessfulLegWhenAnotherRequiredJobIsMissing()
    {
        var error = Assert.Throws<ReleaseGateException>(() =>
            CheckCase(Runs(Run(RunId)), Jobs(nativeWindows: null, net11: null), Manifest()));
        Assert.Contains("is missing", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesADuplicatedQualificationJob()
    {
        var error = Assert.Throws<ReleaseGateException>(() =>
            CheckCase(Runs(Run(RunId)), Jobs(duplicateNet11: true), Manifest()));
        Assert.Contains("net11 is duplicated", error.Message, StringComparison.Ordinal);
    }
}
