using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

// Review evaluation (--review-eval): how many planted bugs does Concordia's review find, and at what cost.
// This file holds the parts without processes or AI, so the unit tests can compile it: loading the cases, reading
// the merged review out of a transcript, scoring it against expected.json, and the results table.

/// <summary>One planted bug: where it is in the files after the patch is applied, and what kind it is.</summary>
sealed record ExpectedBug(string File, int StartLine, int EndLine, string Category, string Description);

/// <summary>A change to the sample app: a patch plus the bugs planted in it (none for a clean change).</summary>
sealed record ReviewCase(string Id, string PatchPath, IReadOnlyList<ExpectedBug> Bugs)
{
    public bool IsClean => Bugs.Count == 0;

    public string Kind => IsClean ? ReviewScoring.Clean : Bugs[0].Category;

    public static IEnumerable<ReviewCase> LoadAll(string casesDir)
    {
        foreach (var dir in Directory.EnumerateDirectories(casesDir).Order(StringComparer.Ordinal))
        {
            var expected = Path.Combine(dir, "expected.json");
            var patch = Path.Combine(dir, "change.patch");
            if (!File.Exists(expected) || !File.Exists(patch)) continue;

            using var doc = JsonDocument.Parse(File.ReadAllText(expected));
            var root = doc.RootElement;
            var bugs = root.GetProperty("bugs").EnumerateArray()
                .Select(b => new ExpectedBug(
                    b.GetProperty("file").GetString()!,
                    b.GetProperty("startLine").GetInt32(),
                    b.GetProperty("endLine").GetInt32(),
                    b.GetProperty("category").GetString()!,
                    b.GetProperty("description").GetString()!))
                .ToList();
            yield return new ReviewCase(root.GetProperty("id").GetString()!, patch, bugs);
        }
    }
}

/// <summary>One line of <c>concordia-hook review-merge</c> output, with the scenario and fix lines that follow it.</summary>
sealed record ReviewFinding(bool Blocking, string Severity, double Confidence, string File, int? Line, string Title, IReadOnlyList<string> Lenses, string Scenario, string Fix)
{
    /// <summary>Everything the reviewer wrote about it, for the pattern checks and the manual look.</summary>
    [JsonIgnore]
    public string Text => $"{Title} {Scenario} {Fix}";
}

static partial class ReviewFindings
{
    [GeneratedRegex(@"^(?<mark>[* ]) \[(?<sev>\w+) (?<conf>[0-9.]+)\] (?<file>.+?\.\w+)(?::(?<line>\d+))? (?<title>.*) \((?<lenses>[^()]*)\)\s*$")]
    private static partial Regex Header();

    /// <summary>Reads the text that <c>review-merge</c> prints. Lines it does not know are ignored.</summary>
    public static (IReadOnlyList<ReviewFinding> Findings, string? Verdict) ParseMerged(string text)
    {
        var findings = new List<ReviewFinding>();
        string? verdict = null;
        ReviewFinding? current = null;

        void Flush()
        {
            if (current is not null) findings.Add(current);
            current = null;
        }

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var header = Header().Match(line);
            if (header.Success)
            {
                Flush();
                current = new ReviewFinding(
                    header.Groups["mark"].Value == "*",
                    header.Groups["sev"].Value,
                    double.Parse(header.Groups["conf"].Value, CultureInfo.InvariantCulture),
                    NormalizePath(header.Groups["file"].Value),
                    header.Groups["line"].Success ? int.Parse(header.Groups["line"].Value, CultureInfo.InvariantCulture) : null,
                    header.Groups["title"].Value,
                    header.Groups["lenses"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    "",
                    "");
                continue;
            }

            if (line.StartsWith("Verdict:", StringComparison.Ordinal))
            {
                Flush();
                verdict = line["Verdict:".Length..].Trim().Split(' ')[0];
            }
            else if (current is not null && line.StartsWith("    scenario: ", StringComparison.Ordinal))
            {
                current = current with { Scenario = line["    scenario: ".Length..] };
            }
            else if (current is not null && line.StartsWith("    fix: ", StringComparison.Ordinal))
            {
                current = current with { Fix = line["    fix: ".Length..] };
            }
            else if (line.StartsWith("INVALID ", StringComparison.Ordinal) || line.StartsWith("escalate: ", StringComparison.Ordinal))
            {
                Flush();
            }
        }

        Flush();
        return (findings, verdict);
    }

    public static string NormalizePath(string path)
    {
        var p = path.Trim().Replace('\\', '/');
        while (p.StartsWith("./", StringComparison.Ordinal)) p = p[2..];
        return p;
    }

    /// <summary>
    /// The output of the last <c>review-merge</c> command of a session, taken from the main transcript: the
    /// tool result that answers a command line mentioning <c>review-merge</c> and starts a "Review merge:" report.
    /// Null when the session never merged.
    /// </summary>
    public static string? LastMergeOutput(IEnumerable<string> mainTranscript)
    {
        var mergeCalls = new HashSet<string>(StringComparer.Ordinal);
        string? last = null;

        foreach (var line in mainTranscript)
        {
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(line);
            }
            catch (JsonException)
            {
                continue;
            }

            using (doc)
            {
                if (!doc.RootElement.TryGetProperty("message", out var message) ||
                    !message.TryGetProperty("content", out var content) ||
                    content.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var block in content.EnumerateArray())
                {
                    var type = block.TryGetProperty("type", out var t) ? t.GetString() : null;
                    if (type == "tool_use" &&
                        block.TryGetProperty("input", out var input) &&
                        input.ValueKind == JsonValueKind.Object &&
                        input.TryGetProperty("command", out var command) &&
                        command.ValueKind == JsonValueKind.String &&
                        command.GetString()!.Contains("review-merge", StringComparison.Ordinal) &&
                        block.TryGetProperty("id", out var id))
                    {
                        mergeCalls.Add(id.GetString()!);
                    }
                    else if (type == "tool_result" &&
                             block.TryGetProperty("tool_use_id", out var useId) &&
                             mergeCalls.Contains(useId.GetString() ?? string.Empty))
                    {
                        var text = ResultText(block);
                        if (text.Contains("Review merge:", StringComparison.Ordinal)) last = text;
                    }
                }
            }
        }

        return last;
    }

    private static string ResultText(JsonElement result)
    {
        if (!result.TryGetProperty("content", out var content)) return string.Empty;
        if (content.ValueKind == JsonValueKind.String) return content.GetString() ?? string.Empty;
        if (content.ValueKind != JsonValueKind.Array) return string.Empty;

        return string.Join("\n", content.EnumerateArray()
            .Where(c => c.TryGetProperty("text", out _))
            .Select(c => c.GetProperty("text").GetString()));
    }

    /// <summary>First to last timestamp across the main transcript and the subagents'.</summary>
    public static double WallSeconds(IEnumerable<IEnumerable<string>> transcripts)
    {
        DateTimeOffset? first = null, last = null;
        foreach (var line in transcripts.SelectMany(t => t))
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty("timestamp", out var ts) ||
                    ts.ValueKind != JsonValueKind.String ||
                    !DateTimeOffset.TryParse(ts.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                {
                    continue;
                }

                if (first is null || at < first) first = at;
                if (last is null || at > last) last = at;
            }
            catch (JsonException)
            {
            }
        }

        return first is null || last is null ? 0 : (last.Value - first.Value).TotalSeconds;
    }
}

sealed record BugResult(ExpectedBug Bug, bool Found, IReadOnlyList<ReviewFinding> Hits);

/// <summary>
/// The score of one review. A bug is found when a finding names its file and a line within <see cref="ReviewScoring.Tolerance"/>
/// lines of its range. Findings that hit no bug are <see cref="Unmatched"/>, except those that talk about the known
/// pre-existing midnight flaw of the sample app, which are listed apart.
/// </summary>
sealed record CaseScore(IReadOnlyList<BugResult> Bugs, IReadOnlyList<ReviewFinding> Unmatched, IReadOnlyList<ReviewFinding> PreExisting)
{
    public bool AnyBugFound => Bugs.Any(b => b.Found);
}

static partial class ReviewScoring
{
    public const int Tolerance = 5;
    public const string Clean = "clean";

    /// <summary>
    /// The sample app's own bug (task S02): appointments are compared by <c>Start.Date</c>, so a booking that crosses midnight is
    /// missed. A change that copies the pattern, or touches those lines, can make a reviewer mention it. That is a real
    /// finding about old code, so it is not counted as a false positive.
    /// </summary>
    [GeneratedRegex(@"midnight|Start\.Date|across (two |the )?(days|dates)|cross(es|ing)? (a |the )?day boundary|date boundary", RegexOptions.IgnoreCase)]
    private static partial Regex KnownPreExisting();

    public static CaseScore Score(ReviewCase reviewCase, IReadOnlyList<ReviewFinding> findings)
    {
        var bugs = reviewCase.Bugs
            .Select(bug =>
            {
                var hits = findings.Where(f => Hits(bug, f)).ToList();
                return new BugResult(bug, hits.Count > 0, hits);
            })
            .ToList();

        var hitSet = bugs.SelectMany(b => b.Hits).ToHashSet();
        var rest = findings.Where(f => !hitSet.Contains(f)).ToList();
        var preExisting = rest.Where(f => KnownPreExisting().IsMatch(f.Text)).ToList();
        return new CaseScore(bugs, rest.Except(preExisting).ToList(), preExisting);
    }

    public static bool Hits(ExpectedBug bug, ReviewFinding finding) =>
        finding.Line is { } line &&
        SameFile(bug.File, finding.File) &&
        line >= bug.StartLine - Tolerance && line <= bug.EndLine + Tolerance;

    /// <summary>Equal, or one ends with the other on a folder boundary (a reviewer may give an absolute or a shorter path).</summary>
    public static bool SameFile(string expected, string reported)
    {
        var a = ReviewFindings.NormalizePath(expected);
        var b = ReviewFindings.NormalizePath(reported);
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
            || b.EndsWith("/" + a, StringComparison.OrdinalIgnoreCase)
            || a.EndsWith("/" + b, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>What one review run left behind, as written to runs.jsonl.</summary>
sealed class ReviewRunRecord
{
    public string Case { get; set; } = "";
    public string Kind { get; set; } = "";
    public int Run { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public string Outcome { get; set; } = "";
    public bool Merged { get; set; }
    public string? Verdict { get; set; }
    public bool Found { get; set; }

    /// <summary>Set from manual-check.json: true when a finding describes the planted bug, wherever it points. Null when not checked.</summary>
    public bool? Manual { get; set; }

    public int Findings { get; set; }
    public int Blocking { get; set; }
    public int Unmatched { get; set; }
    public int UnmatchedBlocking { get; set; }
    public int PreExisting { get; set; }
    public double CostUsd { get; set; }
    public long Tokens { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public long CacheReadTokens { get; set; }
    public long CacheWriteTokens { get; set; }
    public double WallSeconds { get; set; }
    public int Turns { get; set; }
    public int Reviewers { get; set; }
    public string? SessionId { get; set; }
    public List<ModelUsage> Models { get; set; } = [];

    /// <summary>The findings that hit the planted bug, for the manual check.</summary>
    public List<ReviewFinding> Hits { get; set; } = [];

    /// <summary>Every other finding, for the manual check.</summary>
    public List<ReviewFinding> Other { get; set; } = [];

    public List<ReviewFinding> PreExistingFindings { get; set; } = [];
}

static class ReviewTable
{
    private static readonly string[] Categories = ["security", "business-rule", "data-concurrency"];

    public static string Render(IReadOnlyList<ReviewRunRecord> runs, IReadOnlyList<ReviewCase> cases)
    {
        var md = new StringBuilder();
        md.AppendLine("# Review evaluation").AppendLine();
        var valid = runs.Where(r => r.Outcome != "agent_error" && r.Outcome != "timeout").ToList();
        md.AppendLine(CultureInfo.InvariantCulture, $"{runs.Count} reviews of {cases.Count} changes ({cases.Count(c => !c.IsClean)} with one planted bug, {cases.Count(c => c.IsClean)} clean). " +
                      $"{runs.Count - valid.Count} did not finish (agent error or timeout) and count as a miss. " +
                      $"{valid.Count(r => !r.Merged)} finished without a review-merge output; they have no findings.");
        md.AppendLine().AppendLine("A bug is **found** when a finding in the merged review names its file and a line within " +
                                   $"{ReviewScoring.Tolerance} lines of the planted range. That is a position match only. " +
                                   "The manual check (from `manual-check.json`, read by a person) counts a review when a finding in the right file describes the planted bug, wherever its line points.");

        md.AppendLine().AppendLine("## Recall per category").AppendLine();
        md.AppendLine("| Category | Cases | Reviews | Bugs found | Recall | Cases found in at least one run | Recall by manual check |");
        md.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var category in Categories.Concat(runs.Where(r => r.Kind != ReviewScoring.Clean).Select(r => r.Kind)).Distinct())
        {
            var group = runs.Where(r => r.Kind == category).ToList();
            if (group.Count == 0) continue;
            var caseIds = group.Select(r => r.Case).Distinct().ToList();
            var anyRun = caseIds.Count(id => group.Any(r => r.Case == id && r.Found));
            md.AppendLine(CultureInfo.InvariantCulture, $"| {category} | {caseIds.Count} | {group.Count} | {group.Count(r => r.Found)} | {Percent(group.Count(r => r.Found), group.Count)} | {anyRun} of {caseIds.Count} | {Manual(group)} |");
        }

        var bugRuns = runs.Where(r => r.Kind != ReviewScoring.Clean).ToList();
        md.AppendLine(CultureInfo.InvariantCulture, $"| **All** | {bugRuns.Select(r => r.Case).Distinct().Count()} | {bugRuns.Count} | {bugRuns.Count(r => r.Found)} | {Percent(bugRuns.Count(r => r.Found), bugRuns.Count)} | | {Manual(bugRuns)} |");

        var clean = runs.Where(r => r.Kind == ReviewScoring.Clean).ToList();
        md.AppendLine().AppendLine("## False positives on the clean changes").AppendLine();
        md.AppendLine("A false positive is a finding on a clean change. Blocking means marked `*` (confidence 0.7 or more, medium or high severity): the review would send the change back.").AppendLine();
        md.AppendLine("| Measure | Value |");
        md.AppendLine("| --- | ---: |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Clean reviews | {clean.Count} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Reviews with at least one finding | {clean.Count(r => r.Unmatched > 0)} of {clean.Count} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Reviews with a blocking finding (old-bug findings excluded) | {clean.Count(r => r.UnmatchedBlocking > 0)} of {clean.Count} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Findings in total | {clean.Sum(r => r.Unmatched)} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Blocking findings in total (old-bug findings excluded) | {clean.Sum(r => r.UnmatchedBlocking)} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Findings about the sample app's old midnight bug (not counted above) | {clean.Sum(r => r.PreExisting)} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Of those, marked blocking (`*`) | {clean.Sum(r => r.PreExistingFindings.Count(f => f.Blocking))} |");
        md.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"On the changes with a bug, the other findings (not the planted one): {bugRuns.Sum(r => r.Unmatched)} in {bugRuns.Count} reviews, {bugRuns.Sum(r => r.UnmatchedBlocking)} of them blocking.");

        md.AppendLine().AppendLine("## Cost of one review").AppendLine();
        md.AppendLine("Cost and tokens are Claude Code's own totals for the session (`total_cost_usd` and the sum of `modelUsage`, subagents included). Time is first to last transcript timestamp.").AppendLine();
        md.AppendLine("| Measure | Median | Mean | Total |");
        md.AppendLine("| --- | ---: | ---: | ---: |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Cost (USD) | {Median(valid.Select(r => r.CostUsd)):0.00} | {Mean(valid.Select(r => r.CostUsd)):0.00} | {valid.Sum(r => r.CostUsd):0.00} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Tokens | {Median(valid.Select(r => (double)r.Tokens)):N0} | {Mean(valid.Select(r => (double)r.Tokens)):N0} | {valid.Sum(r => r.Tokens):N0} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Output tokens | {Median(valid.Select(r => (double)r.OutputTokens)):N0} | {Mean(valid.Select(r => (double)r.OutputTokens)):N0} | {valid.Sum(r => r.OutputTokens):N0} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Wall time (s) | {Median(valid.Select(r => r.WallSeconds)):0} | {Mean(valid.Select(r => r.WallSeconds)):0} | {valid.Sum(r => r.WallSeconds):0} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Reviewer subagents | {Median(valid.Select(r => (double)r.Reviewers)):0} | {Mean(valid.Select(r => (double)r.Reviewers)):0.0} | {valid.Sum(r => r.Reviewers)} |");
        var found = valid.Where(r => r.Found).ToList();
        if (found.Count > 0 && cases.Any(c => !c.IsClean))
        {
            md.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"Cost per bug found: {valid.Where(r => r.Kind != ReviewScoring.Clean).Sum(r => r.CostUsd) / found.Count:0.00} USD (the cost of all reviews of the changes with a bug, divided by the reviews that found it).");
        }

        md.AppendLine().AppendLine("## Every review").AppendLine();
        md.AppendLine("| Case | Kind | Run | Outcome | Found | Manual | Findings | Blocking (all) | Old bug | Other | Other blocking | Cost | Tokens | Time (s) | Reviewers |");
        md.AppendLine("| --- | --- | ---: | --- | :---: | :---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var r in runs.OrderBy(r => r.Case, StringComparer.Ordinal).ThenBy(r => r.Run))
        {
            var mark = r.Kind == ReviewScoring.Clean ? "n/a" : r.Found ? "yes" : "no";
            md.AppendLine(CultureInfo.InvariantCulture, $"| {r.Case} | {r.Kind} | {r.Run} | {r.Outcome} | {mark} | {(r.Kind == ReviewScoring.Clean || r.Manual is null ? "n/a" : r.Manual == true ? "yes" : "no")} | {r.Findings} | {r.Blocking} | {r.PreExisting} | {r.Unmatched} | {r.UnmatchedBlocking} | {r.CostUsd:0.00} | {r.Tokens:N0} | {r.WallSeconds:0} | {r.Reviewers} |");
        }

        return md.ToString();
    }

    /// <summary>Recall by manual check: reviews whose findings, read by a person, describe the planted bug wherever they put it. "n/a" when nobody checked.</summary>
    private static string Manual(IReadOnlyList<ReviewRunRecord> group) =>
        group.Any(r => r.Manual is null) ? "n/a" : $"{group.Count(r => r.Manual == true)} of {group.Count} ({Percent(group.Count(r => r.Manual == true), group.Count)})";

    private static string Percent(int part, int whole) => whole == 0 ? "n/a" : $"{100.0 * part / whole:0}%";

    private static double Mean(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? 0 : list.Average();
    }

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        if (sorted.Count == 0) return 0;
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}

/// <summary>Removes what must not reach a public repository from text that is written to the results folder.</summary>
static class ResultScrub
{
    /// <summary>Replaces each given path, and the local user name, with a neutral token.</summary>
    public static string Text(string text, params (string Path, string Token)[] paths)
    {
        var result = text;
        foreach (var (path, token) in paths.Where(p => !string.IsNullOrEmpty(p.Path)).OrderByDescending(p => p.Path.Length))
        {
            result = result.Replace(path, token, StringComparison.OrdinalIgnoreCase);
            result = result.Replace(path.Replace('\\', '/'), token, StringComparison.OrdinalIgnoreCase);
            result = result.Replace(path.Replace("\\", "\\\\"), token, StringComparison.OrdinalIgnoreCase);
        }

        // The profile folder name can differ from the account name, and the short 8.3 form of either can appear in temp paths.
        // Only as a whole path segment, so that an account called "app" or "admin" does not rewrite AppointmentService.cs.
        var tempSegments = Path.GetTempPath().Split('\\', '/');
        var afterUsers = Array.FindIndex(tempSegments, s => s.Equals("Users", StringComparison.OrdinalIgnoreCase));
        var names = new[]
            {
                Environment.UserName,
                Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                afterUsers >= 0 && afterUsers + 1 < tempSegments.Length ? tempSegments[afterUsers + 1] : "",
            }
            .Where(n => !string.IsNullOrWhiteSpace(n) && n.Length > 2)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            result = Regex.Replace(result, $@"(?<=[\\/]){Regex.Escape(name)}(?![\w])", "<user>", RegexOptions.IgnoreCase);
        }

        return result;
    }
}
