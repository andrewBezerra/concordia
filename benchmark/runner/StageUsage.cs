using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Per-stage timeline of a run, built from the same session transcripts as RoleUsage.cs (which it reuses for
// token parsing and cost allocation). Included by run.cs (`#:include`) and compiled by tests/Concordia.Hook.Tests.
//
// A "turn" is one assistant message (all its content blocks share an id) plus the tool results it received.
// Main-session turns are assigned to a stage by what they do; a subagent's whole transcript belongs to the stage
// of its type. Wall time of a main-session turn is the time since the previous turn ended, so a stage's wall time
// is "time the main session spent in it". A subagent's wall time is . Background
// subagents run while the main session works or waits, so stage walls can add up to more than the run's wall time.

sealed record StageRow(string Stage, double WallSeconds, long Input, long Output, long CacheRead, long CacheWrite, double CostUsd, int Turns, int ToolCalls)
{
    public long Total => Input + Output + CacheRead + CacheWrite;
}

sealed record GateStats(int Stops, int Blocked, double Seconds);

sealed record StageRun(string Task, string Variant, int Run, string Batch, double WallSeconds, double ReportedSeconds, double CostUsd,
    IReadOnlyList<StageRow> Stages, GateStats Gate, double WaitSeconds, double MaxGapPercent)
{
    public long Total => Stages.Sum(s => s.Total);
}

sealed record UnparsedRun(string Task, string Variant, int Run, string Batch, string Reason);

static class Stage
{
    // Concordia
    public const string Triage = "triage";
    public const string Planner = "planner";
    public const string TestAuthor = "test-author";
    public const string Implementation = "implementation";
    public const string ReviewPack = "review-pack";
    public const string Reviewers = "reviewers";
    public const string ReviewMerge = "review-merge";
    public const string Fixes = "fixes after review";
    public const string Gate = "gate";
    public const string Final = "final report";

    // Baseline
    public const string Explore = "explore";
    public const string Edit = "edit";
    public const string TestBuild = "test/build";
    public const string Respond = "respond";

    public static readonly string[] ConcordiaOrder = [Triage, Planner, TestAuthor, Implementation, ReviewPack, Reviewers, ReviewMerge, Fixes, Gate, Final];
    public static readonly string[] BaselineOrder = [Explore, Edit, TestBuild, Respond];

    /// <summary>Stages that the baseline has no counterpart for: pure additions of the Concordia process.</summary>
    public static readonly string[] Additions = [Planner, TestAuthor, ReviewPack, Reviewers, ReviewMerge, Gate];

    /// <summary>The Concordia stages that do the work a plain session does too.</summary>
    public static readonly string[] CoreWork = [Triage, Implementation, Fixes, Final];
}

static partial class StageBreakdown
{
    private sealed class Turn
    {
        public string Id = "";
        public DateTimeOffset End;
        public string Model = "unknown";
        public Tokens Tokens;
        public bool HasUsage;
        public readonly List<(string Id, string Name, string Detail)> Tools = [];
        public readonly Dictionary<string, long> ResultBytes = new(StringComparer.Ordinal);
    }

    private sealed record StopEvent(DateTimeOffset At, bool Blocked, double? DurationMs);

    [GeneratedRegex(@"<<-?\s*['""]?\w+|\bcat\s*>|\btee\s|\bsed\s+-i|\bSet-Content\b|\bOut-File\b|\bAdd-Content\b")]
    private static partial Regex ShellWrite();

    [GeneratedRegex(@"\bdotnet\b")]
    private static partial Regex Dotnet();

    /// <summary>The last <c>cost-state</c> line of a transcript: per-model usage and cost, and Claude Code's own wall time.</summary>
    public static (IReadOnlyList<ModelUsage> Models, double Seconds)? CostState(IEnumerable<string> lines)
    {
        var line = lines.LastOrDefault(l => l.StartsWith("{\"type\":\"cost-state\"", StringComparison.Ordinal));
        if (line is null) return null;
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        var models = root.GetProperty("modelUsage").EnumerateObject()
            .Select(m => new ModelUsage(m.Name, m.Value.GetProperty("inputTokens").GetInt64(), m.Value.GetProperty("outputTokens").GetInt64(),
                m.Value.GetProperty("cacheReadInputTokens").GetInt64(), m.Value.GetProperty("cacheCreationInputTokens").GetInt64(), m.Value.GetProperty("costUSD").GetDouble()))
            .ToList();
        return (models, root.TryGetProperty("totalDuration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() / 1000.0 : 0);
    }

    /// <summary>Stage of a subagent transcript, from its type.</summary>
    public static string SubagentStage(string role, bool concordia) => !concordia ? Stage.Explore : role switch
    {
        "concordia:planner" => Stage.Planner,
        "concordia:test-author" => Stage.TestAuthor,
        "concordia:reviewer" => Stage.Reviewers,
        _ => Stage.Implementation,
    };

    /// <param name="concordia">True for the Concordia pipeline stages, false for the plain-session stages.</param>
    /// <param name="transcripts">The main session (role "main") and its subagents.</param>
    /// <param name="modelUsage">Per-model cost of the run (the transcript's <c>cost-state</c>), to allocate cost to stages.</param>
    public static (double WallSeconds, IReadOnlyList<StageRow> Rows, GateStats Gate, double WaitSeconds, double MaxGapPercent) Analyze(
        bool concordia, IReadOnlyList<TranscriptInput> transcripts, IReadOnlyList<ModelUsage> modelUsage)
    {
        var main = transcripts.FirstOrDefault(t => t.Role == RoleBreakdown.Main) ?? throw new InvalidOperationException("no main transcript");
        var (turns, stopsAndTurns, first, last) = ParseMain(main.Lines);

        var usage = new Dictionary<string, RoleUsage>(StringComparer.Ordinal);
        var intervals = new Dictionary<string, List<(DateTimeOffset Start, DateTimeOffset End)>>(StringComparer.Ordinal);
        var wall = new Dictionary<string, double>(StringComparer.Ordinal);
        void Interval(string stage, DateTimeOffset s, DateTimeOffset e)
        {
            if (!intervals.TryGetValue(stage, out var list)) intervals[stage] = list = [];
            list.Add((s, e));
        }

        RoleUsage Of(string stage) => usage.TryGetValue(stage, out var u) ? u : usage[stage] = new RoleUsage(stage);

        var subEnds = new List<DateTimeOffset>();
        foreach (var sub in transcripts.Where(t => t.Role != RoleBreakdown.Main))
        {
            var stage = SubagentStage(sub.Role, concordia);
            var u = Of(stage);
            u.Agents++;
            RoleBreakdown.ParseInto(u, sub.Lines);
            var (s, e) = Span(sub.Lines);
            if (s is null || e is null) continue;
            first = first is null || s < first ? s : first;
            last = last is null || e > last ? e : last;
            subEnds.Add(e.Value);
            if (!intervals.TryGetValue(stage, out var list)) intervals[stage] = list = [];
            list.Add((s.Value, e.Value));
        }

        if (first is null || last is null) throw new InvalidOperationException("no timestamps");

        var prevEnd = first.Value;
        var retrying = false;
        var triageOver = false;
        var merged = false;
        var gate = new GateStats(0, 0, 0);
        double wait = 0;
        for (var i = 0; i < stopsAndTurns.Count; i++)
        {
            if (stopsAndTurns[i] is StopEvent stop)
            {
                var end = stop.At > prevEnd ? stop.At : prevEnd;
                var start = stop.DurationMs is { } ms && ms >= 0
                    ? Max(prevEnd, end - TimeSpan.FromMilliseconds(ms))
                    : Max(prevEnd, subEnds.Where(e => e <= end).DefaultIfEmpty(prevEnd).Max());
                wait += (start - prevEnd).TotalSeconds;
                var seconds = (end - start).TotalSeconds;
                gate = new GateStats(gate.Stops + 1, gate.Blocked + (stop.Blocked ? 1 : 0), gate.Seconds + seconds);
                Interval(Stage.Gate, start, end);
                retrying = stop.Blocked;
                prevEnd = end;
                continue;
            }

            var turn = (Turn)stopsAndTurns[i];
            var isFinal = turn.Tools.Count == 0 && (i + 1 == stopsAndTurns.Count || stopsAndTurns[i + 1] is StopEvent);
            var name = concordia ? ClassifyConcordia(turn, isFinal, retrying, ref triageOver, ref merged) : ClassifyBaseline(turn, isFinal);
            var turnEnd = turn.End > prevEnd ? turn.End : prevEnd;
            Interval(name, prevEnd, turnEnd);
            prevEnd = turnEnd;
            Add(Of(name), turn);
        }

            foreach (var (stage, list) in intervals) wall[stage] = UnionSeconds(list);

        var all = usage.Values.ToList();
        RoleBreakdown.AllocateCost(all, modelUsage);
        var check = RoleBreakdown.Check(all, modelUsage);

        var order = concordia ? Stage.ConcordiaOrder : Stage.BaselineOrder;
        var rows = new List<StageRow>();
        foreach (var stage in order)
        {
            var u = usage.GetValueOrDefault(stage);
            var w = wall.GetValueOrDefault(stage);
            if (u is null && w == 0) continue;
            var t = u?.Tokens ?? default;
            rows.Add(new StageRow(stage, w, t.Input, t.Output, t.CacheRead, t.CacheWrite, u?.CostUsd ?? 0, u?.Messages ?? 0, u?.Tools.Values.Sum(x => x.Calls) ?? 0));
        }

        return ((last.Value - first.Value).TotalSeconds, rows, gate, wait, check.MaxGapPercent);
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static double UnionSeconds(List<(DateTimeOffset Start, DateTimeOffset End)> list)
    {
        double total = 0;
        DateTimeOffset? curStart = null, curEnd = null;
        foreach (var (s, e) in list.OrderBy(x => x.Start))
        {
            if (curEnd is null || s > curEnd)
            {
                if (curStart is not null) total += (curEnd!.Value - curStart.Value).TotalSeconds;
                curStart = s;
                curEnd = e;
            }
            else if (e > curEnd)
            {
                curEnd = e;
            }
        }

        if (curStart is not null) total += (curEnd!.Value - curStart.Value).TotalSeconds;
        return total;
    }

    private static void Add(RoleUsage role, Turn turn)
    {
        if (turn.HasUsage)
        {
            role.Messages++;
            role.ByModel[turn.Model] = role.ByModel.TryGetValue(turn.Model, out var current) ? current + turn.Tokens : turn.Tokens;
        }

        foreach (var (id, name, _) in turn.Tools)
        {
            var c = role.Tools.GetValueOrDefault(name);
            role.Tools[name] = new ToolStat(c.Calls + 1, c.ResultBytes + turn.ResultBytes.GetValueOrDefault(id));
        }
    }

    private static bool IsEdit(Turn t) =>
        t.Tools.Any(x => x.Name is "Edit" or "Write" or "NotebookEdit" || (x.Name is "Bash" or "PowerShell" && ShellWrite().IsMatch(x.Detail)));

    private static string ClassifyConcordia(Turn t, bool isFinal, bool retrying, ref bool triageOver, ref bool merged)
    {
        if (retrying) return Stage.Gate;

        var agents = t.Tools.Where(x => x.Name == "Agent").Select(x => x.Detail).ToList();
        if (agents.Count > 0)
        {
            triageOver = true;
            if (agents.Any(a => a.Contains("planner", StringComparison.Ordinal))) return Stage.Planner;
            if (agents.Any(a => a.Contains("test-author", StringComparison.Ordinal))) return Stage.TestAuthor;
            if (agents.Any(a => a.Contains("reviewer", StringComparison.Ordinal))) return Stage.Reviewers;
            return Stage.Implementation;
        }

        var shell = t.Tools.Where(x => x.Name is "Bash" or "PowerShell").Select(x => x.Detail).ToList();
        if (shell.Any(c => c.Contains("review-merge", StringComparison.Ordinal)))
        {
            triageOver = merged = true;
            return Stage.ReviewMerge;
        }

        if (shell.Any(c => c.Contains("review-pack", StringComparison.Ordinal)))
        {
            triageOver = true;
            return Stage.ReviewPack;
        }

        if (isFinal) return Stage.Final;
        if (!triageOver)
        {
            if (!IsEdit(t)) return Stage.Triage;
            triageOver = true;
            return Stage.Implementation;
        }

        return merged ? Stage.Fixes : Stage.Implementation;
    }

    private static string ClassifyBaseline(Turn t, bool isFinal)
    {
        if (isFinal || t.Tools.Count == 0) return Stage.Respond;
        if (IsEdit(t)) return Stage.Edit;
        if (t.Tools.Any(x => x.Name is "Bash" or "PowerShell" && Dotnet().IsMatch(x.Detail))) return Stage.TestBuild;
        return Stage.Explore;
    }

    private static (DateTimeOffset? Start, DateTimeOffset? End) Span(IEnumerable<string> lines)
    {
        DateTimeOffset? min = null, max = null;
        foreach (var line in lines)
        {
            if (!TryParse(line, out var doc)) continue;
            using (doc)
            {
                if (Timestamp(doc.RootElement) is not { } ts) continue;
                if (min is null || ts < min) min = ts;
                if (max is null || ts > max) max = ts;
            }
        }

        return (min, max);
    }

    private static bool TryParse(string line, out JsonDocument doc)
    {
        doc = null!;
        if (string.IsNullOrWhiteSpace(line)) return false;
        try
        {
            doc = JsonDocument.Parse(line);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static DateTimeOffset? Timestamp(JsonElement root) =>
        root.TryGetProperty("timestamp", out var t) && t.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParse(t.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var ts) ? ts : null;

    private static (Dictionary<string, Turn> Turns, List<object> Events, DateTimeOffset? First, DateTimeOffset? Last) ParseMain(IEnumerable<string> lines)
    {
        var turns = new Dictionary<string, Turn>(StringComparer.Ordinal);
        var owner = new Dictionary<string, Turn>(StringComparer.Ordinal);
        var events = new List<object>();
        DateTimeOffset? first = null, last = null;

        foreach (var line in lines)
        {
            if (!TryParse(line, out var doc)) continue;
            using (doc)
            {
                try
                {
                    var root = doc.RootElement;
                    var ts = Timestamp(root);
                    if (ts is { } t)
                    {
                        if (first is null || t < first) first = t;
                        if (last is null || t > last) last = t;
                    }

                    var kind = root.TryGetProperty("type", out var k) ? k.GetString() : null;
                    if (kind == "system" && root.TryGetProperty("subtype", out var st) && st.GetString() == "stop_hook_summary" && ts is { } at)
                    {
                        var blocked = root.TryGetProperty("hookErrors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0;
                        double? ms = null;
                        if (root.TryGetProperty("hookInfos", out var infos) && infos.ValueKind == JsonValueKind.Array && infos.GetArrayLength() > 0
                            && infos[0].TryGetProperty("durationMs", out var d) && d.ValueKind == JsonValueKind.Number)
                        {
                            ms = d.GetDouble();
                        }

                        events.Add(new StopEvent(at, blocked, ms));
                        continue;
                    }

                    if (!root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object) continue;
                    if (kind == "assistant" && message.TryGetProperty("id", out var idEl) && idEl.GetString() is { } id)
                    {
                        if (!turns.TryGetValue(id, out var turn))
                        {
                            turns[id] = turn = new Turn { Id = id, End = ts ?? default };
                            events.Add(turn);
                        }

                        if (ts is { } t2 && t2 > turn.End) turn.End = t2;
                        if (message.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
                        {
                            turn.Model = message.TryGetProperty("model", out var m) ? m.GetString() ?? "unknown" : "unknown";
                            turn.Tokens = RoleBreakdown.ReadTokens(usage);
                            turn.HasUsage = true;
                        }

                        foreach (var block in RoleBreakdown.Blocks(message))
                        {
                            if (!block.TryGetProperty("type", out var bt) || bt.GetString() != "tool_use") continue;
                            var toolId = block.GetProperty("id").GetString()!;
                            if (owner.ContainsKey(toolId)) continue;
                            var name = block.GetProperty("name").GetString()!;
                            owner[toolId] = turn;
                            turn.Tools.Add((toolId, name, Detail(name, block)));
                        }
                    }
                    else if (kind == "user")
                    {
                        foreach (var block in RoleBreakdown.Blocks(message))
                        {
                            if (!block.TryGetProperty("type", out var bt) || bt.GetString() != "tool_result"
                                || !block.TryGetProperty("tool_use_id", out var tid) || tid.GetString() is not { } toolId
                                || !owner.TryGetValue(toolId, out var turn)) continue;
                            if (ts is { } t3 && t3 > turn.End) turn.End = t3;
                            turn.ResultBytes[toolId] = RoleBreakdown.ContentBytes(block);
                        }
                    }
                }
                catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException)
                {
                    // A field with an unexpected shape: skip the line rather than lose a paid run.
                }
            }
        }

        return (turns, events, first, last);
    }

    private static string Detail(string tool, JsonElement block)
    {
        if (!block.TryGetProperty("input", out var input) || input.ValueKind != JsonValueKind.Object) return "";
        var field = tool switch { "Bash" or "PowerShell" => "command", "Agent" => "subagent_type", _ => null };
        return field is not null && input.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    }

    /// <summary>
    /// Reads every run folder under a Claude config <c>projects</c> directory whose name ends in
    /// <c>concordia-bench-&lt;batch&gt;-&lt;task&gt;-&lt;variant&gt;-&lt;run&gt;-app</c>.
    /// </summary>
    public static (List<StageRun> Runs, List<UnparsedRun> Unparsed) ReadAll(string projectsDir)
    {
        var runs = new List<StageRun>();
        var unparsed = new List<UnparsedRun>();
        foreach (var dir in Directory.EnumerateDirectories(projectsDir).Order(StringComparer.Ordinal))
        {
            var m = FolderName().Match(Path.GetFileName(dir));
            if (!m.Success) continue;
            string task = m.Groups["task"].Value, variant = m.Groups["variant"].Value, batch = m.Groups["batch"].Value;
            var run = int.Parse(m.Groups["run"].Value, CultureInfo.InvariantCulture);
            try
            {
                var mains = Directory.EnumerateFiles(dir, "*.jsonl").ToList();
                if (mains.Count != 1) throw new InvalidOperationException($"{mains.Count} main transcripts");
                var transcripts = ReadSession(dir, Path.GetFileNameWithoutExtension(mains[0]));
                var cost = CostState(transcripts[0].Lines) ?? throw new InvalidOperationException("no cost-state line");
                var concordia = variant == "concordia";
                var (wall, rows, gate, wait, gap) = Analyze(concordia, transcripts, cost.Models);
                runs.Add(new StageRun(task, variant, run, batch, wall, cost.Seconds, cost.Models.Sum(x => x.CostUsd), rows, gate, wait, gap));
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or JsonException or KeyNotFoundException)
            {
                unparsed.Add(new UnparsedRun(task, variant, run, batch, e.Message));
            }
        }

        return (runs, unparsed);
    }

    [GeneratedRegex(@"concordia-bench-(?<batch>\d{8}-\d{6})-(?<task>[A-Z]\d+)-(?<variant>[a-z]+)-(?<run>\d+)-app$")]
    private static partial Regex FolderName();

    /// <summary>The main transcript of a session folder and its subagents' (typed by their .meta.json).</summary>
    public static List<TranscriptInput> ReadSession(string projectDir, string sessionId)
    {
        var result = new List<TranscriptInput> { new(RoleBreakdown.Main, File.ReadAllLines(Path.Combine(projectDir, sessionId + ".jsonl"))) };
        var subagents = Path.Combine(projectDir, sessionId, "subagents");
        if (Directory.Exists(subagents))
        {
            foreach (var file in Directory.EnumerateFiles(subagents, "agent-*.jsonl").Order(StringComparer.Ordinal))
            {
                result.Add(new TranscriptInput(RoleBreakdown.AgentType(file[..^".jsonl".Length] + ".meta.json"), File.ReadAllLines(file)));
            }
        }

        return result;
    }

    public static string ToJsonl(StageRun r)
    {
        var sb = new StringBuilder();
        using (var ms = new MemoryStream())
        {
            using (var w = new Utf8JsonWriter(ms))
            {
                w.WriteStartObject();
                w.WriteString("task", r.Task);
                w.WriteString("variant", r.Variant);
                w.WriteNumber("run", r.Run);
                w.WriteString("batch", r.Batch);
                w.WriteNumber("wallSeconds", Math.Round(r.WallSeconds, 1));
                w.WriteNumber("reportedSeconds", Math.Round(r.ReportedSeconds, 1));
                w.WriteNumber("costUsd", Math.Round(r.CostUsd, 4));
                w.WriteNumber("waitSeconds", Math.Round(r.WaitSeconds, 1));
                w.WriteNumber("maxGapPercent", Math.Round(r.MaxGapPercent, 3));
                w.WriteStartObject("gate");
                w.WriteNumber("stops", r.Gate.Stops);
                w.WriteNumber("blocked", r.Gate.Blocked);
                w.WriteNumber("seconds", Math.Round(r.Gate.Seconds, 1));
                w.WriteEndObject();
                w.WriteStartArray("stages");
                foreach (var s in r.Stages)
                {
                    w.WriteStartObject();
                    w.WriteString("stage", s.Stage);
                    w.WriteNumber("wallSeconds", Math.Round(s.WallSeconds, 1));
                    w.WriteNumber("input", s.Input);
                    w.WriteNumber("output", s.Output);
                    w.WriteNumber("cacheRead", s.CacheRead);
                    w.WriteNumber("cacheWrite", s.CacheWrite);
                    w.WriteNumber("costUsd", Math.Round(s.CostUsd, 4));
                    w.WriteNumber("turns", s.Turns);
                    w.WriteNumber("toolCalls", s.ToolCalls);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            sb.Append(Encoding.UTF8.GetString(ms.ToArray()));
        }

        return sb.ToString();
    }

    public static StageRun? FromJsonl(string line)
    {
        using var doc = JsonDocument.Parse(line);
        var r = doc.RootElement;
        if (!r.TryGetProperty("stages", out var stages)) return null;
        var rows = stages.EnumerateArray().Select(s => new StageRow(s.GetProperty("stage").GetString()!, s.GetProperty("wallSeconds").GetDouble(),
            s.GetProperty("input").GetInt64(), s.GetProperty("output").GetInt64(), s.GetProperty("cacheRead").GetInt64(), s.GetProperty("cacheWrite").GetInt64(),
            s.GetProperty("costUsd").GetDouble(), s.GetProperty("turns").GetInt32(), s.GetProperty("toolCalls").GetInt32())).ToList();
        var g = r.GetProperty("gate");
        return new StageRun(r.GetProperty("task").GetString()!, r.GetProperty("variant").GetString()!, r.GetProperty("run").GetInt32(), r.GetProperty("batch").GetString()!,
            r.GetProperty("wallSeconds").GetDouble(), r.GetProperty("reportedSeconds").GetDouble(), r.GetProperty("costUsd").GetDouble(), rows,
            new GateStats(g.GetProperty("stops").GetInt32(), g.GetProperty("blocked").GetInt32(), g.GetProperty("seconds").GetDouble()),
            r.GetProperty("waitSeconds").GetDouble(), r.GetProperty("maxGapPercent").GetDouble());
    }
}

/// <summary>Renders <c>table.md</c> from the per-run stage records.</summary>
static class StageTable
{
    private static readonly (string Name, string Title, string Prefix)[] Sizes =
    [
        ("small", "Small tasks (S01 to S03)", "S"),
        ("large", "Large tasks (L01 to L04)", "L"),
    ];

    public static string Render(IReadOnlyList<StageRun> runs, IReadOnlyList<UnparsedRun> unparsed)
    {
        // The table is a committed file: format numbers the same way on every machine.
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            return RenderCore(runs, unparsed);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static string RenderCore(IReadOnlyList<StageRun> runs, IReadOnlyList<UnparsedRun> unparsed)
    {
        var md = new StringBuilder("# Time, tokens and cost per stage\n\n");
        md.AppendLine("Medians over runs of the same task size and variant; a stage a run did not enter counts as 0 in that run's values, and `Runs` says how many runs entered it. " +
                      "Wall time comes from the transcripts' timestamps (not `duration_s`). A main-session turn's wall time is the time since the previous turn ended; a subagent's is . " +
                      "Background subagents run while the main session works or waits, so stage walls can add up to more than the run's wall time (the `background wait` line is main-session idle time inside a Stop). " +
                      "Cost per stage is each model's reported cost split by price-weighted tokens, an allocation and not a measurement. Share columns are the median of each run's share of that run's total.\n");

        foreach (var (_, title, prefix) in Sizes)
        {
            var group = runs.Where(r => r.Task.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            if (group.Count == 0) continue;
            var concordia = group.Where(r => r.Variant == "concordia").ToList();
            var baseline = group.Where(r => r.Variant == "baseline").ToList();
            md.AppendLine($"## {title}\n");
            md.AppendLine("| Variant | Runs | Median wall (s) | Median tokens | Median cost (USD) |");
            md.AppendLine("| --- | ---: | ---: | ---: | ---: |");
            foreach (var (name, g) in new[] { ("concordia", concordia), ("baseline", baseline) })
            {
                md.AppendLine($"| {name} | {g.Count} | {Median(g.Select(r => r.WallSeconds)):N0} | {Median(g.Select(r => (double)r.Total)):N0} | {Median(g.Select(r => r.CostUsd)):0.00} |");
            }

            md.AppendLine();
            Variant(md, "Concordia", concordia, Stage.ConcordiaOrder);
            Variant(md, "Baseline", baseline, Stage.BaselineOrder);
            Extra(md, concordia, baseline);
            Gate(md, concordia);
        }

        md.AppendLine("## Runs that could not be parsed\n");
        if (unparsed.Count == 0)
        {
            md.AppendLine($"None: all {runs.Count} run folders were read.");
        }
        else
        {
            foreach (var u in unparsed) md.AppendLine($"- {u.Task} {u.Variant} {u.Run} (batch {u.Batch}): {u.Reason}");
        }

        var loose = runs.Where(r => r.MaxGapPercent > 5).ToList();
        md.AppendLine($"\nThe stage token sums match Claude Code's reported `modelUsage` within 5% in {runs.Count - loose.Count} of {runs.Count} runs (largest gap {runs.Select(r => r.MaxGapPercent).DefaultIfEmpty(0).Max():0.0}%). " +
                      (loose.Count == 0 ? "" : "The others have fewer tokens in the transcripts than reported in some category: " + string.Join("; ", loose.Select(r => $"{r.Task} {r.Variant} {r.Run} (batch {r.Batch}, {r.MaxGapPercent:0.0}%)")) + "."));
        return md.ToString();
    }

    private static void Variant(StringBuilder md, string title, List<StageRun> group, string[] order)
    {
        if (group.Count == 0) return;
        md.AppendLine($"### {title}\n");
        md.AppendLine("| Stage | Median wall (s) | Time share | Median tokens | Token share | Input | Output | Cache read | Cache write | Median cost (USD) | Cost share | Median turns | Median tool calls | Runs |");
        md.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var stage in order)
        {
            var present = group.Count(r => r.Stages.Any(s => s.Stage == stage));
            if (present == 0) continue;
            StageRow Get(StageRun r) => r.Stages.FirstOrDefault(s => s.Stage == stage) ?? new StageRow(stage, 0, 0, 0, 0, 0, 0, 0, 0);
            md.AppendLine($"| {stage} | {Median(group.Select(r => Get(r).WallSeconds)):N0} | {Median(group.Select(r => Share(Get(r).WallSeconds, r.WallSeconds))):0}% | " +
                          $"{Median(group.Select(r => (double)Get(r).Total)):N0} | {Median(group.Select(r => Share(Get(r).Total, r.Total))):0}% | " +
                          $"{Median(group.Select(r => (double)Get(r).Input)):N0} | {Median(group.Select(r => (double)Get(r).Output)):N0} | {Median(group.Select(r => (double)Get(r).CacheRead)):N0} | {Median(group.Select(r => (double)Get(r).CacheWrite)):N0} | " +
                          $"{Median(group.Select(r => Get(r).CostUsd)):0.00} | {Median(group.Select(r => Share(Get(r).CostUsd, r.Stages.Sum(s => s.CostUsd)))):0}% | " +
                          $"{Median(group.Select(r => (double)Get(r).Turns)):0.#} | {Median(group.Select(r => (double)Get(r).ToolCalls)):0.#} | {present}/{group.Count} |");
        }

        md.AppendLine($"| background wait (idle main session inside a Stop) | {Median(group.Select(r => r.WaitSeconds)):N0} | {Median(group.Select(r => Share(r.WaitSeconds, r.WallSeconds))):0}% | | | | | | | | | | | |");
        md.AppendLine();
    }

    private static double Share(double part, double whole) => whole <= 0 ? 0 : 100.0 * part / whole;

    private static void Extra(StringBuilder md, List<StageRun> concordia, List<StageRun> baseline)
    {
        if (concordia.Count == 0 || baseline.Count == 0) return;
        md.AppendLine("### Extra cost of concordia over baseline, by stage\n");
        md.AppendLine("Pure additions are the stages a plain session has no counterpart for. The main-work row compares triage, implementation, fixes and final report with the whole baseline run. " +
                      "Medians do not add up exactly, and stages that ran concurrently overlap in wall time, so the last row before the total is the difference between the two medians of the run totals minus the rows above it.\n");
        md.AppendLine("| Part | Cost (USD) | Tokens | Wall (s) |");
        md.AppendLine("| --- | ---: | ---: | ---: |");

        double Cost(StageRun r, IEnumerable<string> stages) => r.Stages.Where(s => stages.Contains(s.Stage)).Sum(s => s.CostUsd);
        double Tok(StageRun r, IEnumerable<string> stages) => r.Stages.Where(s => stages.Contains(s.Stage)).Sum(s => (double)s.Total);
        double Wall(StageRun r, IEnumerable<string> stages) => r.Stages.Where(s => stages.Contains(s.Stage)).Sum(s => s.WallSeconds);

        double sumCost = 0, sumTok = 0, sumWall = 0;
        foreach (var stage in Stage.Additions)
        {
            var c = Median(concordia.Select(r => Cost(r, [stage])));
            var t = Median(concordia.Select(r => Tok(r, [stage])));
            var w = Median(concordia.Select(r => Wall(r, [stage])));
            sumCost += c;
            sumTok += t;
            sumWall += w;
            md.AppendLine($"| + {stage} | {c:+0.00;-0.00;0.00} | {t:+#,0;-#,0;0} | {w:+#,0;-#,0;0} |");
        }

        var mc = Median(concordia.Select(r => Cost(r, Stage.CoreWork))) - Median(baseline.Select(r => r.Stages.Sum(s => s.CostUsd)));
        var mt = Median(concordia.Select(r => Tok(r, Stage.CoreWork))) - Median(baseline.Select(r => (double)r.Total));
        var mw = Median(concordia.Select(r => Wall(r, Stage.CoreWork))) - Median(baseline.Select(r => r.WallSeconds));
        sumCost += mc;
        sumTok += mt;
        sumWall += mw;
        md.AppendLine($"| main work (triage + implementation + fixes + final report) minus baseline run | {mc:+0.00;-0.00;0.00} | {mt:+#,0;-#,0;0} | {mw:+#,0;-#,0;0} |");

        var totalCost = Median(concordia.Select(r => r.Stages.Sum(s => s.CostUsd))) - Median(baseline.Select(r => r.Stages.Sum(s => s.CostUsd)));
        var totalTok = Median(concordia.Select(r => (double)r.Total)) - Median(baseline.Select(r => (double)r.Total));
        var totalWall = Median(concordia.Select(r => r.WallSeconds)) - Median(baseline.Select(r => r.WallSeconds));
        md.AppendLine($"| rounding of medians, and overlap of concurrent stages | {totalCost - sumCost:+0.00;-0.00;0.00} | {totalTok - sumTok:+#,0;-#,0;0} | {totalWall - sumWall:+#,0;-#,0;0} |");
        md.AppendLine($"| **total extra** | **{totalCost:+0.00;-0.00;0.00}** | **{totalTok:+#,0;-#,0;0}** | **{totalWall:+#,0;-#,0;0}** |");
        md.AppendLine();
    }

    private static void Gate(StringBuilder md, List<StageRun> concordia)
    {
        if (concordia.Count == 0) return;
        md.AppendLine("### Gate (Stop hook), concordia runs\n");
        md.AppendLine("| Measure | Value |");
        md.AppendLine("| --- | ---: |");
        md.AppendLine($"| Runs | {concordia.Count} |");
        md.AppendLine($"| Median Stop hook runs per run | {Median(concordia.Select(r => (double)r.Gate.Stops)):0.#} |");
        md.AppendLine($"| Median blocked Stops per run | {Median(concordia.Select(r => (double)r.Gate.Blocked)):0.#} |");
        md.AppendLine($"| Runs with at least one block (retry) | {concordia.Count(r => r.Gate.Blocked > 0)}/{concordia.Count} |");
        md.AppendLine($"| Total blocked Stops | {concordia.Sum(r => r.Gate.Blocked)} |");
        md.AppendLine($"| Median time in the gate (s) | {Median(concordia.Select(r => r.Gate.Seconds)):0.#} |");
        var retried = concordia.Where(r => r.Gate.Blocked > 0).ToList();
        if (retried.Count > 0)
        {
            md.AppendLine($"| Median cost of the retry turns, runs with a block (USD) | {Median(retried.Select(r => r.Stages.Where(s => s.Stage == Stage.Gate).Sum(s => s.CostUsd))):0.00} |");
        }

        md.AppendLine();
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        if (sorted.Count == 0) return 0;
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
