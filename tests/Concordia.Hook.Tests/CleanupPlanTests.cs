using Concordia.Hook.Cleanup;
using Concordia.Hook.Config;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Tests;

public class CleanupPlanTests
{
    private const string Session = "s-1";
    private const int Claude = 100;
    private const int Hook = 101;

    private static readonly KeepList NoKeep = new([]);

    private static ProcessSnapshot P(int pid, int parent, long start, string name = "proc", string command = "", string? session = Session) =>
        new(pid, parent, start, name, command, session is null ? ["PATH=x"] : ["PATH=x", $"CONCORDIA_SESSION={session}"]);

    /// <summary>init (1) → terminal (50) → Claude (100) → hook (101); the hook is unmarked, like the real one.</summary>
    private static List<ProcessSnapshot> Base() =>
    [
        P(1, 0, 0, "init", session: null),
        P(50, 1, 5, "terminal", session: null),
        P(Claude, 50, 10, "claude", session: null),
        P(Hook, Claude, 90, "concordia-hook", session: null),
    ];

    private static CleanupPlan Plan(List<ProcessSnapshot> processes, KeepList? keep = null) =>
        CleanupPlan.Build(processes, Session, new HashSet<int> { Claude }, Hook, keep ?? NoKeep);

    [Fact]
    public void An_orphan_marked_with_the_session_is_killed()
    {
        var processes = Base();
        processes.Add(P(200, 999, 20, "testhost"));

        var plan = Plan(processes);

        Assert.Equal([200], plan.Kill.Select(p => p.Pid));
    }

    [Fact]
    public void A_process_without_the_marker_or_with_another_session_is_never_touched()
    {
        var processes = Base();
        processes.Add(P(200, 999, 20, "dotnet", session: null));
        processes.Add(P(201, 999, 20, "dotnet", session: "s-2"));
        processes.Add(P(202, 999, 20, "dotnet", session: "s-10"));

        var plan = Plan(processes);

        Assert.Empty(plan.Kill);
        Assert.Empty(plan.Kept);
        Assert.Empty(plan.Attached);
    }

    [Fact]
    public void A_process_still_under_Claude_Code_is_attached_and_left_alone()
    {
        var processes = Base();
        processes.Add(P(300, Claude, 30, "bash"));
        processes.Add(P(301, 300, 31, "sleep"));

        var plan = Plan(processes);

        Assert.Empty(plan.Kill);
        Assert.Equal([300, 301], plan.Attached.Select(p => p.Pid).Order());
    }

    [Fact]
    public void A_parent_id_reused_by_a_later_process_does_not_count_as_a_parent()
    {
        // 300 died; its id now belongs to a bash Claude Code started after the orphan.
        var processes = Base();
        processes.Add(P(300, Claude, 80, "bash"));
        processes.Add(P(301, 300, 31, "MSBuild"));

        var plan = Plan(processes);

        Assert.Equal([301], plan.Kill.Select(p => p.Pid));
    }

    [Fact]
    public void An_orphan_moved_under_init_or_a_subreaper_above_Claude_Code_is_not_attached()
    {
        var processes = Base();
        processes.Add(P(400, 1, 40, "tail"));
        processes.Add(P(401, 50, 41, "podman"));

        var plan = Plan(processes);

        Assert.Equal([400, 401], plan.Kill.Select(p => p.Pid).Order());
    }

    [Fact]
    public void The_hooks_own_chain_is_attached_when_Claude_Code_did_not_say_its_pid()
    {
        var processes = Base();
        processes.Add(P(500, Hook, 95, "dotnet"));

        var plan = CleanupPlan.Build(processes, Session, new HashSet<int>(), Hook, NoKeep);

        Assert.Equal([500], plan.Attached.Select(p => p.Pid));
    }

    [Fact]
    public void A_kept_process_and_what_it_started_are_kept()
    {
        var processes = Base();
        processes.Add(P(600, 999, 60, "node", "node C:/app/node_modules/npm/bin/npm-cli.js run dev"));
        processes.Add(P(601, 600, 61, "node", "node vite.js"));
        processes.Add(P(602, 601, 62, "esbuild"));
        processes.Add(P(603, 999, 63, "node", "node server.js"));

        var plan = Plan(processes, new KeepList(CleanupSettings.DefaultKeep));

        Assert.Equal([600, 601, 602], plan.Kept.Select(p => p.Pid).Order());
        Assert.Equal([603], plan.Kill.Select(p => p.Pid));
    }

    [Fact]
    public void Fsmonitor_daemons_are_set_apart_for_git_and_never_killed_by_id()
    {
        var processes = Base();
        processes.Add(P(700, 999, 70, "git", "git fsmonitor--daemon run --detach --ipc-threads=8"));

        var plan = Plan(processes);

        Assert.Empty(plan.Kill);
        Assert.Equal([700], plan.Fsmonitor.Select(p => p.Pid));
    }

    [Fact]
    public void Kills_the_youngest_first()
    {
        var processes = Base();
        processes.Add(P(800, 999, 80, "dotnet"));
        processes.Add(P(801, 800, 81, "testhost"));

        var plan = Plan(processes);

        Assert.Equal([801, 800], plan.Kill.Select(p => p.Pid));
    }

    [Theory]
    [InlineData("C:\\Program Files\\dotnet\\dotnet.exe watch run", true)]
    [InlineData("dotnet run --project src/Api", true)]
    [InlineData("\"C:\\Program Files\\dotnet\\dotnet.exe\" test App.slnx", false)]
    [InlineData("dotnet build -p:RunAnalyzers=false", false)]
    [InlineData("podman compose up -d", true)]
    [InlineData("podman version", false)]
    public void The_default_keep_list_spares_dev_servers_only(string command, bool kept)
    {
        var keep = new KeepList(CleanupSettings.DefaultKeep);

        Assert.Equal(kept, keep.Matches(P(1, 0, 0, "x", command)));
    }

    [Fact]
    public void Keep_patterns_match_the_name_with_or_without_exe_and_ignore_case()
    {
        var keep = new KeepList(["Code", "ssh?"]);

        Assert.True(keep.Matches(P(1, 0, 0, "code.exe")));
        Assert.True(keep.Matches(P(1, 0, 0, "sshd")));
        Assert.False(keep.Matches(P(1, 0, 0, "ssh")));
        Assert.Equal("Code", keep.MatchFor(P(1, 0, 0, "CODE")));
    }

    [Fact]
    public void Cleanup_config_defaults_to_on_with_the_default_keep_list_and_a_repository_list_replaces_it()
    {
        Assert.True(CleanupSettings.From(null).Enabled);
        Assert.Same(CleanupSettings.DefaultKeep, CleanupSettings.From(null).Keep);
        Assert.Same(CleanupSettings.DefaultKeep, CleanupSettings.From(new CleanupOptions { Enabled = true }).Keep);

        var merged = ConfigLoader.Merge(new ConcordiaConfig(), new ConcordiaConfig { Cleanup = new CleanupOptions { Enabled = false, Keep = ["vite"] } });
        var settings = Settings.From("custom", merged).Cleanup;

        Assert.False(settings.Enabled);
        Assert.Equal(["vite"], settings.Keep);
        Assert.Empty(CleanupSettings.From(new CleanupOptions { Keep = [] }).Keep);
    }

    [Fact]
    public void Describe_says_nothing_when_nothing_was_stopped()
    {
        Assert.Null(CleanupCommand.Describe([], [P(1, 0, 0, "node")], [], 1, sessionEnd: false));

        var message = CleanupCommand.Describe([P(9, 0, 0, "testhost")], [P(8, 0, 0, "node")], [], 1, sessionEnd: false);
        Assert.Equal(
            "Concordia: stopped 1 process(es) this session left running: testhost (9); kept node (8) (cleanup.keep); " +
            "left 1 fsmonitor daemon(s) for the session's end.",
            message);
    }

    [Theory]
    [InlineData("D:/DEV/repo/.git/worktrees/wt", @"\\.\pipe\D_\DEV\repo\.git\worktrees\wt\fsmonitor--daemon.ipc")]
    [InlineData("C:/src/app/.git\n", @"\\.\pipe\C_\src\app\.git\fsmonitor--daemon.ipc")]
    public void The_fsmonitor_pipe_name_is_the_git_directory_the_way_git_writes_it(string gitDir, string pipe)
    {
        Assert.Equal(pipe, FsmonitorPipe.PipeName(gitDir));
    }
}
