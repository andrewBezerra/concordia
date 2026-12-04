using System.Text.RegularExpressions;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Cleanup;

/// <summary>What the cleanup does with one session's processes. Pure: it decides, <see cref="CleanupCommand"/> acts.</summary>
internal sealed record CleanupPlan(
    IReadOnlyList<ProcessSnapshot> Kill,
    IReadOnlyList<ProcessSnapshot> Kept,
    IReadOnlyList<ProcessSnapshot> Fsmonitor,
    IReadOnlyList<ProcessSnapshot> Attached)
{
    /// <summary>The variable that marks a process as started by a session; its value is the session id.</summary>
    public const string Marker = "CONCORDIA_SESSION";

    /// <summary>
    /// Sorts the processes marked with <paramref name="sessionId"/>:
    /// <list type="bullet">
    /// <item>attached: still a descendant of Claude Code (<paramref name="anchors"/>) or of this hook. A running tool, a
    /// background task or another hook; Claude Code owns it, so it is left alone.</item>
    /// <item>kept: matches <paramref name="keep"/>, or descends from a process that does.</item>
    /// <item>fsmonitor: a <c>git fsmonitor--daemon</c>; stopped through git, never by id.</item>
    /// <item>kill: everything else, youngest first.</item>
    /// </list>
    /// A process without the marker is never in any list.
    /// </summary>
    public static CleanupPlan Build(
        IReadOnlyList<ProcessSnapshot> processes,
        string sessionId,
        IReadOnlySet<int> anchors,
        int selfPid,
        KeepList keep)
    {
        var byPid = new Dictionary<int, ProcessSnapshot>();
        foreach (var process in processes) byPid.TryAdd(process.Pid, process);

        // The hook's own chain, up to Claude Code. Not beyond: on Linux orphans move under init or a subreaper
        // above Claude Code, and counting those as attached would spare every orphan.
        var selfChain = new HashSet<int> { selfPid };
        if (byPid.TryGetValue(selfPid, out var self))
        {
            foreach (var ancestor in Ancestors(self, byPid))
            {
                if (ancestor.Pid <= 1) break;
                selfChain.Add(ancestor.Pid);
                if (anchors.Contains(ancestor.Pid)) break;
            }
        }

        List<ProcessSnapshot> kill = [], kept = [], fsmonitor = [], attached = [];
        foreach (var process in processes)
        {
            if (!IsMarked(process, sessionId)) continue;

            var chain = Ancestors(process, byPid).Prepend(process).ToList();
            if (chain.Any(p => anchors.Contains(p.Pid) || selfChain.Contains(p.Pid))) attached.Add(process);
            else if (chain.Any(keep.Matches)) kept.Add(process);
            else if (IsFsmonitorDaemon(process)) fsmonitor.Add(process);
            else kill.Add(process);
        }

        kill.Sort((a, b) => b.StartToken.CompareTo(a.StartToken));
        return new CleanupPlan(kill, kept, fsmonitor, attached);
    }

    public static bool IsMarked(ProcessSnapshot process, string sessionId)
    {
        var expected = $"{Marker}={sessionId}";

        // Windows variable names ignore case; the value is compared exactly.
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return process.Environment.Any(entry =>
            entry.Length == expected.Length &&
            entry.StartsWith($"{Marker}=", comparison) &&
            entry.EndsWith(sessionId, StringComparison.Ordinal));
    }

    public static bool IsFsmonitorDaemon(ProcessSnapshot process) =>
        process.CommandLine.Contains("fsmonitor--daemon", StringComparison.Ordinal);

    /// <summary>
    /// Living ancestors, nearest first. A parent that started after its child is a later process that reused a
    /// dead parent's id, so the chain stops there: the child is an orphan.
    /// </summary>
    public static IEnumerable<ProcessSnapshot> Ancestors(ProcessSnapshot process, IReadOnlyDictionary<int, ProcessSnapshot> byPid)
    {
        var seen = new HashSet<int> { process.Pid };
        var current = process;
        while (current.ParentPid > 0 && seen.Add(current.ParentPid) &&
               byPid.TryGetValue(current.ParentPid, out var parent) && parent.StartToken <= current.StartToken)
        {
            yield return parent;
            current = parent;
        }
    }
}

/// <summary>
/// <c>cleanup.keep</c>: patterns with <c>*</c> and <c>?</c>, case-insensitive. A pattern matches a process when it
/// matches its name (with or without <c>.exe</c>) or its whole command line.
/// </summary>
internal sealed class KeepList(IEnumerable<string> patterns)
{
    private readonly List<(string Pattern, Regex Regex)> _patterns = patterns
        .Where(p => !string.IsNullOrWhiteSpace(p))
        .Select(p => (p, new Regex(
            "^" + Regex.Escape(p.Trim()).Replace("\\*", ".*", StringComparison.Ordinal).Replace("\\?", ".", StringComparison.Ordinal) + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)))
        .ToList();

    public bool Matches(ProcessSnapshot process) => MatchFor(process) is not null;

    /// <summary>The first pattern that matches, for the log.</summary>
    public string? MatchFor(ProcessSnapshot process)
    {
        var name = process.Name;
        var bare = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        foreach (var (pattern, regex) in _patterns)
        {
            if (regex.IsMatch(name) || regex.IsMatch(bare) || regex.IsMatch(process.CommandLine)) return pattern;
        }

        return null;
    }
}
