namespace Concordia.Hook.Review;

internal static class DiffParser
{
    /// <summary>Collects the added lines of a unified diff, grouped by the new file path.</summary>
    public static Dictionary<string, List<string>> AddedLines(string unifiedDiff)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;

        foreach (var raw in unifiedDiff.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.StartsWith("+++ ", StringComparison.Ordinal))
            {
                var path = raw[4..].Trim();
                if (path == "/dev/null")
                {
                    current = null;
                    continue;
                }

                if (path.StartsWith("b/", StringComparison.Ordinal)) path = path[2..];
                if (!result.TryGetValue(path, out current))
                {
                    current = [];
                    result[path] = current;
                }

                continue;
            }

            if (current is not null && raw.StartsWith('+')) current.Add(raw[1..]);
        }

        return result;
    }

    /// <summary>
    /// Rewrites the body of every hunk so each context and added line starts with its line number in the file after the change
    /// (<c>   42|+code</c>); removed lines get a blank number. Reviewers then read real file line numbers off the pack
    /// instead of counting from the hunk header. Headers and anything outside a hunk are kept as they are.
    /// </summary>
    public static List<string> NumberLines(IEnumerable<string> diffLines)
    {
        var result = new List<string>();
        var next = 0;
        var inHunk = false;
        foreach (var line in diffLines)
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                inHunk = false;
                result.Add(line);
                continue;
            }

            if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                var plus = line.IndexOf('+', StringComparison.Ordinal);
                var end = plus < 0 ? -1 : line.IndexOfAny([',', ' '], plus);
                inHunk = plus >= 0 && end > plus && int.TryParse(line.AsSpan(plus + 1, end - plus - 1), out next);
                result.Add(line);
                continue;
            }

            // "\ No newline at end of file" belongs to the line before it and has no number.
            if (!inHunk || line.StartsWith('\\'))
            {
                result.Add(line);
                continue;
            }

            result.Add(line.StartsWith('-') ? $"     |{line}" : $"{next++,5}|{line}");
        }

        return result;
    }

    /// <summary>Sums added + deleted lines from <c>git diff --numstat</c>; binary files count as zero.</summary>
    public static (List<string> Files, int ChangedLines) NumStat(string numstat)
    {
        var files = new List<string>();
        var changed = 0;
        foreach (var line in numstat.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length < 3) continue;
            if (int.TryParse(parts[0], out var added)) changed += added;
            if (int.TryParse(parts[1], out var deleted)) changed += deleted;
            files.Add(parts[^1]);
        }

        return (files, changed);
    }
}
