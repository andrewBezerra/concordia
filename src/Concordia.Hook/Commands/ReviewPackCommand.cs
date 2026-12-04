using System.Text;
using System.Text.Json;
using Concordia.Hook.Config;
using Concordia.Hook.Infra;
using Concordia.Hook.Review;

namespace Concordia.Hook.Commands;

/// <summary>
/// Builds the review package (stats, chosen lenses, diff) as a file, so reviewer agents read one
/// compact artifact instead of re-discovering the change with many tool calls.
/// Prints a JSON summary to stdout.
/// </summary>
internal static class ReviewPackCommand
{
    private const int MaxUntrackedLines = 400;

    /// <summary>Lines of unchanged code around each hunk, so a reviewer sees the enclosing method without opening the file.</summary>
    private const int DefaultContext = 15;

    /// <summary>What the pack falls back to when the diff with the full context does not fit in --max-lines.</summary>
    private const int MinContext = 3;

    public static int Run(string[] args, string cwd, TextWriter stdout, TextWriter stderr)
    {
        var baseRef = Option(args, "--base") ?? "HEAD";
        var maxLines = int.TryParse(Option(args, "--max-lines"), out var parsed) ? parsed : 3000;

        var repo = Repo.Find(cwd);
        if (repo is null)
        {
            stderr.WriteLine("concordia-hook review-pack: not inside a git repository.");
            return 1;
        }

        var settings = ConfigLoader.Load(repo.Root) ?? Settings.From("custom", new ConcordiaConfig());

        var context = int.TryParse(Option(args, "--context"), out var ctx) && ctx >= 0 ? ctx : DefaultContext;
        var diff = repo.Git("diff", "--no-color", $"--unified={context}", baseRef);
        if (!diff.Succeeded)
        {
            stderr.WriteLine($"concordia-hook review-pack: git diff {baseRef} failed: {diff.StdErr.Trim()}");
            return 1;
        }

        var (files, changedLines) = DiffParser.NumStat(repo.Git("diff", "--numstat", baseRef).StdOut);
        var added = DiffParser.AddedLines(diff.StdOut);

        // Untracked files are invisible to git diff; append them as new-file diffs.
        var untrackedDiff = new StringBuilder();
        var untracked = repo.Git("ls-files", "--others", "--exclude-standard", "-z").StdOut
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
        foreach (var file in untracked)
        {
            var full = Path.Combine(repo.Root, file);
            if (!File.Exists(full) || IsBinary(full)) continue;

            var lines = File.ReadAllLines(full);
            files.Add(file);
            changedLines += lines.Length;
            added[file] = lines.ToList();

            untrackedDiff.AppendLine($"diff --git a/{file} b/{file}").AppendLine("new file (untracked)").AppendLine("--- /dev/null").AppendLine($"+++ b/{file}").AppendLine($"@@ -0,0 +1,{Math.Min(lines.Length, MaxUntrackedLines)} @@");
            foreach (var line in lines.Take(MaxUntrackedLines)) untrackedDiff.Append('+').AppendLine(line);
            if (lines.Length > MaxUntrackedLines) untrackedDiff.AppendLine($"\\ ... {lines.Length - MaxUntrackedLines} more line(s) not shown");
        }

        files = files.Select(GlobSet.Normalize).Distinct(StringComparer.Ordinal).ToList();
        var projects = files.Select(f => ProjectOf(repo.Root, f)).Distinct(StringComparer.Ordinal).Count();
        var triage = LensTriage.Evaluate(files, added, changedLines, projects, settings);

        Directory.CreateDirectory(repo.StateDir);
        SessionFilesCommand.ClearReviews(repo);
        var packPath = Path.Combine(repo.StateDir, "review-pack.md");
        var fit = FitDiff(DiffParser.NumberLines(Lines(diff.StdOut + untrackedDiff)), maxLines);
        if (fit.Truncated && context > MinContext)
        {
            // A wide context can push a diff over the limit that the change alone would fit in: try again with the narrow one.
            var narrow = repo.Git("diff", "--no-color", $"--unified={MinContext}", baseRef);
            if (narrow.Succeeded)
            {
                context = MinContext;
                fit = FitDiff(DiffParser.NumberLines(Lines(narrow.StdOut + untrackedDiff)), maxLines);
            }
        }

        File.WriteAllText(packPath, Render(baseRef, files, changedLines, projects, triage, fit, context));

        var summary = new ReviewPackSummary
        {
            Pack = GlobSet.Normalize(packPath),
            Base = baseRef,
            Files = files.Count,
            ChangedLines = changedLines,
            Projects = projects,
            EscalateAll = triage.EscalateAll,
            Reviewer = triage.Reviewer,
            EscalationReasons = triage.EscalationReasons.ToList(),
            Lenses = triage.Lenses.Select(l => new LensHit { Lens = l.Lens, Reasons = l.Reasons.ToList() }).ToList(),
            Truncated = fit.Truncated,
            OmittedLines = fit.OmittedLines,
            OmittedFiles = fit.OmittedFiles,
        };
        if (fit.Truncated)
        {
            stderr.WriteLine(
                $"concordia-hook review-pack: diff truncated at {maxLines} lines; {fit.OmittedLines} line(s) in {fit.OmittedFiles.Count} file(s) are not in the pack " +
                "(listed in the pack and in 'omittedFiles'). Reviewers must read them with git diff, or run again with a larger --max-lines.");
        }

        stdout.WriteLine(JsonSerializer.Serialize(summary, ConcordiaJson.Default.ReviewPackSummary));
        return 0;
    }

    private static string Render(string baseRef, List<string> files, int changedLines, int projects, TriageResult triage, FittedDiff fit, int context)
    {
        var text = new StringBuilder();
        text.AppendLine("# Concordia review pack").AppendLine();
        text.AppendLine($"- Base: `{baseRef}`");
        text.AppendLine($"- Files: {files.Count} · Changed lines: {changedLines} · Projects: {projects}");
        text.AppendLine(triage.EscalateAll
            ? $"- Escalation: all lenses ({string.Join("; ", triage.EscalationReasons)})"
            : "- Escalation: none");
        text.AppendLine($"- Reviewer: {triage.Reviewer}");
        text.AppendLine().AppendLine("## Lenses selected by triage").AppendLine();
        if (triage.Lenses.Count == 0) text.AppendLine("- none (general review only)");
        foreach (var lens in triage.Lenses) text.AppendLine($"- **{lens.Lens}**: {string.Join("; ", lens.Reasons)}");

        text.AppendLine().AppendLine("## Files").AppendLine();
        foreach (var file in files) text.AppendLine($"- {file}");

        text.AppendLine().AppendLine("## Diff").AppendLine();
        text.AppendLine($"> Each line starts with its **line number in the file after the change** (blank for removed lines): report those numbers, not positions in this pack. Hunks carry {context} line(s) of unchanged code around them, so open a file only when you need code further away.");
        text.AppendLine();
        if (fit.Truncated)
        {
            text.AppendLine($"> **DIFF TRUNCATED**: {fit.OmittedLines} line(s) are not in this pack. Files cut or left out (read them with `git diff {baseRef} -- <file>`):");
            foreach (var file in fit.OmittedFiles) text.AppendLine($"> - {file}");
            text.AppendLine();
        }

        text.AppendLine("```diff");
        foreach (var line in fit.Lines) text.AppendLine(line);
        text.AppendLine("```");
        return text.ToString();
    }

    private static List<string> Lines(string diff)
    {
        var lines = diff.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    private sealed record FittedDiff(List<string> Lines, bool Truncated, int OmittedLines, List<string> OmittedFiles);

    /// <summary>Keeps whole files while they fit, so a file is cut in the middle only when it alone is over the limit.</summary>
    private static FittedDiff FitDiff(List<string> lines, int maxLines)
    {
        if (lines.Count <= maxLines) return new FittedDiff(lines, false, 0, []);

        var starts = new List<int>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("diff --git ", StringComparison.Ordinal)) starts.Add(i);
        }

        if (starts.Count == 0 || starts[0] != 0) starts.Insert(0, 0);

        var kept = 0;
        foreach (var boundary in starts.Skip(1).Append(lines.Count))
        {
            if (boundary > maxLines) break;
            kept = boundary;
        }

        if (kept == 0) kept = maxLines;

        var omitted = new List<string>();
        for (var i = 0; i < starts.Count; i++)
        {
            var end = i + 1 < starts.Count ? starts[i + 1] : lines.Count;
            if (end <= kept) continue;
            var name = FileOf(lines[starts[i]]);
            omitted.Add(starts[i] < kept ? $"{name} (cut)" : name);
        }

        return new FittedDiff(lines.Take(kept).ToList(), true, lines.Count - kept, omitted);
    }

    private static string FileOf(string diffHeader)
    {
        var index = diffHeader.LastIndexOf(" b/", StringComparison.Ordinal);
        return index >= 0 ? diffHeader[(index + 3)..] : diffHeader;
    }

    private static string ProjectOf(string root, string relativeFile)
    {
        string[] markers = ["*.csproj", "*.fsproj", "*.vbproj", "package.json", "pyproject.toml", "go.mod", "Cargo.toml"];
        var dir = Path.GetDirectoryName(Path.Combine(root, relativeFile));
        var fullRoot = Path.GetFullPath(root);
        while (!string.IsNullOrEmpty(dir) && Path.GetFullPath(dir).Length >= fullRoot.Length)
        {
            if (Directory.Exists(dir) && markers.Any(m => Directory.EnumerateFiles(dir, m).Any())) return GlobSet.Normalize(Path.GetRelativePath(root, dir));
            dir = Path.GetDirectoryName(dir);
        }

        return ".";
    }

    private static bool IsBinary(string path)
    {
        Span<byte> buffer = stackalloc byte[4096];
        using var stream = File.OpenRead(path);
        var read = stream.Read(buffer);
        return buffer[..read].Contains((byte)0);
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
