using Concordia.Hook.Commands;

namespace Concordia.Hook.Tests;

/// <summary>PreToolUse on Agent/Task: a brief to a Concordia subagent is capped in words.</summary>
public class SubagentBriefTests
{
    private static string Words(int count) => string.Join(' ', Enumerable.Repeat("word", count));

    private static (int Code, string StdErr) Delegate(string tool, string? type, string? prompt)
    {
        var input = new HookInput
        {
            ToolName = tool,
            Cwd = Path.GetTempPath(),
            ToolInput = new ToolInput { SubagentType = type, Prompt = prompt },
        };
        var stderr = new StringWriter();
        var code = PreToolCommand.Run(input, stderr);
        return (code, stderr.ToString());
    }

    [Theory]
    [InlineData("Agent")]
    [InlineData("Task")]
    public void A_brief_of_exactly_the_limit_is_allowed(string tool)
    {
        Assert.Equal(0, Delegate(tool, "concordia:reviewer", Words(PreToolCommand.MaxSubagentPromptWords)).Code);
    }

    [Theory]
    [InlineData("Agent")]
    [InlineData("Task")]
    public void A_brief_one_word_over_the_limit_is_blocked(string tool)
    {
        var (code, stderr) = Delegate(tool, "concordia:test-author", Words(PreToolCommand.MaxSubagentPromptWords + 1));

        Assert.Equal(PreToolCommand.Block, code);
        Assert.Contains("400", stderr);
    }

    [Fact]
    public void Words_are_split_on_any_whitespace()
    {
        var prompt = string.Join("\n\t ", Enumerable.Repeat("w", PreToolCommand.MaxSubagentPromptWords + 1));

        Assert.Equal(PreToolCommand.Block, Delegate("Agent", "concordia:planner", prompt).Code);
    }

    [Fact]
    public void Another_agent_type_is_not_limited()
    {
        Assert.Equal(0, Delegate("Agent", "general-purpose", Words(1000)).Code);
    }

    [Fact]
    public void A_missing_prompt_or_type_is_allowed()
    {
        Assert.Equal(0, Delegate("Agent", "concordia:reviewer", null).Code);
        Assert.Equal(0, Delegate("Agent", null, Words(1000)).Code);
    }
}
