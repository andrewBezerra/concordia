using System.Text.Json;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Cleanup;

/// <summary>One entry of <c>git worktree list --porcelain</c>.</summary>
internal sealed record WorktreeEntry(string Path, string Head, string? Branch, bool Bare, bool Locked, bool Prunable);

/// <summary>What <c>gh pr view --json state,headRefOid</c> says about a branch's pull request.</summary>
internal sealed record PullRequestInfo(string State, string HeadRefOid);

/// <summary>
/// When a worktree may be removed. Pure: the facts come in, the reason to keep the worktree comes out
/// (null when none is left). <see cref="WorktreeCleanup"/> gathers the facts and acts.
/// </summary>
internal static class WorktreeRules
{
    public static List<WorktreeEntry> ParseList(string porcelain)
    {
        var entries = new List<WorktreeEntry>();
        string? path = null, head = null, branch = null;
        bool bare = false, locked = false, prunable = false;

        void Flush()
        {
            if (path is not null) entries.Add(new WorktreeEntry(path, head ?? "", branch, bare, locked, prunable));
            path = head = branch = null;
            bare = locked = prunable = false;
        }

        foreach (var raw in porcelain.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) Flush();
            else if (line.StartsWith("worktree ", StringComparison.Ordinal))
            {
                Flush();
                path = line["worktree ".Length..];
            }
            else if (line.StartsWith("HEAD ", StringComparison.Ordinal)) head = line["HEAD ".Length..];
            else if (line.StartsWith("branch ", StringComparison.Ordinal))
            {
                const string heads = "refs/heads/";
                var reference = line["branch ".Length..];
                branch = reference.StartsWith(heads, StringComparison.Ordinal) ? reference[heads.Length..] : reference;
            }
            else if (line == "bare") bare = true;
            else if (line == "locked" || line.StartsWith("locked ", StringComparison.Ordinal)) locked = true;
            else if (line == "prunable" || line.StartsWith("prunable ", StringComparison.Ordinal)) prunable = true;
        }

        Flush();
        return entries;
    }

    public static PullRequestInfo? ParsePullRequest(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var state = root.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            var head = root.TryGetProperty("headRefOid", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null;
            return state is null || head is null ? null : new PullRequestInfo(state, head);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Why the worktree stays, or null when it may go. The checks run from the cheap to the costly, and the lazy
    /// facts (<paramref name="busy"/>, <paramref name="clean"/>, <paramref name="pullRequest"/>) are read only if the
    /// ones before them passed.
    /// </summary>
    /// <param name="busy">The reason a session or process is using the worktree, or null.</param>
    /// <param name="clean">True when <c>git status --porcelain</c> is empty; null when it could not be read.</param>
    public static string? SkipReason(
        WorktreeEntry worktree,
        bool isMain,
        Func<string?> busy,
        Func<bool?> clean,
        Func<PullRequestInfo?> pullRequest)
    {
        if (isMain) return "main worktree";
        if (worktree.Bare) return "bare";
        if (worktree.Prunable) return "directory is gone (git worktree prune handles it)";
        if (worktree.Locked) return "locked";
        if (worktree.Branch is null) return "detached HEAD, no branch to ask the pull request about";

        if (busy() is { } reason) return reason;

        var isClean = clean();
        if (isClean is null) return "could not read git status";
        if (!isClean.Value) return "has uncommitted changes";

        if (pullRequest() is not { } pr) return "no pull request found (or gh unavailable)";
        if (!string.Equals(pr.State, "MERGED", StringComparison.OrdinalIgnoreCase)) return $"pull request is {pr.State.ToLowerInvariant()}, not merged";
        if (!string.Equals(pr.HeadRefOid, worktree.Head, StringComparison.OrdinalIgnoreCase)) return "HEAD differs from the merged pull request's head (commits after the merge)";
        return null;
    }

    /// <summary>
    /// A session or process using the worktree: a working directory inside it or, for a process whose working
    /// directory is unknown, its path in the command line.
    /// </summary>
    public static string? BusyReason(string worktreePath, IEnumerable<string?> sessionDirectories, IReadOnlyList<ProcessSnapshot> processes)
    {
        foreach (var directory in sessionDirectories)
        {
            if (directory is not null && IsInside(worktreePath, directory)) return "the current directory of this session is inside it";
        }

        var normalized = Normalize(worktreePath);
        foreach (var process in processes)
        {
            var named = $"{process.Name} ({process.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture)})";
            if (process.Cwd is { } cwd)
            {
                if (IsInside(worktreePath, cwd)) return $"the current directory of {named} is inside it";
            }

            if (process.CommandLine.Contains(normalized, PathComparison) ||
                process.CommandLine.Contains(normalized.Replace(Sep, '/'), PathComparison))
            {
                return $"the command line of {named} mentions it";
            }
        }

        return null;
    }

    /// <summary>True when <paramref name="directory"/> is the worktree or below it.</summary>
    public static bool IsInside(string worktreePath, string directory)
    {
        var root = Normalize(worktreePath);
        var other = Normalize(directory);
        if (other.Length < root.Length || !other.StartsWith(root, PathComparison)) return false;
        return other.Length == root.Length || other[root.Length] == Sep;
    }

    private const char Sep = (char)92;

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Backslashes and no trailing separator, so git's path and a process's compare equal.</summary>
    internal static string Normalize(string path) => path.Replace('/', Sep).TrimEnd(Sep);
}
