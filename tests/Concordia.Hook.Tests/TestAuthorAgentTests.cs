namespace Concordia.Hook.Tests;

/// <summary>The test-author agent definition keeps its contract and its cost rules (see benchmark/results/test-author-leve-2026-12-03).</summary>
public class TestAuthorAgentTests
{
    private static string Read(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Concordia.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir.FullName, relative));
    }

    [Fact]
    public void Runs_on_sonnet_and_has_no_way_to_change_production_code_by_contract()
    {
        var text = Read("plugins/concordia/agents/test-author.md");
        Assert.Contains("model: sonnet", text);
        Assert.Contains("Never change production code", text);
    }

    [Fact]
    public void Reads_the_named_files_and_runs_only_the_new_tests_once()
    {
        var text = Read("plugins/concordia/agents/test-author.md");
        Assert.Contains("Do not explore", text);
        Assert.Contains("only the new tests", text);
        Assert.Contains("Stop after the second run", text);
    }

    [Fact]
    public void Feature_skill_brief_names_criteria_paths_and_the_pattern_file()
    {
        var text = Read("plugins/concordia/skills/feature/SKILL.md");
        Assert.Contains("one existing test file as the", text);
        Assert.Contains("name of the new test file", text);
    }
}
