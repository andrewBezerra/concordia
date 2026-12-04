using Concordia.Hook.Cleanup;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Tests;

/// <summary>Real git in a temporary repository; <c>gh</c> is the seam.</summary>
public class WorktreeCleanupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("concordia worktrees ").FullName;
    private readonly string _main;

    public WorktreeCleanupTests()
    {
        _main = Path.Combine(_root, "main");
        Directory.CreateDirectory(_main);
        Git(_main, "init", "-q", "-b", "main");
        File.WriteAllText(Path.Combine(_main, "a.txt"), "a");
        Git(_main, "add", ".");
        Git(_main, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "first");
    }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, recursive: true);
    }

    private static string Git(string dir, params string[] args)
    {
        var result = ProcessRunner.Run("git", ["-c", "core.fsmonitor=false", .. args], dir, TimeSpan.FromSeconds(30));
        Assert.True(result.Succeeded, $"git {string.Join(' ', args)}: {result.Combined}");
        return result.StdOut.Trim();
    }

    private string AddWorktree(string branch)
    {
        var path = Path.Combine(_root, branch);
        Git(_main, "worktree", "add", "-q", "-b", branch, path);
        return path;
    }

    private static string Commit(string worktree, string name)
    {
        File.WriteAllText(Path.Combine(worktree, name), name);
        Git(worktree, "add", ".");
        Git(worktree, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", name);
        return Git(worktree, "rev-parse", "HEAD");
    }

    private List<WorktreeCleanup.Outcome> Run(Func<string, PullRequestInfo?> gh, bool dryRun = false, params string[] sessionDirs) =>
        WorktreeCleanup.Run(Repo.Find(_main)!, [.. sessionDirs], dryRun, "t", () => [], (_, branch) => gh(branch));

    private string[] Branches() => Git(_main, "branch", "--format=%(refname:short)").Split('\n', StringSplitOptions.TrimEntries);

    [Fact]
    public void Removes_only_the_merged_clean_worktree_and_keeps_every_branch()
    {
        var done = AddWorktree("done");
        var dirty = AddWorktree("dirty");
        var moved = AddWorktree("moved");
        var open = AddWorktree("open");
        var headDone = Commit(done, "d.txt");
        var headDirty = Commit(dirty, "x.txt");
        var headMoved = Commit(moved, "m.txt");
        var headOpen = Commit(open, "o.txt");
        File.WriteAllText(Path.Combine(dirty, "untracked.txt"), "work in progress");
        Commit(moved, "after-merge.txt");

        var outcomes = Run(branch => branch switch
        {
            "done" => new PullRequestInfo("MERGED", headDone),
            "dirty" => new PullRequestInfo("MERGED", headDirty),
            "moved" => new PullRequestInfo("MERGED", headMoved),
            "open" => new PullRequestInfo("OPEN", headOpen),
            _ => null,
        });

        Assert.False(Directory.Exists(done));
        Assert.True(Directory.Exists(dirty));
        Assert.True(Directory.Exists(moved));
        Assert.True(Directory.Exists(open));
        Assert.Equal(["done"], outcomes.Where(o => o.Removed).Select(o => o.Branch));
        Assert.Contains("uncommitted", outcomes.Single(o => o.Branch == "dirty").Detail);
        Assert.Contains("HEAD differs", outcomes.Single(o => o.Branch == "moved").Detail);
        Assert.Contains("not merged", outcomes.Single(o => o.Branch == "open").Detail);
        Assert.Contains("done", Branches());
        Assert.Equal(4, Git(_main, "worktree", "list", "--porcelain").Split('\n').Count(l => l.StartsWith("worktree ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Dry_run_removes_nothing_and_says_what_it_would()
    {
        var done = AddWorktree("done");
        var head = Commit(done, "d.txt");

        var outcomes = Run(_ => new PullRequestInfo("MERGED", head), dryRun: true);

        Assert.True(Directory.Exists(done));
        Assert.True(outcomes.Single().Removed);
        Assert.StartsWith("would remove", WorktreeCleanup.Describe(outcomes.Single(), dryRun: true));
    }

    [Fact]
    public void Without_gh_nothing_is_removed()
    {
        var done = AddWorktree("done");
        Commit(done, "d.txt");

        var outcomes = Run(_ => null);

        Assert.True(Directory.Exists(done));
        Assert.Contains("no pull request", outcomes.Single().Detail);
    }

    [Fact]
    public void The_worktree_the_session_stands_in_is_kept()
    {
        var done = AddWorktree("done");
        var head = Commit(done, "d.txt");

        var outcomes = Run(_ => new PullRequestInfo("MERGED", head), false, Path.Combine(done, "sub"));

        Assert.True(Directory.Exists(done));
        Assert.Contains("this session", outcomes.Single().Detail);
    }

    [Fact]
    public void Every_decision_goes_to_the_log()
    {
        var done = AddWorktree("done");
        var head = Commit(done, "d.txt");
        AddWorktree("other");

        Run(branch => branch == "done" ? new PullRequestInfo("MERGED", head) : null);

        var log = File.ReadAllText(Path.Combine(Repo.Find(_main)!.StateDir, "cleanup.log"));
        Assert.Contains("removed worktree", log);
        Assert.Contains("kept worktree", log);
    }
}
