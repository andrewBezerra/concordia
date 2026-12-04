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
