using System.Globalization;
using System.Text.Json;

// The processes of --review-eval: a fresh copy of the sample app per review, the patch applied, and one headless
// Claude Code session that runs only section 3 of the feature skill. See ReviewEval.cs for the scoring.

static class ReviewEvalRun
{
    /// <summary>
    /// The prompt. The change is already in the working tree, so the session skips triage and implementation and runs the
    /// review steps of the skill as written. The size is fixed at Medium so that every case gets the same review shape.
    /// </summary>
    public const string Prompt =
        "/concordia:feature The change to review is already implemented: it is the uncommitted work in this git repository, on top of HEAD. " +
        "Do not implement, fix or edit anything, and do not edit any file in the repository.\n\n" +
        "Do only section 3 (Review) of this skill, exactly as written, with the change sized Medium: " +
        "review-pack, one reviewer subagent with the general lens plus the lenses the pack JSON lists, " +
        "save each answer verbatim and run review-merge, run only the lenses the output escalates (if any) and merge again. " +
        "Skip sections 1, 2 and 5, and do not fix any finding, so there is no second round. " +
        "When the last review-merge has run, answer with its output exactly as printed, and nothing else.\n\n" +
        Variant.HeadlessNote;

    public static int Run(Options options, string bench, string repoRoot)
    {
        var cases = ReviewCase.LoadAll(Path.Combine(bench, "review-eval", "cases"))
            .Where(c => options.Cases is null || options.Cases.Contains(c.Id, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (cases.Count == 0)
        {
            Console.Error.WriteLine("Nothing to run: check --cases.");
            return 1;
        }

        if (!options.SharedConfig && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
        {
            Console.Error.WriteLine("Isolated config directories need ANTHROPIC_API_KEY. Set it, or pass --shared-config to use your normal login.");
            return 1;
        }

        var launcher = Path.Combine(repoRoot, "plugins", "concordia", "bin");
        if (!Directory.EnumerateFiles(launcher, "concordia-hook*", SearchOption.AllDirectories).Any(f => !f.EndsWith(".cmd", StringComparison.Ordinal) && Path.GetDirectoryName(f) != launcher))
        {
            Console.Error.WriteLine("No concordia-hook binary under plugins/concordia/bin/<os>-<cpu>/. Run build/publish-local.sh first.");
            return 1;
        }

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var resultsDir = options.Out is { Length: > 0 } ? Path.GetFullPath(options.Out) : Path.Combine(bench, "results", "review-eval-" + stamp);
        Directory.CreateDirectory(resultsDir);

        var jobs = cases.SelectMany(c => Enumerable.Range(1, options.Runs).Select(run => (Case: c, Run: run))).ToList();
        var total = jobs.Count;
        var records = new List<ReviewRunRecord>();
        var gate = new object();
        var done = 0;
        WriteProgress(options.Progress, 0, total, "starting");
        Console.WriteLine($"Reviewing {cases.Count} change(s) x {options.Runs} run(s). Results: {resultsDir}");

        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Jobs) }, job =>
        {
            ReviewRunRecord record;
            try
            {
                record = RunOne(options, bench, repoRoot, resultsDir, stamp, job.Case, job.Run);
            }
            catch (Exception ex)
            {
                // One bad job (patch that does not apply, claude not found, unreadable transcript) is recorded and the rest go on.
                record = new ReviewRunRecord { Case = job.Case.Id, Kind = job.Case.Kind, Run = job.Run, Outcome = "agent_error", StartedAt = DateTimeOffset.UtcNow };
                Console.Error.WriteLine($"{job.Case.Id} run {job.Run}: {ex.Message}");
            }

            lock (gate)
            {
                records.Add(record);
                done++;
                var ordered = records.OrderBy(r => r.Case, StringComparer.Ordinal).ThenBy(r => r.Run).ToList();
                File.WriteAllLines(Path.Combine(resultsDir, "runs.jsonl"), ordered.Select(r => JsonSerializer.Serialize(r, Json)));
                File.WriteAllText(Path.Combine(resultsDir, "table.md"), ResultScrub.Text(ReviewTable.Render(ordered, cases)));
                WriteProgress(options.Progress, done, total, $"{record.Case} run {record.Run}: {record.Outcome}, found={record.Found}, ${record.CostUsd:0.00}");
                Console.WriteLine($"[{done}/{total}] {record.Case} run {record.Run}: {record.Outcome} · found {record.Found} · {record.Findings} finding(s) · ${record.CostUsd:0.00} · {record.WallSeconds:0}s");
            }
        });

        Console.WriteLine($"\nDone. Table: {Path.Combine(resultsDir, "table.md")}");
        return 0;
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false };

    private static void WriteProgress(string? path, int done, int total, string step)
    {
        if (string.IsNullOrEmpty(path)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(new { done, total, step = ResultScrub.Text(step) }));
    }

    private static ReviewRunRecord RunOne(Options options, string bench, string repoRoot, string resultsDir, string stamp, ReviewCase reviewCase, int run)
    {
        var work = Path.Combine(Path.GetTempPath(), "concordia-review-eval", $"{stamp}-{reviewCase.Id}-{run}");
        try
        {
            return RunIn(options, bench, repoRoot, resultsDir, work, reviewCase, run);
        }
        finally
        {
            if (!options.Keep && Directory.Exists(work)) Paths.TryDelete(work);
        }
    }

    private static ReviewRunRecord RunIn(Options options, string bench, string repoRoot, string resultsDir, string work, ReviewCase reviewCase, int run)
    {
        var app = Path.Combine(work, "app");
        Paths.Copy(Path.Combine(bench, "app"), app);

        string[] git = ["-c", "user.name=bench", "-c", "user.email=bench@localhost", "-c", "core.autocrlf=false"];
        Shell.Run("git", ["init", "-q"], app);
        Shell.Run("git", [.. git, "add", "-A"], app);
        Shell.Run("git", [.. git, "commit", "-q", "-m", "base"], app);
        var apply = Shell.Run("git", [.. git, "apply", "--ignore-whitespace", reviewCase.PatchPath], app);
        if (apply.ExitCode != 0) throw new InvalidOperationException($"Patch of {reviewCase.Id} does not apply: {apply.StdErr.Trim()}");

        var claudeArgs = new List<string>
        {
            "-p", Prompt, "--output-format", "json", "--permission-mode", "bypassPermissions",
            "--plugin-dir", Path.Combine(repoRoot, "plugins", "concordia"),
        };
        if (options.Model is not null) claudeArgs.AddRange(["--model", options.Model]);
        if (options.ClaudeArgs is not null) claudeArgs.AddRange(options.ClaudeArgs);

        var env = new Dictionary<string, string>();
        string configDir;
        if (options.SharedConfig)
        {
            configDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } fromEnv
                ? fromEnv
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        }
        else
        {
            configDir = Path.Combine(bench, ".config", "review-eval");
            Directory.CreateDirectory(configDir);
            env["CLAUDE_CONFIG_DIR"] = configDir;
        }

        var startedAt = DateTimeOffset.UtcNow;
        var claude = Shell.Run("claude", claudeArgs, app, TimeSpan.FromMinutes(30), env);
        var usage = ClaudeUsage.Parse(claude.StdOut);
        var transcripts = usage.SessionId is null ? [] : RoleBreakdown.ReadTranscripts(configDir, usage.SessionId);
        var main = transcripts.FirstOrDefault();
        var merged = main is null ? null : ReviewFindings.LastMergeOutput(main.Lines);
        var (findings, verdict) = merged is null ? ([], null) : ReviewFindings.ParseMerged(merged);

        // Paths in the findings are repo-relative when the reviewer wrote them so; an absolute one loses the work folder.
        var prefixes = new[] { app, app.Replace('\\', '/') };
        findings = findings.Select(f => f with { File = StripPrefix(f.File, prefixes) }).ToList();

        var score = ReviewScoring.Score(reviewCase, findings);
        var wall = ReviewFindings.WallSeconds(transcripts.Select(t => t.Lines));
        var outcome = claude.TimedOut ? "timeout" : usage.IsError ? "agent_error" : merged is null ? "no_merge" : "ok";

        var record = new ReviewRunRecord
        {
            Case = reviewCase.Id,
            Kind = reviewCase.Kind,
            Run = run,
            StartedAt = startedAt,
            Outcome = outcome,
            Merged = merged is not null,
            Verdict = verdict,
            CostUsd = usage.CostUsd,
            InputTokens = usage.InputTokens,
            OutputTokens = usage.OutputTokens,
            CacheReadTokens = usage.CacheReadTokens,
            CacheWriteTokens = usage.CacheWriteTokens,
            Tokens = usage.InputTokens + usage.OutputTokens + usage.CacheReadTokens + usage.CacheWriteTokens,
            WallSeconds = wall > 0 ? wall : usage.DurationMs / 1000.0,
            Turns = usage.Turns,
            Reviewers = transcripts.Count(t => t.Role == "concordia:reviewer"),
            SessionId = usage.SessionId,
            Models = usage.Models.ToList(),
        };
        ApplyScore(record, score, findings);

        // The merged text and the final answer are kept for the manual check; raw transcripts are not (they hold the user's context).
        var raw = Path.Combine(resultsDir, "raw", $"{reviewCase.Id}-{run}");
        Directory.CreateDirectory(raw);
        var tokens = new[] { (app, "<work>"), (work, "<work>"), (Path.GetTempPath(), "<temp>"), (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<home>") };
        File.WriteAllText(Path.Combine(raw, "merged.txt"), ResultScrub.Text(merged ?? "(no review-merge output)", tokens));
        File.WriteAllText(Path.Combine(raw, "final.txt"), ResultScrub.Text(FinalText(claude.StdOut), tokens));

        return Scrub(record, tokens);
    }

    private static void ApplyScore(ReviewRunRecord record, CaseScore score, IReadOnlyList<ReviewFinding> findings)
    {
        record.Found = score.AnyBugFound;
        record.Findings = findings.Count;
        record.Blocking = findings.Count(f => f.Blocking);
        record.Unmatched = score.Unmatched.Count;
        record.UnmatchedBlocking = score.Unmatched.Count(f => f.Blocking);
        record.PreExisting = score.PreExisting.Count;
        record.Hits = score.Bugs.SelectMany(b => b.Hits).ToList();
        record.Other = score.Unmatched.ToList();
        record.PreExistingFindings = score.PreExisting.ToList();
    }

    /// <summary>
    /// Scores the saved reviews of an earlier --review-eval run again (no AI), from <c>raw/&lt;case&gt;-&lt;run&gt;/merged.txt</c>,
    /// keeping each run's cost, tokens and time. Used when the scoring rules change; rewrites runs.jsonl and table.md.
    /// </summary>
    public static int Rescore(string bench, string resultsDir)
    {
        var cases = ReviewCase.LoadAll(Path.Combine(bench, "review-eval", "cases")).ToList();
        var records = File.ReadAllLines(Path.Combine(resultsDir, "runs.jsonl"))
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<ReviewRunRecord>(l, Json)!)
            .ToList();

        // manual-check.json: { "R01-1": { "described": true, "note": "..." }, ... }, one entry per review of a change with a bug.
        var manualPath = Path.Combine(resultsDir, "manual-check.json");
        Dictionary<string, bool>? manual = null;
        if (File.Exists(manualPath))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manualPath));
            manual = doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetProperty("described").GetBoolean());
        }

        foreach (var record in records)
        {
            var reviewCase = cases.First(c => c.Id == record.Case);
            var path = Path.Combine(resultsDir, "raw", $"{record.Case}-{record.Run}", "merged.txt");
            var merged = File.Exists(path) ? File.ReadAllText(path) : "";
            var (findings, verdict) = ReviewFindings.ParseMerged(merged);
            var stripped = findings.Select(f => f with { File = StripPrefix(f.File, ["<work>"]) }).ToList();
            record.Verdict = verdict;
            record.Manual = reviewCase.IsClean ? null : (manual is not null && manual.TryGetValue($"{record.Case}-{record.Run}", out var described) ? described : (bool?)null);
            ApplyScore(record, ReviewScoring.Score(reviewCase, stripped), stripped);
        }

        File.WriteAllLines(Path.Combine(resultsDir, "runs.jsonl"), records.Select(r => JsonSerializer.Serialize(r, Json)));
        File.WriteAllText(Path.Combine(resultsDir, "table.md"), ResultScrub.Text(ReviewTable.Render(records, cases)));
        Console.WriteLine($"Scored {records.Count} saved review(s) again.");
        return 0;
    }

    private static string StripPrefix(string file, string[] prefixes)
    {
        foreach (var prefix in prefixes)
        {
            if (file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return ReviewFindings.NormalizePath(file[prefix.Length..].TrimStart('/', '\\'));
        }

        return file;
    }

    private static string FinalText(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() ?? "" : "";
        }
        catch (JsonException)
        {
            return "";
        }
    }

    /// <summary>Round-trips the record through the scrubber so no local path or user name reaches runs.jsonl.</summary>
    private static ReviewRunRecord Scrub(ReviewRunRecord record, (string Path, string Token)[] tokens) =>
        JsonSerializer.Deserialize<ReviewRunRecord>(ResultScrub.Text(JsonSerializer.Serialize(record, Json), tokens), Json)!;
}
