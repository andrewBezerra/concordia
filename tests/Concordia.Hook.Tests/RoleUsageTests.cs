using System.Text.Json;

namespace Concordia.Hook.Tests;

/// <summary>
/// The benchmark runner's per-role accounting (benchmark/runner/RoleUsage.cs, compiled into this project).
/// The fixture is a trimmed recording of a real headless run: a main session that delegated one file read
/// to a general-purpose subagent.
/// </summary>
public class RoleUsageTests
{
    private const string SessionId = "378b39a1-6c68-42db-995c-e5c6c0e85e75";

    private static string Fixture(params string[] parts) =>
        Path.Combine([AppContext.BaseDirectory, "Fixtures", "roles", .. parts]);

    private static IReadOnlyList<ModelUsage> ModelUsageOfFixture()
    {
        var result = RoleBreakdown.ResultLine(File.ReadAllLines(Fixture("stream.jsonl")))!;
        using var doc = JsonDocument.Parse(result);
        return doc.RootElement.GetProperty("modelUsage").EnumerateObject()
            .Select(m => new ModelUsage(m.Name, m.Value.GetProperty("inputTokens").GetInt64(), m.Value.GetProperty("outputTokens").GetInt64(),
                m.Value.GetProperty("cacheReadInputTokens").GetInt64(), m.Value.GetProperty("cacheCreationInputTokens").GetInt64(), m.Value.GetProperty("costUSD").GetDouble()))
            .ToList();
    }

    private static RoleReport Report() =>
        RoleBreakdown.Build(RoleBreakdown.ReadTranscripts(Fixture("config"), SessionId), ModelUsageOfFixture());

    [Fact]
    public void Finds_the_main_session_and_the_subagent_with_its_type()
    {
        var report = Report();

        Assert.Equal(["main", "general-purpose"], report.Roles.Select(r => r.Role).OrderBy(r => r == "main" ? 0 : 1));
        Assert.All(report.Roles, r => Assert.Equal(1, r.Agents));
    }

    [Fact]
    public void Takes_the_last_usage_of_a_message_and_counts_it_once()
    {
        // Each message appears twice in the transcript; the first copy carries a partial output count.
        var report = Report();
        var main = report.Roles.Single(r => r.Role == "main");
        var sub = report.Roles.Single(r => r.Role == "general-purpose");

        Assert.Equal(2, main.Messages);
        Assert.Equal(new Tokens(18, 318, 52460, 9155, 9155), main.Tokens);
        Assert.Equal(2, sub.Messages);
        Assert.Equal(new Tokens(18, 193, 33803, 8834, 0), sub.Tokens);
    }

    [Fact]
    public void Role_sums_match_model_usage()
    {
        var check = Report().Check;

        Assert.Equal(check.ModelUsageTotal, check.RoleTotal);
        Assert.Equal(0, check.MaxGapPercent);
    }

    [Fact]
    public void Reports_a_gap_when_the_roles_do_not_add_up()
    {
        var model = ModelUsageOfFixture()[0];
        var inflated = new[] { model with { OutputTokens = model.OutputTokens * 2 } };

        var check = RoleBreakdown.Build(RoleBreakdown.ReadTranscripts(Fixture("config"), SessionId), inflated).Check;

        Assert.Equal(50, check.MaxGapPercent, 1);
        Assert.True(check.TotalGapPercent > 0);
    }

    [Fact]
    public void Counts_tool_calls_and_result_bytes_per_role()
    {
        var report = Report();
        var main = report.Roles.Single(r => r.Role == "main");
        var sub = report.Roles.Single(r => r.Role == "general-purpose");

        Assert.Equal(1, main.Tools["Agent"].Calls);
        Assert.True(main.Tools["Agent"].ResultBytes > 0);
        Assert.False(main.Tools.ContainsKey("Read"));
        Assert.Equal(1, sub.Tools["Read"].Calls);
        Assert.Equal("1\thello fixture line one\n2\tsecond line\n3\t".Length, sub.Tools["Read"].ResultBytes);
    }

    [Fact]
    public void Allocated_cost_adds_up_to_the_reported_cost()
    {
        var report = Report();

        Assert.Equal(ModelUsageOfFixture().Sum(m => m.CostUsd), report.Roles.Sum(r => r.CostUsd), 10);
        Assert.True(report.Roles.Single(r => r.Role == "main").CostUsd > 0);
    }

    [Fact]
    public void Unknown_session_gives_no_transcripts()
    {
        Assert.Empty(RoleBreakdown.ReadTranscripts(Fixture("config"), "no-such-session"));
        Assert.Empty(RoleBreakdown.ReadTranscripts(Fixture("missing"), SessionId));
    }

    [Fact]
    public void Skips_lines_with_unexpected_field_types()
    {
        var role = new RoleUsage("main");

        RoleBreakdown.ParseInto(role, ["{\"type\":5,\"message\":{}}", "{\"type\":\"assistant\",\"message\":{\"id\":7,\"usage\":{},\"content\":[3]}}"]);

        Assert.Equal(0, role.Tokens.Total);
    }

    [Fact]
    public void Table_does_not_mix_variants()
    {
        string Line(string variant) => RunLine("L01", 100, 100, 1).Replace("{\"task\":\"L01\"", "{\"task\":\"L01\",\"variant\":\"" + variant + "\"");
        var table = RoleTable.Render([Line("concordia"), Line("baseline")]);

        Assert.Contains("## L01, baseline (1 runs", table);
        Assert.Contains("## L01, concordia (1 runs", table);
    }

    [Fact]
    public void Skips_lines_that_are_not_json()
    {
        var role = new RoleUsage("main");

        RoleBreakdown.ParseInto(role, ["not json", "", "{\"type\":\"assistant\"}"]);

        Assert.Equal(0, role.Tokens.Total);
    }

    [Fact]
    public void Stream_helpers_find_the_result_line_and_the_session()
    {
        var lines = File.ReadAllLines(Fixture("stream.jsonl"));

        Assert.Equal(SessionId, RoleBreakdown.SessionId(lines));
        Assert.Contains("\"type\":\"result\"", RoleBreakdown.ResultLine(lines));
        Assert.Null(RoleBreakdown.ResultLine(["{\"type\":\"system\"}"]));
    }


    private static string RunLine(string task, long mainTotal, long reviewerTotal, long readBytes) =>
        "{\"task\":\"" + task + "\",\"costUsd\":1.0,\"tokens\":{\"total\":" + (mainTotal + reviewerTotal) + "},\"roles\":[" +
        "{\"role\":\"main\",\"input\":1,\"output\":2,\"cacheRead\":3,\"cacheWrite\":4,\"total\":" + mainTotal + ",\"costUsdEstimated\":0.6,\"tools\":{\"Read\":{\"calls\":2,\"resultBytes\":" + readBytes + "}}}," +
        "{\"role\":\"concordia:reviewer\",\"input\":1,\"output\":2,\"cacheRead\":3,\"cacheWrite\":4,\"total\":" + reviewerTotal + ",\"costUsdEstimated\":0.4,\"tools\":{}}]," +
        "\"roleCheck\":{\"maxGapPercent\":0.5}}";

    [Fact]
    public void Table_takes_the_median_per_role_and_lists_top_tools()
    {
        var table = RoleTable.Render([RunLine("L01", 100, 100, 2048), RunLine("L01", 300, 100, 2048), RunLine("L01", 200, 100, 2048), ""]);

        Assert.Contains("## L01, ", table);
        Assert.Contains(" (3 runs", table);
        Assert.Contains("| main | 200 |", table);
        Assert.Contains("| concordia:reviewer | 100 |", table);
        Assert.Contains("| concordia:planner | 0 |", table);
        Assert.Contains("- main: Read 2.0 KB (2)", table);
        Assert.Contains("- concordia:reviewer: no tool calls", table);
        Assert.Contains("worst role-sum gap 0.50%", table);
    }

    [Theory]
    [InlineData("main", "main")]
    [InlineData("concordia:planner", "concordia:planner")]
    [InlineData("concordia:test-author", "concordia:test-author")]
    [InlineData("concordia:reviewer", "concordia:reviewer")]
    [InlineData("general-purpose", "other")]
    [InlineData("Explore", "other")]
    public void Table_rows_group_everything_else_as_other(string role, string row) =>
        Assert.Equal(row, RoleBreakdown.TableRole(role));
}
