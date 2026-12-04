using Concordia.Hook.Cleanup;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Tests;

public class WorktreeRulesTests
{
    private const string Head = "1111111111111111111111111111111111111111";
    private static readonly string Wt = Path.Combine(Path.GetTempPath(), "wt-rules", "feature");

    private static WorktreeEntry Entry(string? branch = "feature", bool locked = false, bool prunable = false, bool bare = false) =>
        new(Wt, Head, branch, bare, locked, prunable);

    private static string? Skip(
        WorktreeEntry? entry = null,
        bool isMain = false,
        string? busy = null,
        bool? clean = true,
        PullRequestInfo? pr = null,
        bool hasPr = true) =>
        WorktreeRules.SkipReason(entry ?? Entry(), isMain, () => busy, () => clean, () => hasPr ? pr ?? new PullRequestInfo("MERGED", Head) : null);

    [Fact]
    public void A_merged_clean_worktree_with_nothing_new_may_go() => Assert.Null(Skip());

    [Fact]
    public void The_head_check_is_case_insensitive_and_exact() =>
        Assert.Null(Skip(pr: new PullRequestInfo("merged", Head.ToUpperInvariant())));

    [Fact]
    public void Every_rule_keeps_the_worktree_with_its_reason()
    {
        Assert.Equal("main worktree", Skip(isMain: true));
        Assert.Contains("locked", Skip(Entry(locked: true)));
        Assert.Contains("directory is gone", Skip(Entry(prunable: true)));
        Assert.Contains("detached", Skip(Entry(branch: null)));
        Assert.Equal("in use", Skip(busy: "in use"));
        Assert.Equal("has uncommitted changes", Skip(clean: false));
        Assert.Equal("could not read git status", Skip(clean: null));
        Assert.Contains("no pull request", Skip(hasPr: false));
        Assert.Contains("open, not merged", Skip(pr: new PullRequestInfo("OPEN", Head)));
        Assert.Contains("closed, not merged", Skip(pr: new PullRequestInfo("CLOSED", Head)));
        Assert.Contains("HEAD differs", Skip(pr: new PullRequestInfo("MERGED", "2222222222222222222222222222222222222222")));
    }

    [Fact]
    public void The_costly_facts_are_read_only_when_the_cheap_ones_pass()
    {
        var read = new List<string>();
        var reason = WorktreeRules.SkipReason(
            Entry(),
            isMain: false,
            () =>
            {
                read.Add("busy");
                return "in use";
            },
            () =>
            {
                read.Add("clean");
                return true;
            },
            () =>
            {
                read.Add("pr");
                return null;
            });

        Assert.Equal("in use", reason);
        Assert.Equal(["busy"], read);
    }

    [Fact]
    public void Parses_the_porcelain_list()
    {
        const string text = "worktree /repo\nHEAD aaa\nbranch refs/heads/main\n\n" +
                            "worktree /repo-wt\nHEAD bbb\nbranch refs/heads/feat/x\nlocked reason\n\n" +
                            "worktree /repo-detached\nHEAD ccc\ndetached\nprunable gitdir file points to non-existent location\n";
        var entries = WorktreeRules.ParseList(text);

        Assert.Equal(3, entries.Count);
        Assert.Equal(new WorktreeEntry("/repo", "aaa", "main", false, false, false), entries[0]);
        Assert.Equal(new WorktreeEntry("/repo-wt", "bbb", "feat/x", false, true, false), entries[1]);
        Assert.Equal(new WorktreeEntry("/repo-detached", "ccc", null, false, false, true), entries[2]);
    }

    [Fact]
    public void Parses_what_gh_prints_and_nothing_else()
    {
        Assert.Equal(new PullRequestInfo("MERGED", "abc"), WorktreeRules.ParsePullRequest("""{"state":"MERGED","headRefOid":"abc"}"""));
        Assert.Null(WorktreeRules.ParsePullRequest("""{"state":"MERGED"}"""));
        Assert.Null(WorktreeRules.ParsePullRequest("not json"));
        Assert.Null(WorktreeRules.ParsePullRequest("[]"));
    }

    [Fact]
    public void Inside_means_the_folder_itself_or_below_never_a_sibling_with_the_same_prefix()
    {
        Assert.True(WorktreeRules.IsInside(Wt, Wt));
        Assert.True(WorktreeRules.IsInside(Wt, Path.Combine(Wt, "src", "a")));
        Assert.True(WorktreeRules.IsInside(Wt, Wt + Path.DirectorySeparatorChar));
        Assert.False(WorktreeRules.IsInside(Wt, Wt + "-2"));
        Assert.False(WorktreeRules.IsInside(Wt, Path.GetDirectoryName(Wt)!));
    }

    private static ProcessSnapshot Process(string name, string commandLine = "", string? cwd = null) =>
        new(10, 1, 1, name, commandLine, [], cwd);

    [Fact]
    public void A_session_or_process_in_the_worktree_keeps_it()
    {
        Assert.Contains("this session", WorktreeRules.BusyReason(Wt, [Path.Combine(Wt, "src")], []));
        Assert.Contains("node (10)", WorktreeRules.BusyReason(Wt, [null], [Process("node", cwd: Wt)]));
        Assert.Contains("command line", WorktreeRules.BusyReason(Wt, [], [Process("code", $"code {Wt}")]));
        Assert.Null(WorktreeRules.BusyReason(Wt, [Path.GetTempPath()], [Process("node", "node app.js", Path.GetTempPath())]));
    }
}
