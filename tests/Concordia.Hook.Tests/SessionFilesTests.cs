using Concordia.Hook.Commands;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Tests;

public class SessionFilesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("concordia files ").FullName;

    public SessionFilesTests() => Directory.CreateDirectory(Path.Combine(_dir, ".git"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void A_concordia_command_saves_the_request_without_the_command_name_and_prints_where()
    {
        var stdout = new StringWriter();

        SessionFilesCommand.PromptSubmit(new HookInput { Cwd = _dir, Prompt = "/concordia:feature Add a cancel endpoint.\nReturn 409 when late." }, stdout);

        var file = SessionFilesCommand.RequestFile(Repo.Find(_dir)!);
        Assert.Equal("Add a cancel endpoint.\nReturn 409 when late.", File.ReadAllText(file));
        Assert.Contains("request.md", stdout.ToString());
    }

    [Theory]
    [InlineData("fix the typo in the readme")]
    [InlineData("/concordia:feature")]
    [InlineData("/other:feature do it")]
    public void Other_prompts_are_not_saved(string prompt)
    {
        var stdout = new StringWriter();

        SessionFilesCommand.PromptSubmit(new HookInput { Cwd = _dir, Prompt = prompt }, stdout);

        Assert.False(File.Exists(SessionFilesCommand.RequestFile(Repo.Find(_dir)!)));
        Assert.Equal("", stdout.ToString());
    }

    [Fact]
    public void Only_a_reviewers_answer_is_saved()
    {
        SessionFilesCommand.SubagentStop(new HookInput { Cwd = _dir, AgentType = "concordia:test-author", LastAssistantMessage = "done" });
        Assert.Empty(SessionFilesCommand.SavedReviews(Repo.Find(_dir)!));

        SessionFilesCommand.SubagentStop(new HookInput { Cwd = _dir, AgentType = "concordia:reviewer", LastAssistantMessage = "{}" });
        Assert.Single(SessionFilesCommand.SavedReviews(Repo.Find(_dir)!));
    }

    [Fact]
    public void A_request_made_outside_a_git_repository_is_saved_in_the_user_folder()
    {
        var outside = Directory.CreateTempSubdirectory("concordia outside ").FullName;
        var user = Directory.CreateTempSubdirectory("concordia user ").FullName;
        try
        {
            var stdout = new StringWriter();

            SessionFilesCommand.PromptSubmit(
                new HookInput { Cwd = outside, SessionId = "s-1", Prompt = "/concordia:feature Add a cancel endpoint." }, stdout, user);

            var saved = Directory.GetFiles(Path.Combine(user, "requests"));
            Assert.Equal("Add a cancel endpoint.", File.ReadAllText(Assert.Single(saved)));
            Assert.Contains(GlobSet.Normalize(saved[0]), stdout.ToString());
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
            Directory.Delete(user, recursive: true);
        }
    }

    [Fact]
    public void A_reviewers_answer_delivered_by_hand_back_is_saved()
    {
        var answer = """{"verdict":"changes_requested","findings":[{"file":"src/A.cs","line":3,"severity":"high","confidence":0.9,"title":"Boom"}]}""";
        var transcript = HandBackTranscript("Review the pack.", answer);

        SessionFilesCommand.SubagentStop(new HookInput { Cwd = _dir, AgentType = "concordia:reviewer", AgentTranscriptPath = transcript });

        Assert.Equal(answer, File.ReadAllText(Assert.Single(SessionFilesCommand.SavedReviews(Repo.Find(_dir)!))));
    }

    [Fact]
    public void A_reviewers_answer_is_saved_next_to_the_pack_of_the_worktree_it_reviewed()
    {
        // The session runs in the main tree; the pack, and review-merge --last, are in a linked worktree.
        var worktreeGitDir = Path.Combine(_dir, ".git", "worktrees", "wt");
        var worktree = Path.Combine(_dir, "..", Path.GetFileName(_dir) + " wt");
        Directory.CreateDirectory(Path.Combine(worktreeGitDir, "concordia"));
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {worktreeGitDir}");
        var pack = Path.Combine(worktreeGitDir, "concordia", "review-pack.md");
        File.WriteAllText(pack, "# pack");
        try
        {
            var answer = """{"verdict":"approve","findings":[{"file":"src/A.cs","line":3,"severity":"low","confidence":0.8,"title":"Nit"}]}""";
            var transcript = HandBackTranscript($"Review \"{GlobSet.Normalize(pack)}\" through the general lens.", answer);

            SessionFilesCommand.SubagentStop(new HookInput { Cwd = _dir, AgentType = "concordia:reviewer", AgentTranscriptPath = transcript });
            var stdout = new StringWriter();

            Assert.Equal(0, ReviewMergeCommand.Run(["--last"], worktree, stdout, new StringWriter()));
            Assert.Contains("Nit", stdout.ToString());
        }
        finally
        {
            Directory.Delete(worktree, recursive: true);
        }
    }

    [Fact]
    public void A_pack_outside_the_sessions_repository_is_not_where_the_answer_goes()
    {
        var foreign = Directory.CreateTempSubdirectory("concordia foreign ").FullName;
        try
        {
            var foreignPack = Path.Combine(foreign, "concordia", "review-pack.md");
            Directory.CreateDirectory(Path.GetDirectoryName(foreignPack)!);
            File.WriteAllText(foreignPack, "# pack");
            var transcript = HandBackTranscript($"Review \"{GlobSet.Normalize(foreignPack)}\".", """{"findings":[]}""");

            SessionFilesCommand.SubagentStop(new HookInput { Cwd = _dir, AgentType = "concordia:reviewer", AgentTranscriptPath = transcript });

            Assert.False(Directory.Exists(Path.Combine(foreign, "concordia", "reviews")));
            Assert.Single(SessionFilesCommand.SavedReviews(Repo.Find(_dir)!));
        }
        finally
        {
            Directory.Delete(foreign, recursive: true);
        }
    }

    /// <summary>A subagent transcript whose last turn hands its report back through the SubagentHandback tool.</summary>
    private string HandBackTranscript(string prompt, string answer)
    {
        var lines = new object[]
        {
            new { type = "user", message = new { role = "user", content = prompt } },
            new { type = "assistant", message = new { role = "assistant", content = new object[] { new { type = "text", text = "Reviewing." } } } },
            new
            {
                type = "assistant",
                message = new { role = "assistant", content = new object[] { new { type = "tool_use", id = "t1", name = "SubagentHandback", input = new { message = answer } } } },
            },
            new
            {
                type = "user",
                message = new { role = "user", content = new object[] { new { type = "tool_result", tool_use_id = "t1", content = "Report delivered to your caller." } } },
            },
        };
        var path = Path.Combine(_dir, $"agent-{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(path, lines.Select(l => System.Text.Json.JsonSerializer.Serialize(l)));
        return path;
    }

    [Fact]
    public void Last_merges_the_saved_answers_until_the_next_review_pack_clears_them()
    {
        var stderr = new StringWriter();
        Assert.Equal(1, ReviewMergeCommand.Run(["--last"], _dir, new StringWriter(), stderr));

        var answer = """{"findings":[{"file":"src/A.cs","line":3,"severity":"high","confidence":0.9,"title":"Boom"}]}""";
        SessionFilesCommand.SubagentStop(new HookInput { Cwd = _dir, AgentType = "concordia:reviewer", LastAssistantMessage = answer });
        var stdout = new StringWriter();

        Assert.Equal(0, ReviewMergeCommand.Run(["--last"], _dir, stdout, new StringWriter()));

        Assert.Contains("1 answer(s)", stdout.ToString());
        Assert.Contains("Boom", stdout.ToString());

        SessionFilesCommand.ClearReviews(Repo.Find(_dir)!);
        Assert.Equal(1, ReviewMergeCommand.Run(["--last"], _dir, new StringWriter(), new StringWriter()));
    }
}
