using System.Diagnostics;
using Concordia.Hook.Config;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Cleanup;

/// <summary>
/// <c>cleanup worktrees</c>, and the session end's second step: removes the worktrees whose work is merged.
/// A worktree goes only when <see cref="WorktreeRules.SkipReason"/> finds nothing against it. Branches are kept.
/// </summary>
internal static class WorktreeCleanup
{
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The hook has 60 seconds; every <c>gh</c> call is a network round trip.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(40);

    internal sealed record Outcome(string Path, string? Branch, bool Removed, string Detail);

    public static int RunCli(string[] args, string cwd, TextWriter stdout)
    {
        var dryRun = args.Contains("--dry-run");
        var repo = Repo.Find(cwd);
        if (repo is null)
        {
            stdout.WriteLine("Concordia: not inside a git repository.");
            return 0;
        }

        var settings = ConfigLoader.Load(repo.Root)?.Cleanup ?? CleanupSettings.Default;
        if (!settings.Enabled || !settings.Worktrees)
        {
            stdout.WriteLine("Concordia: worktree cleanup is turned off (cleanup.enabled / cleanup.worktrees).");
            return 0;
        }

        var outcomes = Run(repo, [cwd], dryRun, "cli", ProcessTable.Capture, GhPullRequest);
        if (outcomes.Count == 0) stdout.WriteLine("Concordia: no linked worktrees.");
        foreach (var outcome in outcomes) stdout.WriteLine(Describe(outcome, dryRun));
        return 0;
    }

    /// <param name="sessionDirectories">Directories that count as in use: the session's, and the caller's.</param>
    /// <param name="pullRequest">(repository root, branch) to the branch's pull request; null when unknown.</param>
    internal static List<Outcome> Run(
        Repo repo,
        IReadOnlyList<string?> sessionDirectories,
        bool dryRun,
        string sessionId,
        Func<List<ProcessSnapshot>> capture,
        Func<string, string, PullRequestInfo?> pullRequest)
    {
        var outcomes = new List<Outcome>();
        var list = ProcessRunner.Run("git", ["-c", "core.fsmonitor=false", "worktree", "list", "--porcelain"], repo.Root, GitTimeout);
        if (!list.Succeeded) return outcomes;

        // The first entry is the main worktree.
        var entries = WorktreeRules.ParseList(list.StdOut);
        if (entries.Count < 2) return outcomes;

        var processes = capture();
        var clock = Stopwatch.StartNew();
        var removed = false;
        for (var i = 1; i < entries.Count; i++)
        {
            var entry = entries[i];
            var reason = clock.Elapsed > Budget
                ? "out of time (the rest waits for the next run)"
                : WorktreeRules.SkipReason(
                    entry,
                    isMain: false,
                    busy: () => WorktreeRules.BusyReason(entry.Path, sessionDirectories, processes),
                    clean: () => IsClean(entry.Path, repo.Root),
                    pullRequest: () => pullRequest(repo.Root, entry.Branch!));

            if (reason is not null)
            {
                outcomes.Add(new Outcome(entry.Path, entry.Branch, false, reason));
                continue;
            }

            var failure = dryRun ? null : Remove(entry.Path, repo.Root);
            outcomes.Add(failure is null
                ? new Outcome(entry.Path, entry.Branch, true, "merged, nothing new, clean")
                : new Outcome(entry.Path, entry.Branch, false, failure));
            removed |= !dryRun && failure is null;
        }

        if (removed) ProcessRunner.Run("git", ["-c", "core.fsmonitor=false", "worktree", "prune"], repo.Root, GitTimeout);

        foreach (var outcome in outcomes) CleanupCommand.Log(repo, dryRun ? "worktrees-dry-run" : "worktrees", sessionId, Describe(outcome, dryRun));
        return outcomes;
    }

    internal static string Describe(Outcome outcome, bool dryRun)
    {
        var branch = outcome.Branch is null ? "" : $" [{outcome.Branch}]";
        if (outcome.Removed) return $"{(dryRun ? "would remove" : "removed")} worktree {outcome.Path}{branch}: {outcome.Detail} (branch kept)";
        return $"kept worktree {outcome.Path}{branch}: {outcome.Detail}";
    }

    private static bool? IsClean(string path, string root)
    {
        var status = ProcessRunner.Run("git", ["-C", path, "-c", "core.fsmonitor=false", "status", "--porcelain"], root, GitTimeout);
        return status.Succeeded ? status.StdOut.Trim().Length == 0 : null;
    }

    /// <summary>Null when removed, otherwise why not. Without --force: git itself refuses a worktree with anything in it.</summary>
    private static string? Remove(string path, string root)
    {
        // A daemon left running would keep the folder open on Windows.
        ProcessRunner.Run("git", ["-C", path, "-c", "core.fsmonitor=false", "fsmonitor--daemon", "stop"], root, GitTimeout);

        var remove = ProcessRunner.Run("git", ["-c", "core.fsmonitor=false", "worktree", "remove", path], root, GitTimeout);
        if (remove.Succeeded) return null;

        var why = remove.StdErr.Trim().Split('\n')[0].Trim();
        return $"git worktree remove failed: {(why.Length == 0 ? "no message" : why)}";
    }

    /// <summary>The real <c>gh pr view</c>; null when <c>gh</c> is missing, not signed in, or finds no pull request.</summary>
    internal static PullRequestInfo? GhPullRequest(string root, string branch)
    {
        try
        {
            var result = ProcessRunner.Run("gh", ["pr", "view", branch, "--json", "state,headRefOid"], root, GitTimeout);
            return result.Succeeded ? WorktreeRules.ParsePullRequest(result.StdOut) : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}
