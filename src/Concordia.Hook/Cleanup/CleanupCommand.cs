using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Concordia.Hook.Config;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Cleanup;

/// <summary>
/// <c>cleanup stop</c> and <c>cleanup end</c>: stop the processes this session started and left running.
/// Claude Code does not guarantee that a shell's children end with it; orphans pile up across sessions.
/// </summary>
internal static partial class CleanupCommand
{
    private const int MaxListed = 8;
    private const long MaxLogBytes = 256 * 1024;

    public static int Run(string[] args, HookInput input, TextWriter stdout) =>
        Run(args.Length > 0 && args[0] == "end", input, stdout, ClaudePid(), ProcessTable.Capture, WorktreeCleanup.GhPullRequest);

    /// <param name="sessionEnd">SessionEnd: also stop this repository's fsmonitor daemons, whatever is running.</param>
    /// <param name="anchorPid">Claude Code's process: whatever still descends from it is Claude Code's to manage.</param>
    /// <param name="capture">Reads the process table (a seam for tests).</param>
    /// <param name="pullRequest">Asks <c>gh</c> for a branch's pull request (a seam for tests); null skips the worktree removal.</param>
    internal static int Run(
        bool sessionEnd,
        HookInput input,
        TextWriter stdout,
        int? anchorPid,
        Func<List<ProcessSnapshot>> capture,
        Func<string, string, PullRequestInfo?>? pullRequest = null)
    {
        var sessionId = input.SessionId;
        if (string.IsNullOrEmpty(sessionId) || !SafeSessionId().IsMatch(sessionId)) return 0;

        var repo = Repo.Find(input.WorkingDirectory);
        var settings = LoadSettings(repo);
        if (!settings.Enabled) return 0;

        var reminderFile = ReminderPath(sessionId);
        if (!sessionEnd)
        {
            var running = (input.BackgroundTasks ?? []).Where(t => string.Equals(t.Status, "running", StringComparison.OrdinalIgnoreCase)).ToList();
            if (running.Count > 0)
            {
                Remind(running, reminderFile, stdout);
                return 0;
            }
        }

        TryDelete(reminderFile);

        var anchors = anchorPid is { } pid ? new HashSet<int> { pid } : new HashSet<int>();
        var plan = CleanupPlan.Build(capture(), sessionId, anchors, Environment.ProcessId, new KeepList(settings.Keep));

        var killed = new List<ProcessSnapshot>();
        foreach (var process in plan.Kill)
        {
            if (Kill(process)) killed.Add(process);
        }

        var stoppedDaemons = sessionEnd && plan.Fsmonitor.Count > 0 && repo is not null ? StopFsmonitorDaemons(repo, plan.Fsmonitor) : [];

        // At the session's end, the daemons still left are other repositories' (or a removed worktree's).
        var daemonsLeft = sessionEnd ? Math.Max(0, plan.Fsmonitor.Count - stoppedDaemons.Count) : plan.Fsmonitor.Count;
        if (sessionEnd && settings.Worktrees && repo is not null && pullRequest is not null)
        {
            WorktreeCleanup.Run(repo, [input.WorkingDirectory], dryRun: false, sessionId, capture, pullRequest);
        }

        var message = Describe(killed, plan.Kept, stoppedDaemons, daemonsLeft, sessionEnd);
        if (message is null) return 0;

        Log(repo, sessionEnd ? "end" : "stop", sessionId, message);
        if (!sessionEnd)
        {
            stdout.WriteLine(JsonSerializer.Serialize(new HookOutput { SystemMessage = message }, ConcordiaJson.Default.HookOutput));
        }

        return 0;
    }

    /// <summary>Claude Code passes its own process id to hooks.</summary>
    private static int? ClaudePid() =>
        int.TryParse(Environment.GetEnvironmentVariable("CLAUDE_PID"), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && pid > 1 ? pid : null;

    private static CleanupSettings LoadSettings(Repo? repo)
    {
        if (repo is null) return CleanupSettings.Default;
        try
        {
            return ConfigLoader.Load(repo.Root)?.Cleanup ?? CleanupSettings.Default;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // The gate reports an invalid file; the cleanup goes on with its defaults.
            return CleanupSettings.Default;
        }
    }

    /// <summary>Once per distinct set of running tasks: the same set at the next stop says nothing.</summary>
    private static void Remind(List<BackgroundTask> running, string reminderFile, TextWriter stdout)
    {
        var key = string.Join(',', running.Select(t => t.Id ?? t.Command ?? "?").Order(StringComparer.Ordinal));
        try
        {
            if (File.Exists(reminderFile) && File.ReadAllText(reminderFile) == key) return;
            Directory.CreateDirectory(Path.GetDirectoryName(reminderFile)!);
            File.WriteAllText(reminderFile, key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the file the reminder may repeat; that is all.
        }

        var names = string.Join(", ", running.Take(MaxListed).Select(t => t.Description ?? t.Command ?? t.Id ?? "?"));
        var more = running.Count > MaxListed ? $" and {running.Count - MaxListed} more" : "";
        stdout.WriteLine(JsonSerializer.Serialize(new HookOutput
        {
            SystemMessage =
                $"Concordia: {running.Count} background task(s) still running ({names}{more}). " +
                "The processes this session left behind are stopped only when none is running, so stop the tasks you no longer need.",
        }, ConcordiaJson.Default.HookOutput));
    }

    private static bool Kill(ProcessSnapshot snapshot)
    {
        // The id may belong to another process by now: kill only the one that was read.
        if (ProcessTable.Reread(snapshot) is null) return false;
        try
        {
            using var process = Process.GetProcessById(snapshot.Pid);
            process.Kill(entireProcessTree: false);
            process.WaitForExit(2000);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Stops, through git, the daemons of this repository's worktrees that this session started. Git ends them
    /// cleanly. Only Windows says which daemon serves which worktree (<see cref="FsmonitorPipe"/>), so elsewhere
    /// none is stopped: stopping a worktree's daemon blind could end one the session did not start.
    /// </summary>
    private static List<string> StopFsmonitorDaemons(Repo repo, IReadOnlyList<ProcessSnapshot> daemons)
    {
        if (!OperatingSystem.IsWindows()) return [];

        var timeout = TimeSpan.FromSeconds(15);
        var list = ProcessRunner.Run("git", ["-c", "core.fsmonitor=false", "worktree", "list", "--porcelain"], repo.Root, timeout);
        if (!list.Succeeded) return [];

        var tracked = daemons.Select(d => d.Pid).ToHashSet();
        var stopped = new List<string>();
        foreach (var line in list.StdOut.Split('\n'))
        {
            if (!line.StartsWith("worktree ", StringComparison.Ordinal)) continue;
            var path = line["worktree ".Length..].Trim();
            if (!Directory.Exists(path)) continue;

            var gitDir = ProcessRunner.Run("git", ["-C", path, "rev-parse", "--absolute-git-dir"], repo.Root, timeout);
            if (!gitDir.Succeeded || FsmonitorPipe.ServerPid(gitDir.StdOut.Trim()) is not { } pid || !tracked.Contains(pid)) continue;

            var stop = ProcessRunner.Run("git", ["-C", path, "-c", "core.fsmonitor=false", "fsmonitor--daemon", "stop"], repo.Root, timeout);
            if (stop.Succeeded) stopped.Add(path);
        }

        return stopped;
    }

    internal static string? Describe(
        IReadOnlyList<ProcessSnapshot> killed,
        IReadOnlyList<ProcessSnapshot> kept,
        IReadOnlyList<string> stoppedDaemons,
        int daemonsLeft,
        bool sessionEnd)
    {
        var parts = new List<string>();
        if (killed.Count > 0) parts.Add($"stopped {killed.Count} process(es) this session left running: {List(killed)}");
        if (stoppedDaemons.Count > 0) parts.Add($"stopped the fsmonitor daemon of {string.Join(", ", stoppedDaemons)}");
        if (sessionEnd && daemonsLeft > 0) parts.Add($"left {daemonsLeft} fsmonitor daemon(s) not served by this repository's worktrees");
        if (parts.Count == 0) return null;

        // Kept processes and daemons waiting for the end are only worth a word next to something that was stopped.
        if (kept.Count > 0) parts.Add($"kept {List(kept)} (cleanup.keep)");
        if (!sessionEnd && daemonsLeft > 0) parts.Add($"left {daemonsLeft} fsmonitor daemon(s) for the session's end");
        return $"Concordia: {string.Join("; ", parts)}.";
    }

    private static string List(IReadOnlyList<ProcessSnapshot> processes)
    {
        var listed = string.Join(", ", processes.Take(MaxListed).Select(p => $"{p.Name} ({p.Pid.ToString(CultureInfo.InvariantCulture)})"));
        return processes.Count > MaxListed ? $"{listed} and {processes.Count - MaxListed} more" : listed;
    }

    /// <summary>SessionEnd output reaches nobody, so every cleanup also goes to a log beside the gate's state.</summary>
    internal static void Log(Repo? repo, string hookEvent, string sessionId, string message)
    {
        if (repo is null) return;
        try
        {
            Directory.CreateDirectory(repo.StateDir);
            var path = Path.Combine(repo.StateDir, "cleanup.log");
            if (File.Exists(path) && new FileInfo(path).Length > MaxLogBytes) File.Delete(path);
            File.AppendAllText(path, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} {hookEvent} {sessionId} {message}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The log is a convenience.
        }
    }

    /// <summary>
    /// In the user's own folder, not the temp folder: on Linux and macOS /tmp is shared, and another user could plant the
    /// folder or a link with this name and have the hook write or delete a file of theirs.
    /// </summary>
    internal static string ReminderPath(string sessionId) => Path.Combine(UserFolder.Path, "cleanup", $"reminder-{sessionId}.txt");

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Stale reminder state only repeats a reminder.
        }
    }

    /// <summary>The id goes into a file name and into a shell line, so only plain ids are accepted.</summary>
    [GeneratedRegex("^[A-Za-z0-9_-]{1,128}$")]
    internal static partial Regex SafeSessionId();
}
