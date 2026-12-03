namespace Concordia.Hook.Tests;

/// <summary>
/// The benchmark runner's per-stage timeline (benchmark/runner/StageUsage.cs, compiled into this project).
/// The fixtures are small hand-made sessions: a Concordia run (planner, edit, review-pack, reviewer, review-merge,
/// a fix, one blocked Stop and one allowed Stop) and a baseline run (read, edit, dotnet test, answer).
/// </summary>
public class StageUsageTests
{
    private static string Fixture(params string[] parts) =>
        Path.Combine([AppContext.BaseDirectory, "Fixtures", "stages", .. parts]);

    private sealed record Analysis(double Wall, IReadOnlyList<StageRow> Rows, GateStats Gate, double Wait, double Gap, IReadOnlyList<ModelUsage> Models);

    private static Analysis Analyze(string variant, string project, string session)
    {
        var transcripts = StageBreakdown.ReadSession(Fixture(variant, project), session);
        var cost = StageBreakdown.CostState(transcripts[0].Lines)!.Value;
        var (wall, rows, gate, wait, gap) = StageBreakdown.Analyze(variant == "concordia", transcripts, cost.Models);
        return new Analysis(wall, rows, gate, wait, gap, cost.Models);
    }

    [Fact]
    public void Concordia_turns_land_in_the_stage_of_what_they_do()
    {
        var run = Analyze("concordia", "p", "session-c");

        Assert.Equal(150, run.Wall);
        Assert.Equal(
            ["triage", "planner", "implementation", "review-pack", "reviewers", "review-merge", "fixes after review", "gate", "final report"],
            run.Rows.Select(r => r.Stage));

        StageRow Row(string stage) => run.Rows.Single(r => r.Stage == stage);
        Assert.Equal(6, Row("triage").WallSeconds);
        Assert.Equal(1602, Row("triage").Total);
        Assert.Equal(21, Row("implementation").WallSeconds);
        Assert.Equal(10, Row("review-pack").WallSeconds);
        Assert.Equal(6, Row("review-merge").WallSeconds);
        Assert.Equal(15, Row("fixes after review").WallSeconds);
        Assert.Equal(9, Row("final report").WallSeconds);
    }

    [Fact]
    public void A_subagent_belongs_to_the_stage_of_its_type_and_adds_its_own_span()
    {
        var run = Analyze("concordia", "p", "session-c");

        var planner = run.Rows.Single(r => r.Stage == "planner");
        // The main turn that started it (4 s, 1,802 tokens) plus its transcript (11 s to 25 s, two messages).
        Assert.Equal(4 + 14, planner.WallSeconds);
        Assert.Equal(1802 + 2701 + 3101, planner.Total);
        Assert.Equal(1 + 2, planner.Turns);
        Assert.Equal(1 + 1, planner.ToolCalls);

        var reviewers = run.Rows.Single(r => r.Stage == "reviewers");
        // A foreground subagent runs inside the turn that waits for it: 41 s to 60 s once, not 19 s plus its own 13 s.
        Assert.Equal(19, reviewers.WallSeconds);
        Assert.Equal(3152 + 2701 + 2901, reviewers.Total);
    }

    [Fact]
    public void The_gate_counts_stops_blocks_and_the_retry_turns()
    {
        var run = Analyze("concordia", "p", "session-c");

        Assert.Equal(2, run.Gate.Stops);
        Assert.Equal(1, run.Gate.Blocked);
        // Blocked stop: from the end of the report (90 s) to its summary (110 s); allowed stop: its own 20 s.
        Assert.Equal(40, run.Gate.Seconds);
        // The 5 s between the retry's last turn and the start of the second hook run is idle, not gate.
        Assert.Equal(5, run.Wait);

        var gate = run.Rows.Single(r => r.Stage == "gate");
        Assert.Equal(20 + 11 + 4 + 20, gate.WallSeconds);
        // The two turns after the block, a fix and its report, are the cost of the retry.
        Assert.Equal(5182 + 5592, gate.Total);
        Assert.Equal(2, gate.Turns);
    }

    [Fact]
    public void Stage_costs_add_up_to_the_reported_cost_and_tokens_to_model_usage()
    {
        var run = Analyze("concordia", "p", "session-c");

        Assert.Equal(run.Models.Sum(m => m.CostUsd), run.Rows.Sum(r => r.CostUsd), 9);
        Assert.Equal(0, run.Gap);
    }

    [Fact]
    public void Baseline_turns_are_classified_by_tool()
    {
        var run = Analyze("baseline", "p", "session-b");

        Assert.Equal(65, run.Wall);
        Assert.Equal(["explore", "edit", "test/build", "respond"], run.Rows.Select(r => r.Stage));
        Assert.Equal([5.0, 16, 39, 5], run.Rows.Select(r => r.WallSeconds));
        Assert.Equal(2, run.Rows[0].ToolCalls);
        Assert.Equal(0, run.Gate.Stops);
        Assert.Equal(0, run.Gap);
    }

    [Fact]
    public void Reads_run_folders_by_name_and_reports_the_ones_it_cannot_parse()
    {
        var projects = Path.Combine(Path.GetTempPath(), "stages-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(Fixture("concordia", "p"), Path.Combine(projects, "x-concordia-bench-20261203-000000-L01-concordia-2-app"));
            CopyDirectory(Fixture("baseline", "p"), Path.Combine(projects, "x-concordia-bench-20261203-000000-S02-baseline-1-app"));
            Directory.CreateDirectory(Path.Combine(projects, "x-concordia-bench-20261203-000000-L02-concordia-3-app"));
            Directory.CreateDirectory(Path.Combine(projects, "unrelated-project"));

            var (runs, unparsed) = StageBreakdown.ReadAll(projects);

            Assert.Equal(["L01", "S02"], runs.Select(r => r.Task).Order());
            var l01 = runs.Single(r => r.Task == "L01");
            Assert.Equal(("concordia", 2, "20261203-000000"), (l01.Variant, l01.Run, l01.Batch));
            Assert.Equal(150, l01.ReportedSeconds);
            var failed = Assert.Single(unparsed);
            Assert.Equal(("L02", "concordia", 3), (failed.Task, failed.Variant, failed.Run));
            Assert.Contains("main transcripts", failed.Reason);
        }
        finally
        {
            if (Directory.Exists(projects)) Directory.Delete(projects, true);
        }
    }

    [Fact]
    public void Records_survive_the_jsonl_round_trip_and_render_into_a_table()
    {
        var concordia = Analyze("concordia", "p", "session-c");
        var baseline = Analyze("baseline", "p", "session-b");
        StageRun Make(string variant, int run, Analysis a) =>
            new("L01", variant, run, "b", a.Wall, 0, a.Models.Sum(m => m.CostUsd), a.Rows, a.Gate, a.Wait, a.Gap);

        var runs = new[] { Make("concordia", 1, concordia), Make("baseline", 1, baseline) }
            .Select(r => StageBreakdown.FromJsonl(StageBreakdown.ToJsonl(r))!).ToList();
        var table = StageTable.Render(runs, [new UnparsedRun("L02", "concordia", 3, "b", "no main transcript")]);

        Assert.Equal(150, runs[0].WallSeconds);
        Assert.Equal(2, runs[0].Gate.Stops);
        Assert.Contains("## Large tasks (L01 to L04)", table);
        Assert.Contains("| reviewers |", table);
        Assert.Contains("| + reviewers |", table);
        Assert.Contains("| Total blocked Stops | 1 |", table);
        Assert.Contains("- L02 concordia 3 (batch b): no main transcript", table);
        Assert.DoesNotContain("## Small tasks", table);
    }

    private static void CopyDirectory(string from, string to)
    {
        foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(dir.Replace(from, to));
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) File.Copy(file, file.Replace(from, to));
    }
}
