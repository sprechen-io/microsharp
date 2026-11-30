using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MicroSharp.ReleaseGate;

/// <summary>Qualifies the tagged package cohort for the release workflow.</summary>
public static class ReleaseGate
{
    private static readonly Regex VersionPattern = new(@"^\d+\.\d+\.\d+$", RegexOptions.CultureInvariant);
    private static readonly Regex ShaPattern = new(@"^[0-9a-f]{40}$", RegexOptions.CultureInvariant);

    public static IReadOnlyList<string> Check(
        string tag,
        string commit,
        string propsPath,
        JsonObject runsDocument,
        JsonObject jobsDocument,
        JsonObject manifest,
        string packageDir)
    {
        RequireCommit(commit);
        var version = ReadVersion(propsPath);
        RequireTag(tag, version);
        var runId = ReleaseCiQualification.SelectRun(runsDocument, commit);
        ReleaseCiQualification.RequireQualificationJobs(jobsDocument, runId);
        return ReleaseManifest.Verify(manifest, packageDir, version, commit, runId);
    }

    public static string ReadVersion(string propsPath)
    {
        var text = File.ReadAllText(propsPath);
        var match = Regex.Match(text, @"<Version>([^<]+)</Version>", RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            throw new ReleaseGateException($"{propsPath} has no Version");
        }

        var version = match.Groups[1].Value.Trim();
        if (!VersionPattern.IsMatch(version))
        {
            throw new ReleaseGateException($"package version {version} is not a three-part numeric version");
        }

        return version;
    }

    private static void RequireTag(string tag, string version)
    {
        if (!string.Equals(tag, "v" + version, StringComparison.Ordinal))
        {
            throw new ReleaseGateException($"tag {tag} does not match package version {version}");
        }
    }

    internal static void RequireCommit(string commit)
    {
        if (!ShaPattern.IsMatch(commit))
        {
            throw new ReleaseGateException($"commit {commit} is not a full SHA");
        }
    }
}
