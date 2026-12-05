using System.Diagnostics;
using Concordia.Hook.Cleanup;
using Concordia.Hook.Commands;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Tests;

public class CleanupCommandTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("concordia cleanup ").FullName;
    private readonly string _session = $"t-{Guid.NewGuid():N}";

    public void Dispose()
    {
        // The reminder's folder exists only once some test has written a reminder; test order varies.
        var reminder = CleanupCommand.ReminderPath(_session);
        if (File.Exists(reminder)) File.Delete(reminder);
        Directory.Delete(_dir, recursive: true);
    }

    private static BackgroundTask Running(string id) => new() { Id = id, Status = "running", Description = $"task {id}" };

    [Fact]
    public void The_reminder_lives_in_the_users_folder_not_in_the_shared_temp_folder()
    {
        var reminder = Path.GetFullPath(CleanupCommand.ReminderPath(_session));

        Assert.False(reminder.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith(Path.GetFullPath(UserFolder.Path), reminder, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void With_background_tasks_running_it_kills_nothing_and_reminds_once_per_distinct_set()
    {
        var captured = 0;
        List<ProcessSnapshot> Capture()
        {
            captured++;
            return [];
        }

        string Stop(params BackgroundTask[] tasks)
        {
            var stdout = new StringWriter();
            CleanupCommand.Run(false, new HookInput { SessionId = _session, Cwd = _dir, BackgroundTasks = [.. tasks] }, stdout, null, Capture);
            return stdout.ToString();
        }

        Assert.Contains("1 background task(s) still running (task a)", Stop(Running("a")));
        Assert.Equal("", Stop(Running("a")));
        Assert.Contains("2 background task(s)", Stop(Running("b"), Running("a")));
        Assert.Equal("", Stop(Running("a"), Running("b")));
        Assert.Equal(0, captured);

        Assert.Equal("", Stop(new BackgroundTask { Id = "a", Status = "completed" }));
        Assert.Equal(1, captured);
    }

    [Fact]
    public void Turned_off_in_concordia_json_it_does_nothing()
    {
        Directory.CreateDirectory(Path.Combine(_dir, ".git"));
        File.WriteAllText(Path.Combine(_dir, "concordia.json"), """{ "stack": "custom", "cleanup": { "enabled": false } }""");
        var captured = false;

        CleanupCommand.Run(false, new HookInput { SessionId = _session, Cwd = _dir }, new StringWriter(), null, () =>
        {
            captured = true;
            return [];
        });

        Assert.False(captured);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a'; rm -rf ~; '")]
    public void A_missing_or_unsafe_session_id_does_nothing(string? session)
    {
        var captured = false;

        CleanupCommand.Run(true, new HookInput { SessionId = session, Cwd = _dir }, new StringWriter(), null, () =>
        {
            captured = true;
            return [];
        });

        Assert.False(captured);
        Assert.Equal("", SessionStartCommand.TrackSession(session, Path.Combine(_dir, "env.sh"), windows: true));
        Assert.False(File.Exists(Path.Combine(_dir, "env.sh")));
    }

    [Fact]
    public void Session_start_marks_the_bash_tool_through_the_env_file_and_gives_powershell_its_prefix()
    {
        var envFile = Path.Combine(_dir, "sessionstart-hook-0.sh");

        var note = SessionStartCommand.TrackSession(_session, envFile, windows: true);

        Assert.Equal($"export CONCORDIA_SESSION='{_session}'\n", File.ReadAllText(envFile));
        Assert.Contains($"$env:CONCORDIA_SESSION='{_session}';", note);
        Assert.Equal("", SessionStartCommand.TrackSession(_session, envFile, windows: false));
    }
}

/// <summary>Real processes: orphans marked with a fresh session id, killed or kept by the real process table.</summary>
public class CleanupIntegrationTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("concordia cleanup it ").FullName;
    private readonly string _session = $"it-{Guid.NewGuid():N}";

    public void Dispose()
    {
        // Whatever the test left, by the same marker and nothing else.
        foreach (var process in ProcessTable.Capture().Where(p => CleanupPlan.IsMarked(p, _session)))
        {
            try
            {
                using var p = Process.GetProcessById(process.Pid);
                p.Kill();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }

        // The reminder's folder exists only once some test has written a reminder; test order varies.
        var reminder = CleanupCommand.ReminderPath(_session);
        if (File.Exists(reminder)) File.Delete(reminder);
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Stop_kills_an_orphan_the_session_left_and_spares_a_kept_one()
    {
        // The victim and the kept process differ only in an argument the keep pattern names.
        var (victimArgument, keptArgument, keep) = OperatingSystem.IsWindows()
            ? ("127.0.0.1", "127.0.0.2", "*127.0.0.2*")
            : ("118", "119", "*sleep 119*");
        Directory.CreateDirectory(Path.Combine(_dir, ".git"));
        File.WriteAllText(Path.Combine(_dir, "concordia.json"), $$"""{ "stack": "custom", "cleanup": { "keep": ["{{keep}}"] } }""");

        // A shell starts both and exits at once: they are orphans, as a shell Claude Code killed leaves them.
        var info = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", $"/d /c start \"\" /b ping -n 120 {victimArgument} >nul & start \"\" /b ping -n 120 {keptArgument} >nul")
            : new ProcessStartInfo("/bin/sh", ["-c", $"sleep {victimArgument} >/dev/null 2>&1 & sleep {keptArgument} >/dev/null 2>&1 &"]);
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.Environment[CleanupPlan.Marker] = _session;
        using (var shell = Process.Start(info)!)
        {
            Assert.True(shell.WaitForExit(10_000));
        }

        // Windows also gives the shell a console host, marked like it: only the two named ones are looked for.
        List<ProcessSnapshot>? Started()
        {
            var found = Marked().Where(p => p.CommandLine.Contains(victimArgument, StringComparison.Ordinal) || p.CommandLine.Contains(keptArgument, StringComparison.Ordinal)).ToList();
            return found.Count == 2 ? found : null;
        }

        var orphans = WaitFor(Started);
        var victim = Assert.Single(orphans, p => p.CommandLine.Contains(victimArgument, StringComparison.Ordinal));
        var kept = Assert.Single(orphans, p => p.CommandLine.Contains(keptArgument, StringComparison.Ordinal));

        var stdout = new StringWriter();
        CleanupCommand.Run(false, new HookInput { SessionId = _session, Cwd = _dir, BackgroundTasks = [] }, stdout, Environment.ProcessId, ProcessTable.Capture);

        Assert.Null(ProcessTable.Reread(victim));
        Assert.NotNull(ProcessTable.Reread(kept));
        Assert.Contains($"({victim.Pid})", stdout.ToString());
        Assert.Contains($"kept {kept.Name} ({kept.Pid})", stdout.ToString());
        Assert.Contains($"({victim.Pid})", File.ReadAllText(Path.Combine(_dir, ".git", "concordia", "cleanup.log")));
    }

    [Fact]
    public void Session_end_stops_the_fsmonitor_daemon_the_session_started_and_not_one_it_did_not()
    {
        // The builtin daemon exists on Windows and macOS; only Windows tells which worktree a daemon serves.
        if (!OperatingSystem.IsWindows()) return;

        var ours = Path.Combine(_dir, "ours");
        var theirs = Path.Combine(_dir, "theirs");
        foreach (var repo in new[] { ours, theirs })
        {
            Directory.CreateDirectory(repo);
            Assert.True(Git(repo, null, "init", "-q").Succeeded);
        }

        try
        {
            Assert.True(Git(ours, _session, "fsmonitor--daemon", "start").Succeeded);
            Assert.True(Git(theirs, null, "fsmonitor--daemon", "start").Succeeded);

            CleanupCommand.Run(true, new HookInput { SessionId = _session, Cwd = ours }, new StringWriter(), Environment.ProcessId, ProcessTable.Capture);

            Assert.False(Git(ours, null, "fsmonitor--daemon", "status").Succeeded);
            Assert.True(Git(theirs, null, "fsmonitor--daemon", "status").Succeeded);
            Assert.Contains("stopped the fsmonitor daemon of", File.ReadAllText(Path.Combine(ours, ".git", "concordia", "cleanup.log")));
        }
        finally
        {
            Git(ours, null, "fsmonitor--daemon", "stop");
            Git(theirs, null, "fsmonitor--daemon", "stop");
        }
    }

    private static ProcessResult Git(string repo, string? session, params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = repo, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        if (session is not null) info.Environment[CleanupPlan.Marker] = session;
        else info.Environment.Remove(CleanupPlan.Marker);

        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit(30_000);
        return new ProcessResult(process.ExitCode, stdout.Result, stderr.Result, false, TimeSpan.Zero);
    }

    private List<ProcessSnapshot> Marked() => ProcessTable.Capture().Where(p => CleanupPlan.IsMarked(p, _session)).ToList();

    private static T WaitFor<T>(Func<T?> probe) where T : class
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            if (probe() is { } value) return value;
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The orphans never showed up in the process table.");
            Thread.Sleep(100);
        }
    }
}
