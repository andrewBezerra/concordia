using System.Globalization;
using System.Text;
using System.Text.Json;

// Per-role token accounting for `--roles` runs. Included by run.cs (`#:include`) and compiled by
// tests/Concordia.Hook.Tests, so it has no top-level statements.
//
// Why transcripts and not only the stream: in `--output-format stream-json --verbose` the assistant
// messages of subagents are not streamed at all, and the streamed `usage.output_tokens` of the main
// session is a placeholder (1-3). Claude Code writes the final usage of every message, and every
// subagent's own conversation, to its session transcript (`<session>.jsonl` and
// `<session>/subagents/agent-*.jsonl` with a `.meta.json` that names the subagent type). The stream
// supplies the `result` line (modelUsage, the totals every role sum is checked against).

/// <summary>Tokens per model as reported by Claude Code (<c>modelUsage</c>); subagents on another model show up here.</summary>
sealed record ModelUsage(string Model, long InputTokens, long OutputTokens, long CacheReadTokens, long CacheWriteTokens, double CostUsd)
{
    public long Total => InputTokens + OutputTokens + CacheReadTokens + CacheWriteTokens;
}

readonly record struct Tokens(long Input, long Output, long CacheRead, long CacheWrite, long CacheWrite1h)
{
    public long Total => Input + Output + CacheRead + CacheWrite;

    public static Tokens operator +(Tokens a, Tokens b) =>
        new(a.Input + b.Input, a.Output + b.Output, a.CacheRead + b.CacheRead, a.CacheWrite + b.CacheWrite, a.CacheWrite1h + b.CacheWrite1h);

    /// <summary>
    /// Relative price units, in input-token equivalents: output 5x, cache read 0.1x, cache write 1.25x
    /// (2x for the 1 hour cache). Used only to split a model's reported cost between roles.
    /// </summary>
    public double Units => Input + 5.0 * Output + 0.1 * CacheRead + 1.25 * (CacheWrite - CacheWrite1h) + 2.0 * CacheWrite1h;
}

readonly record struct ToolStat(int Calls, long ResultBytes);

/// <summary>One transcript: the role it belongs to ("main" or the subagent type from the .meta.json) and its lines.</summary>
sealed record TranscriptInput(string Role, IReadOnlyList<string> Lines);

sealed class RoleUsage(string role)
{
    public string Role { get; } = role;
    public int Agents { get; set; }
    public int Messages { get; set; }
    public Dictionary<string, Tokens> ByModel { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ToolStat> Tools { get; } = new(StringComparer.Ordinal);
    public double CostUsd { get; set; }

    public Tokens Tokens => ByModel.Values.Aggregate(default(Tokens), (a, b) => a + b);
}

sealed record RoleCheck(long RoleTotal, long ModelUsageTotal, double TotalGapPercent, double MaxGapPercent);

sealed record RoleReport(IReadOnlyList<RoleUsage> Roles, RoleCheck Check);

static class RoleBreakdown
{
    public const string Main = "main";

    /// <summary>Folds the main session and every subagent transcript into one usage record per role.</summary>
    public static RoleReport Build(IEnumerable<TranscriptInput> transcripts, IReadOnlyList<ModelUsage> modelUsage)
    {
        var roles = new Dictionary<string, RoleUsage>(StringComparer.Ordinal);
        foreach (var t in transcripts)
        {
            if (!roles.TryGetValue(t.Role, out var role)) roles[t.Role] = role = new RoleUsage(t.Role);
            role.Agents++;
            ParseInto(role, t.Lines);
        }

        AllocateCost(roles.Values, modelUsage);
        var list = roles.Values.OrderByDescending(r => r.Tokens.Total).ToList();
        return new RoleReport(list, Check(list, modelUsage));
    }

    /// <summary>
    /// Reads one transcript. A message shows up once per content block with the same id, so usage is taken
    /// once per message id (the last line wins: earlier lines of a message can carry a partial output count)
    /// and a tool call once per tool_use id.
    /// </summary>
    public static void ParseInto(RoleUsage role, IEnumerable<string> lines)
    {
        var usageById = new Dictionary<string, (string Model, Tokens Tokens)>(StringComparer.Ordinal);
        var toolNameById = new Dictionary<string, string>(StringComparer.Ordinal);
        var resultBytes = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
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
                try
                {
                    ParseLine(doc.RootElement, usageById, toolNameById, resultBytes);
                }
                catch (InvalidOperationException)
                {
                    // A field with an unexpected JSON type: skip the line rather than lose a paid run.
                }
            }
        }

        FoldInto(role, usageById, toolNameById, resultBytes);
    }

    private static void ParseLine(JsonElement root, Dictionary<string, (string Model, Tokens Tokens)> usageById,
        Dictionary<string, string> toolNameById, Dictionary<string, long> resultBytes)
    {
        {
            {
                if (!root.TryGetProperty("type", out var type) || !root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object) return;
                var kind = type.GetString();

                if (kind == "assistant")
                {
                    if (message.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object && message.TryGetProperty("id", out var id) && id.GetString() is { } messageId)
                    {
                        var model = message.TryGetProperty("model", out var m) ? m.GetString() ?? "unknown" : "unknown";
                        usageById[messageId] = (model, ReadTokens(usage));
                    }

                    foreach (var block in Blocks(message))
                    {
                        if (block.TryGetProperty("type", out var bt) && bt.GetString() == "tool_use"
                            && block.TryGetProperty("id", out var tid) && tid.GetString() is { } toolId && block.TryGetProperty("name", out var tn) && tn.GetString() is { } name)
                        {
                            toolNameById[toolId] = name;
                        }
                    }
                }
                else if (kind == "user")
                {
                    foreach (var block in Blocks(message))
                    {
                        if (block.TryGetProperty("type", out var bt) && bt.GetString() == "tool_result"
                            && block.TryGetProperty("tool_use_id", out var tid) && tid.GetString() is { } toolId)
                        {
                            resultBytes[toolId] = ContentBytes(block);
                        }
                    }
                }
            }
        }
    }

    private static void FoldInto(RoleUsage role, Dictionary<string, (string Model, Tokens Tokens)> usageById,
        Dictionary<string, string> toolNameById, Dictionary<string, long> resultBytes)
    {
        role.Messages += usageById.Count;
        foreach (var (model, tokens) in usageById.Values)
        {
            role.ByModel[model] = role.ByModel.TryGetValue(model, out var current) ? current + tokens : tokens;
        }

        foreach (var (toolId, name) in toolNameById)
        {
            var bytes = resultBytes.GetValueOrDefault(toolId);
            var current = role.Tools.GetValueOrDefault(name);
            role.Tools[name] = new ToolStat(current.Calls + 1, current.ResultBytes + bytes);
        }
    }

    internal static Tokens ReadTokens(JsonElement usage)
    {
        long Num(string name) => usage.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;
        long oneHour = usage.TryGetProperty("cache_creation", out var cc) && cc.ValueKind == JsonValueKind.Object
                       && cc.TryGetProperty("ephemeral_1h_input_tokens", out var h) && h.ValueKind == JsonValueKind.Number ? h.GetInt64() : 0;
        return new Tokens(Num("input_tokens"), Num("output_tokens"), Num("cache_read_input_tokens"), Num("cache_creation_input_tokens"), oneHour);
    }

    internal static IEnumerable<JsonElement> Blocks(JsonElement message) =>
        message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array ? content.EnumerateArray() : [];

    /// <summary>Size in UTF-8 bytes of a tool result's text (string or text blocks); other blocks, such as images, count their base64 length.</summary>
    internal static long ContentBytes(JsonElement toolResult)
    {
        if (!toolResult.TryGetProperty("content", out var content)) return 0;
        if (content.ValueKind == JsonValueKind.String) return Encoding.UTF8.GetByteCount(content.GetString() ?? string.Empty);
        if (content.ValueKind != JsonValueKind.Array) return 0;

        long total = 0;
        foreach (var part in content.EnumerateArray())
        {
            if (part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String) total += Encoding.UTF8.GetByteCount(text.GetString() ?? string.Empty);
            else if (part.TryGetProperty("source", out var source) && source.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.String) total += data.GetString()!.Length;
        }

        return total;
    }

    /// <summary>
    /// Claude Code reports cost per model, not per message. Each model's reported cost is split between
    /// roles by price-weighted tokens, so the role costs add up to the reported total. It is an allocation, not a measurement.
    /// </summary>
    internal static void AllocateCost(IEnumerable<RoleUsage> roles, IReadOnlyList<ModelUsage> modelUsage)
    {
        var all = roles.ToList();
        foreach (var model in modelUsage)
        {
            var units = all.Sum(r => r.ByModel.TryGetValue(model.Model, out var t) ? t.Units : 0);
            if (units <= 0) continue;
            foreach (var r in all.Where(r => r.ByModel.ContainsKey(model.Model)))
            {
                r.CostUsd += model.CostUsd * r.ByModel[model.Model].Units / units;
            }
        }
    }

    internal static RoleCheck Check(IReadOnlyList<RoleUsage> roles, IReadOnlyList<ModelUsage> modelUsage)
    {
        var sum = roles.Aggregate(default(Tokens), (a, r) => a + r.Tokens);
        var reported = new Tokens(modelUsage.Sum(m => m.InputTokens), modelUsage.Sum(m => m.OutputTokens),
            modelUsage.Sum(m => m.CacheReadTokens), modelUsage.Sum(m => m.CacheWriteTokens), 0);

        static double Gap(long actual, long expected) =>
            expected == 0 ? (actual == 0 ? 0 : 100) : Math.Abs(actual - expected) * 100.0 / expected;

        var max = new[]
        {
            Gap(sum.Input, reported.Input), Gap(sum.Output, reported.Output),
            Gap(sum.CacheRead, reported.CacheRead), Gap(sum.CacheWrite, reported.CacheWrite),
        }.Max();
        return new RoleCheck(sum.Total, reported.Total, Gap(sum.Total, reported.Total), max);
    }

    /// <summary>
    /// Finds a session's transcripts under a Claude config directory: the main one
    /// (<c>projects/*/SESSION.jsonl</c>) and each subagent's (<c>projects/*/SESSION/subagents/agent-*.jsonl</c>,
    /// typed by the <c>agentType</c> of its <c>.meta.json</c>). Returns an empty list when the session is not found.
    /// </summary>
    public static IReadOnlyList<TranscriptInput> ReadTranscripts(string configDir, string sessionId)
    {
        var result = new List<TranscriptInput>();
        var projects = Path.Combine(configDir, "projects");
        if (!Directory.Exists(projects)) return result;

        foreach (var project in Directory.EnumerateDirectories(projects))
        {
            var main = Path.Combine(project, sessionId + ".jsonl");
            if (!File.Exists(main)) continue;

            result.Add(new TranscriptInput(Main, File.ReadAllLines(main)));
            var subagents = Path.Combine(project, sessionId, "subagents");
            if (Directory.Exists(subagents))
            {
                foreach (var file in Directory.EnumerateFiles(subagents, "agent-*.jsonl").Order(StringComparer.Ordinal))
                {
                    result.Add(new TranscriptInput(AgentType(file[..^".jsonl".Length] + ".meta.json"), File.ReadAllLines(file)));
                }
            }

            break;
        }

        return result;
    }

    internal static string AgentType(string metaPath)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(metaPath));
            return doc.RootElement.TryGetProperty("agentType", out var t) && t.GetString() is { Length: > 0 } type ? type : "unknown";
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return "unknown";
        }
    }

    /// <summary>The last <c>result</c> line of a stream-json stream, or null.</summary>
    public static string? ResultLine(IEnumerable<string> streamLines) =>
        streamLines.LastOrDefault(l => l.StartsWith('{') && l.Contains("\"type\":\"result\"", StringComparison.Ordinal));

    /// <summary>The session id of the first of the stream's opening lines that has one.</summary>
    public static string? SessionId(IEnumerable<string> streamLines)
    {
        foreach (var line in streamLines.Take(5))
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (doc.RootElement.TryGetProperty("session_id", out var s) && s.ValueKind == JsonValueKind.String) return s.GetString();
            }
            catch (JsonException)
            {
            }
        }

        return null;
    }

    /// <summary>Groups subagent types into the table's rows: the three Concordia agents by name, everything else as "other".</summary>
    public static string TableRole(string role) => role switch
    {
        Main or "concordia:planner" or "concordia:test-author" or "concordia:reviewer" => role,
        _ => "other",
    };
}

/// <summary>Renders the per-role table (<c>--roles-table</c>) from the <c>runs.jsonl</c> lines written by <c>--roles</c>.</summary>
static class RoleTable
{
    private static readonly string[] Rows = ["main", "concordia:planner", "concordia:test-author", "concordia:reviewer", "other"];

    private sealed record RunRoles(string Task, string Variant, double CostUsd, long Total, Dictionary<string, RowTotals> Rows, double MaxGapPercent);

    private sealed class RowTotals
    {
        public long Input, Output, CacheRead, CacheWrite, Total;
        public double Cost;
        public Dictionary<string, ToolStat> Tools { get; } = new(StringComparer.Ordinal);
    }

    public static string Render(IEnumerable<string> runsJsonl)
    {
        // The table is a committed file: format numbers the same way on every machine.
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            return RenderCore(runsJsonl);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static string RenderCore(IEnumerable<string> runsJsonl)
    {
        var runs = runsJsonl.Where(l => !string.IsNullOrWhiteSpace(l)).Select(Read).Where(r => r is not null).Select(r => r!).ToList();
        var md = new StringBuilder("# Tokens and cost per role\n\n");
        md.AppendLine("Medians over runs. A run's role is `main` (the session itself), one of the three Concordia subagents, or `other` (any other subagent type). Cost per role is an allocation of each model's reported cost by price-weighted tokens, not a measurement. Share is the median of each run's share of that run's total tokens.\n");

        foreach (var (task, variant) in runs.Select(r => (r.Task, r.Variant)).Distinct().Order())
        {
            var group = runs.Where(r => r.Task == task && r.Variant == variant).ToList();
            md.AppendLine($"## {task}, {variant} ({group.Count} runs, median total {Median(group.Select(r => (double)r.Total)):N0} tokens, median cost ${Median(group.Select(r => r.CostUsd)):0.00}, worst role-sum gap {group.Max(r => r.MaxGapPercent):0.00}%)\n");
            md.AppendLine("| Role | Median tokens | Share | Input | Output | Cache read | Cache write | Median cost (USD) | Runs present |");
            md.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
            foreach (var row in Rows)
            {
                RowTotals Get(RunRoles r) => r.Rows.GetValueOrDefault(row) ?? new RowTotals();
                var present = group.Count(r => r.Rows.ContainsKey(row));
                md.AppendLine($"| {row} | {Median(group.Select(r => (double)Get(r).Total)):N0} | {Median(group.Select(r => r.Total == 0 ? 0 : 100.0 * Get(r).Total / r.Total)):0}% | " +
                              $"{Median(group.Select(r => (double)Get(r).Input)):N0} | {Median(group.Select(r => (double)Get(r).Output)):N0} | {Median(group.Select(r => (double)Get(r).CacheRead)):N0} | {Median(group.Select(r => (double)Get(r).CacheWrite)):N0} | " +
                              $"{Median(group.Select(r => Get(r).Cost)):0.00} | {present}/{group.Count} |");
            }

            md.AppendLine("\nTop tools by result bytes (mean per run; calls in parentheses):\n");
            foreach (var row in Rows)
            {
                var tools = new Dictionary<string, ToolStat>(StringComparer.Ordinal);
                foreach (var r in group)
                foreach (var (name, stat) in r.Rows.GetValueOrDefault(row)?.Tools ?? [])
                {
                    var c = tools.GetValueOrDefault(name);
                    tools[name] = new ToolStat(c.Calls + stat.Calls, c.ResultBytes + stat.ResultBytes);
                }

                var top = tools.OrderByDescending(t => t.Value.ResultBytes).Take(3)
                    .Select(t => $"{t.Key} {t.Value.ResultBytes / group.Count / 1024.0:0.0} KB ({t.Value.Calls / (double)group.Count:0.#})");
                md.AppendLine($"- {row}: {(tools.Count == 0 ? "no tool calls" : string.Join(", ", top))}");
            }

            md.AppendLine();
        }

        return md.ToString();
    }

    private static RunRoles? Read(string line)
    {
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        if (!root.TryGetProperty("roles", out var roles) || roles.ValueKind != JsonValueKind.Array) return null;

        var rows = new Dictionary<string, RowTotals>(StringComparer.Ordinal);
        foreach (var role in roles.EnumerateArray())
        {
            var row = RoleBreakdown.TableRole(role.GetProperty("role").GetString()!);
            if (!rows.TryGetValue(row, out var t)) rows[row] = t = new RowTotals();
            t.Input += role.GetProperty("input").GetInt64();
            t.Output += role.GetProperty("output").GetInt64();
            t.CacheRead += role.GetProperty("cacheRead").GetInt64();
            t.CacheWrite += role.GetProperty("cacheWrite").GetInt64();
            t.Total += role.GetProperty("total").GetInt64();
            t.Cost += role.GetProperty("costUsdEstimated").GetDouble();
            foreach (var tool in role.GetProperty("tools").EnumerateObject())
            {
                var c = t.Tools.GetValueOrDefault(tool.Name);
                t.Tools[tool.Name] = new ToolStat(c.Calls + tool.Value.GetProperty("calls").GetInt32(), c.ResultBytes + tool.Value.GetProperty("resultBytes").GetInt64());
            }
        }

        return new RunRoles(root.GetProperty("task").GetString()!, root.TryGetProperty("variant", out var v) ? v.GetString() ?? "" : "", root.GetProperty("costUsd").GetDouble(), root.GetProperty("tokens").GetProperty("total").GetInt64(),
            rows, root.GetProperty("roleCheck").GetProperty("maxGapPercent").GetDouble());
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        if (sorted.Count == 0) return 0;
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
