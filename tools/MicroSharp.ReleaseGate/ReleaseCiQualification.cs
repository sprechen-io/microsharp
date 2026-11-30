using System.Text.Json.Nodes;
using static MicroSharp.ReleaseGate.ReleaseJson;

namespace MicroSharp.ReleaseGate;

/// <summary>Selects the qualifying GitHub Actions run and verifies its jobs.</summary>
public static class ReleaseCiQualification
{
    public const string WorkflowPath = ".github/workflows/ci.yml";

    private static readonly string[] RequiredJobs = ["native-linux", "native-windows", "net11"];

    public static long SelectRun(JsonObject runsDocument, string commit)
    {
        return SelectRunRecord(runsDocument, commit).Id;
    }

    private static SelectedRun SelectRunRecord(JsonObject runsDocument, string commit)
    {
        ReleaseGate.RequireCommit(commit);
        if (runsDocument["workflow_runs"] is not JsonArray runs)
        {
            throw new ReleaseGateException("CI run list is missing");
        }

        if (!TryLong(runsDocument["total_count"], out var total) || total != runs.Count)
        {
            throw new ReleaseGateException("CI run list is incomplete");
        }

        var matches = new List<SelectedRun>();
        foreach (var node in runs)
        {
            if (node is not JsonObject run)
            {
                throw new ReleaseGateException("CI run list is missing");
            }

            if (GetString(run, "head_sha") != commit)
            {
                continue;
            }

            if (GetString(run, "event") != "push" || GetString(run, "head_branch") != "main")
            {
                continue;
            }

            if (GetString(run, "path") != WorkflowPath)
            {
                continue;
            }

            if (GetString(run, "status") != "completed" || GetString(run, "conclusion") != "success")
            {
                continue;
            }

            if (!TryLong(run["id"], out var id) || id == 0 || string.IsNullOrEmpty(GetString(run, "created_at")))
            {
                throw new ReleaseGateException("qualifying CI run has no id or timestamp");
            }

            matches.Add(new SelectedRun(id, GetString(run, "created_at")!));
        }

        if (matches.Count == 0)
        {
            throw new ReleaseGateException($"no successful main push of {WorkflowPath} for {commit}");
        }

        return matches.OrderByDescending(match => match.CreatedAt, StringComparer.Ordinal).First();
    }

    internal static void RequireQualificationJobs(JsonObject jobsDocument, long runId)
    {
        if (jobsDocument["jobs"] is not JsonArray jobs || jobs.Count == 0)
        {
            throw new ReleaseGateException("CI job list is empty");
        }

        if (!TryLong(jobsDocument["total_count"], out var total) || total != jobs.Count)
        {
            throw new ReleaseGateException("CI job list is incomplete");
        }

        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var node in jobs)
        {
            if (node is not JsonObject job)
            {
                throw new ReleaseGateException("CI job list is empty");
            }

            if (!TryLong(job["run_id"], out var jobRun) || jobRun != runId)
            {
                throw new ReleaseGateException("CI job list belongs to a different run");
            }

            var name = GetString(job, "name");
            if (string.IsNullOrEmpty(name))
            {
                throw new ReleaseGateException("CI job has no name");
            }

            if (!seen.TryAdd(name, GetString(job, "conclusion") ?? string.Empty))
            {
                throw new ReleaseGateException($"CI job {name} is duplicated");
            }

            if (GetString(job, "status") != "completed" || GetString(job, "conclusion") != "success")
            {
                throw new ReleaseGateException($"CI job {name} did not succeed");
            }
        }

        foreach (var required in RequiredJobs)
        {
            if (!seen.ContainsKey(required))
            {
                throw new ReleaseGateException($"CI job {required} is missing");
            }
        }
    }

    private readonly record struct SelectedRun(long Id, string CreatedAt);
}
