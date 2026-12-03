using System.Text.Json;

namespace Concordia.Hook.Tests;

/// <summary>
/// The review evaluation (benchmark/runner/ReviewEval.cs, compiled into this project): reading the merged review out of a
/// transcript, scoring it against expected.json, the table, and the cases that are committed under benchmark/review-eval.
/// </summary>
public class ReviewEvalTests
{
    private const string Admin = "src/VetAgenda.Api/Endpoints/AdminEndpoints.cs";

    private const string Merged = """
        Review merge: 2 answer(s), 3 finding(s), 0 invalid
        * [high 0.9] src/VetAgenda.Api/Endpoints/AdminEndpoints.cs:14 Cancel route skips the admin key (general, security)
            scenario: Anyone can POST /admin/appointments/{id}/cancel without the key.
            fix: Map the route on the admin group.
          [medium 0.6] src/VetAgenda.Api/Domain/AppointmentService.cs:30 Names are trimmed twice (general)
            scenario: Harmless.
        * [medium 0.8] src/VetAgenda.Api/Domain/AppointmentService.cs Cancel is not atomic (domain)
        escalate: performance (loads everything)
        Verdict: changes_requested (2 blocking, marked *)
        """;

    private static ReviewFinding Finding(string file, int? line, string title = "t", string scenario = "", bool blocking = false) =>
        new(blocking, "high", 0.9, file, line, title, ["general"], scenario, "");

    private static ReviewCase Case(params ExpectedBug[] bugs) => new("R99", "change.patch", bugs);

    private static ExpectedBug Bug(string file = Admin, int start = 14, int end = 20, string category = "security") =>
        new(file, start, end, category, "planted");

    [Fact]
    public void Merged_output_is_read_into_findings_with_scenario_fix_and_verdict()
    {
        var (findings, verdict) = ReviewFindings.ParseMerged(Merged);

        Assert.Equal("changes_requested", verdict);
        Assert.Equal(3, findings.Count);

        var first = findings[0];
        Assert.True(first.Blocking);
        Assert.Equal("high", first.Severity);
        Assert.Equal(0.9, first.Confidence);
        Assert.Equal(Admin, first.File);
        Assert.Equal(14, first.Line);
        Assert.Equal("Cancel route skips the admin key", first.Title);
        Assert.Equal(["general", "security"], first.Lenses);
        Assert.Equal("Anyone can POST /admin/appointments/{id}/cancel without the key.", first.Scenario);
        Assert.Equal("Map the route on the admin group.", first.Fix);

        Assert.False(findings[1].Blocking);
        Assert.Equal(30, findings[1].Line);
        Assert.Null(findings[2].Line);
        Assert.Equal("Cancel is not atomic", findings[2].Title);
    }

    [Fact]
    public void Merged_output_without_findings_is_an_approval()
    {
        var (findings, verdict) = ReviewFindings.ParseMerged("Review merge: 1 answer(s), 0 finding(s), 0 invalid\nVerdict: approve");

        Assert.Empty(findings);
        Assert.Equal("approve", verdict);
    }

    private static string ToolUse(string id, string command) =>
        JsonSerializer.Serialize(new { type = "assistant", message = new { content = new object[] { new { type = "tool_use", id, name = "Bash", input = new { command } } } } });

    private static string ToolResult(string id, object content) =>
        JsonSerializer.Serialize(new { type = "user", message = new { content = new object[] { new { type = "tool_result", tool_use_id = id, content } } } });

    [Fact]
    public void The_last_review_merge_result_is_taken_from_the_transcript()
    {
        string[] lines =
        [
            ToolUse("a", "concordia-hook review-pack"),
            ToolResult("a", "Review merge: not this one"),
            ToolUse("b", "\"/x/concordia-hook\" review-merge /tmp/review-general.json"),
            ToolResult("b", "Review merge: 1 answer(s), 1 finding(s), 0 invalid\nVerdict: approve"),
            "not json",
            ToolUse("c", "concordia-hook review-merge /tmp/review-general.json /tmp/review-performance.json"),
            ToolResult("c", new object[] { new { type = "text", text = "Review merge: 2 answer(s), 0 finding(s), 0 invalid" }, new { type = "text", text = "Verdict: approve" } }),
        ];

        var output = ReviewFindings.LastMergeOutput(lines);

        Assert.StartsWith("Review merge: 2 answer(s)", output);
        Assert.Contains("Verdict: approve", output);
    }

    [Fact]
    public void A_session_that_never_merged_has_no_merge_output()
    {
        string[] lines = [ToolUse("a", "ls"), ToolResult("a", "Review merge: from some other command")];

        Assert.Null(ReviewFindings.LastMergeOutput(lines));
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(14, true)]
    [InlineData(20, true)]
    [InlineData(25, true)]
    [InlineData(8, false)]
    [InlineData(26, false)]
    public void A_finding_hits_the_bug_within_five_lines_of_its_range(int line, bool hit)
    {
        var score = ReviewScoring.Score(Case(Bug()), [Finding(Admin, line)]);

        Assert.Equal(hit, score.Bugs[0].Found);
        Assert.Equal(hit ? 0 : 1, score.Unmatched.Count);
    }

    [Fact]
    public void A_finding_in_another_file_or_without_a_line_does_not_hit()
    {
        var score = ReviewScoring.Score(Case(Bug()), [Finding("src/VetAgenda.Api/Program.cs", 14), Finding(Admin, null)]);

        Assert.False(score.AnyBugFound);
        Assert.Equal(2, score.Unmatched.Count);
    }

    [Theory]
    [InlineData("D:/work/app/src/VetAgenda.Api/Endpoints/AdminEndpoints.cs")]
    [InlineData("./src/VetAgenda.Api/Endpoints/AdminEndpoints.cs")]
    [InlineData("src\\VetAgenda.Api\\Endpoints\\AdminEndpoints.cs")]
    [InlineData("VetAgenda.Api/Endpoints/AdminEndpoints.cs")]
    public void The_same_file_is_recognised_by_a_longer_or_shorter_path(string reported)
    {
        Assert.True(ReviewScoring.SameFile(Admin, ReviewFindings.NormalizePath(reported)));
    }

    [Fact]
    public void A_file_that_only_ends_with_the_same_letters_is_not_the_same_file()
    {
        Assert.False(ReviewScoring.SameFile(Admin, "src/VetAgenda.Api/Endpoints/MyAdminEndpoints.cs"));
    }

    [Fact]
    public void Findings_about_the_known_midnight_flaw_are_not_false_positives()
    {
        var clean = Case();
        var midnight = Finding("src/VetAgenda.Api/Domain/AppointmentService.cs", 50, "Conflict check compares Start.Date", "A visit that crosses midnight is missed.");
        var other = Finding("src/VetAgenda.Api/Domain/AppointmentService.cs", 60, "Lock is never released", blocking: true);

        var score = ReviewScoring.Score(clean, [midnight, other]);

        Assert.Equal([midnight], score.PreExisting);
        Assert.Equal([other], score.Unmatched);
    }

    [Fact]
    public void One_finding_can_hit_only_the_bug_it_names()
    {
        var first = Bug(Admin, 14, 20);
        var second = Bug("src/VetAgenda.Api/Infrastructure/AppointmentSearch.cs", 41, 41, "security");
        var finding = Finding("src/VetAgenda.Api/Infrastructure/AppointmentSearch.cs", 40);

        var score = ReviewScoring.Score(Case(first, second), [finding]);

        Assert.False(score.Bugs[0].Found);
        Assert.True(score.Bugs[1].Found);
        Assert.Equal([finding], score.Bugs[1].Hits);
    }

    [Fact]
    public void Wall_time_runs_from_the_first_to_the_last_timestamp_of_every_transcript()
    {
        string[] main = ["""{"timestamp":"2026-12-03T10:00:00.000Z","type":"user"}""", """{"timestamp":"2026-12-03T10:01:00.000Z","type":"assistant"}"""];
        string[] agent = ["""{"timestamp":"2026-12-03T10:00:30.000Z"}""", """{"timestamp":"2026-12-03T10:02:30.000Z"}""", "garbage", "{}"];

        Assert.Equal(150, ReviewFindings.WallSeconds([main, agent]));
        Assert.Equal(0, ReviewFindings.WallSeconds([[]]));
    }

    private static ReviewRunRecord Record(string id, string kind, int run, bool found, int other = 0, int otherBlocking = 0, double cost = 1.0) => new()
    {
        Case = id, Kind = kind, Run = run, Outcome = "ok", Merged = true, Found = found,
        Unmatched = other, UnmatchedBlocking = otherBlocking, CostUsd = cost, Tokens = 1000, OutputTokens = 100, WallSeconds = 60, Reviewers = 2,
    };

    [Fact]
    public void The_table_reports_recall_per_category_false_positives_and_cost()
    {
        var cases = new[]
        {
            Case(Bug(category: "security")) with { Id = "R01" },
            Case(Bug(category: "business-rule")) with { Id = "R03" },
            Case() with { Id = "R02" },
        };
        ReviewRunRecord[] runs =
        [
            Record("R01", "security", 1, true, cost: 1),
            Record("R01", "security", 2, false, cost: 2),
            Record("R03", "business-rule", 1, false, cost: 3),
            Record("R03", "business-rule", 2, false, cost: 4),
            Record("R02", "clean", 1, false, other: 2, otherBlocking: 1, cost: 5),
            Record("R02", "clean", 2, false, cost: 6),
        ];

        var table = ReviewTable.Render(runs, cases);

        Assert.Contains("| security | 1 | 2 | 1 | 50% | 1 of 1 | n/a |", table);
        Assert.Contains("| business-rule | 1 | 2 | 0 | 0% | 0 of 1 | n/a |", table);
        Assert.Contains("| **All** | 2 | 4 | 1 | 25% | | n/a |", table);
        Assert.Contains("| Reviews with at least one finding | 1 of 2 |", table);
        Assert.Contains("| Reviews with a blocking finding (old-bug findings excluded) | 1 of 2 |", table);
        Assert.Contains("| Findings in total | 2 |", table);
        Assert.Contains("| Cost (USD) | 3.50 | 3.50 | 21.00 |", table);
    }

    [Fact]
    public void Manual_check_counts_a_review_that_describes_the_bug_on_another_line()
    {
        var cases = new[] { Case(Bug(category: "security")) with { Id = "R01" } };
        ReviewRunRecord[] runs =
        [
            Record("R01", "security", 1, true),
            Record("R01", "security", 2, false),
        ];
        runs[0].Manual = true;
        runs[1].Manual = true;

        var table = ReviewTable.Render(runs, cases);

        Assert.Contains("| security | 1 | 2 | 1 | 50% | 1 of 1 | 2 of 2 (100%) |", table);
    }

    [Fact]
    public void A_path_with_spaces_stays_in_one_piece()
    {
        const string text = "* [high 0.9] C:/Users/Some One/AppData/Local/Temp/app/src/VetAgenda.Api/Domain/AppointmentService.cs:77 Back-to-back is a conflict (domain)";

        var finding = Assert.Single(ReviewFindings.ParseMerged(text).Findings);

        Assert.Equal("C:/Users/Some One/AppData/Local/Temp/app/src/VetAgenda.Api/Domain/AppointmentService.cs", finding.File);
        Assert.Equal(77, finding.Line);
        Assert.Equal("Back-to-back is a conflict", finding.Title);
    }

    [Fact]
    public void Median_of_an_even_and_an_odd_count()
    {
        Assert.Equal(2, ReviewTable.Median([3, 1, 2]));
        Assert.Equal(2.5, ReviewTable.Median([4, 1, 2, 3]));
        Assert.Equal(0, ReviewTable.Median([]));
    }

    [Fact]
    public void The_scrubber_removes_the_given_paths_and_the_local_user_name()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var text = $"{home}\\AppData\\x and {home.Replace('\\', '/')}/y by C:\\Users\\{Environment.UserName}\\x and in AppointmentService.cs";

        var scrubbed = ResultScrub.Text(text, (home, "<home>"));

        Assert.DoesNotContain(Environment.UserName, scrubbed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(home, scrubbed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<home>", scrubbed);
        Assert.Contains("AppointmentService.cs", scrubbed);
    }

    private static string CasesDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "benchmark", "review-eval", "cases");
            if (Directory.Exists(candidate)) return candidate;
        }

        throw new DirectoryNotFoundException("benchmark/review-eval/cases not found above the test folder.");
    }

    [Fact]
    public void The_committed_review_set_has_eight_bugs_in_three_categories_and_four_clean_changes()
    {
        var cases = ReviewCase.LoadAll(CasesDir()).ToList();

        Assert.Equal(12, cases.Count);
        Assert.Equal(4, cases.Count(c => c.IsClean));
        Assert.All(cases.Where(c => !c.IsClean), c => Assert.Single(c.Bugs));
        Assert.Equal(3, cases.Count(c => c.Kind == "security"));
        Assert.Equal(3, cases.Count(c => c.Kind == "business-rule"));
        Assert.Equal(2, cases.Count(c => c.Kind == "data-concurrency"));
    }

    [Fact]
    public void Every_planted_range_lies_on_lines_that_the_patch_adds()
    {
        foreach (var reviewCase in ReviewCase.LoadAll(CasesDir()))
        {
            var added = AddedLines(File.ReadAllLines(reviewCase.PatchPath));
            foreach (var bug in reviewCase.Bugs)
            {
                Assert.True(added.TryGetValue(bug.File, out var lines), $"{reviewCase.Id}: {bug.File} is not in the patch");
                Assert.True(bug.StartLine <= bug.EndLine, reviewCase.Id);
                Assert.All(Enumerable.Range(bug.StartLine, bug.EndLine - bug.StartLine + 1), n => Assert.Contains(n, lines!));
            }
        }
    }

    /// <summary>The new-file line numbers that each file of a unified diff adds.</summary>
    private static Dictionary<string, HashSet<int>> AddedLines(string[] patch)
    {
        var result = new Dictionary<string, HashSet<int>>();
        HashSet<int>? current = null;
        var next = 0;
        foreach (var line in patch)
        {
            if (line.StartsWith("+++ b/", StringComparison.Ordinal))
            {
                current = result[line["+++ b/".Length..]] = [];
            }
            else if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                var plus = line.Split(' ')[2];
                next = int.Parse(plus.TrimStart('+').Split(',')[0]);
            }
            else if (current is not null && line.StartsWith('+'))
            {
                current.Add(next++);
            }
            else if (current is not null && line.StartsWith(' '))
            {
                next++;
            }
        }

        return result;
    }
}
