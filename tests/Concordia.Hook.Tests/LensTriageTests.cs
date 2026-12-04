using Concordia.Hook.Config;
using Concordia.Hook.Review;

namespace Concordia.Hook.Tests;

public class LensTriageTests
{
    private static readonly Settings DotNet = Settings.From("dotnet", Presets.Load("dotnet")!);

    private static readonly Dictionary<string, List<string>> NoAddedLines = new();

    [Fact]
    public void Small_change_outside_risky_paths_selects_no_lens()
    {
        var result = LensTriage.Evaluate(["src/Api/Formatting/Money.cs"], NoAddedLines, 20, 1, DotNet);

        Assert.Empty(result.Lenses);
        Assert.False(result.EscalateAll);
    }

    [Fact]
    public void Path_rules_select_only_the_matching_lens()
    {
        var result = LensTriage.Evaluate(["src/Api/Auth/TokenService.cs"], NoAddedLines, 30, 1, DotNet);

        Assert.Contains(result.Lenses, l => l.Lens == "security");
        Assert.DoesNotContain(result.Lenses, l => l.Lens == "performance");
    }

    [Fact]
    public void Signal_in_added_lines_selects_the_lens()
    {
        var added = new Dictionary<string, List<string>>
        {
            ["src/Api/Reports/Export.cs"] = ["var rows = db.Orders.FromSqlRaw(\"select * from orders where id = \" + id);"],
        };

        var result = LensTriage.Evaluate(["src/Api/Reports/Export.cs"], added, 10, 1, DotNet);

        var security = Assert.Single(result.Lenses, l => l.Lens == "security");
        Assert.Contains(security.Reasons, r => r.Contains("FromSqlRaw"));
    }

    [Fact]
    public void Large_change_escalates_to_every_lens()
    {
        var result = LensTriage.Evaluate(["src/Api/Formatting/Money.cs"], NoAddedLines, 900, 1, DotNet);

        Assert.True(result.EscalateAll);
        Assert.Equal(DotNet.Lenses.Count, result.Lenses.Count);
    }

    [Fact]
    public void Many_projects_escalate_to_every_lens()
    {
        var result = LensTriage.Evaluate(["a/A.cs"], NoAddedLines, 10, 5, DotNet);

        Assert.True(result.EscalateAll);
        Assert.Contains(result.EscalationReasons, r => r.Contains("5 projects"));
    }

    [Fact]
    public void Small_change_with_no_lens_needs_no_reviewer()
    {
        var result = LensTriage.Evaluate(["src/Api/Formatting/Money.cs"], NoAddedLines, 20, 1, DotNet);

        Assert.Equal("none", result.Reviewer);
    }

    [Theory]
    [InlineData("src/Api/Auth/TokenService.cs")]
    [InlineData("src/Api/Domain/Rules.cs")]
    [InlineData("src/Api/Endpoints/Orders.cs")]
    [InlineData("src/Api/Data/OrderRepository.cs")]
    public void A_risk_lens_always_keeps_the_full_reviewer_even_on_a_tiny_change(string file)
    {
        var result = LensTriage.Evaluate([file], NoAddedLines, 3, 1, DotNet);

        Assert.NotEmpty(result.Lenses);
        Assert.Equal("full", result.Reviewer);
    }

    [Fact]
    public void A_signal_in_added_lines_keeps_the_full_reviewer()
    {
        var added = new Dictionary<string, List<string>> { ["src/Api/Formatting/Money.cs"] = ["var x = task.Result;"] };

        var result = LensTriage.Evaluate(["src/Api/Formatting/Money.cs"], added, 5, 1, DotNet);

        Assert.Equal("full", result.Reviewer);
    }

    [Theory]
    [InlineData(60, 1, "none")]
    [InlineData(61, 1, "full")]
    [InlineData(10, 2, "full")]
    public void The_reviewer_is_skipped_only_for_a_small_change_in_one_project(int lines, int projects, string expected)
    {
        var result = LensTriage.Evaluate(["src/Api/Formatting/Money.cs"], NoAddedLines, lines, projects, DotNet);

        Assert.Equal(expected, result.Reviewer);
    }

    [Fact]
    public void An_escalated_change_keeps_the_full_reviewer()
    {
        var result = LensTriage.Evaluate(["src/Api/Formatting/Money.cs"], NoAddedLines, 900, 1, DotNet);

        Assert.Equal("full", result.Reviewer);
    }
}
