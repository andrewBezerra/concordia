using System.Text.Json;
using System.Text.RegularExpressions;

namespace Concordia.Hook.Infra;

/// <summary>
/// The two things the SubagentStop hook needs from a subagent's transcript (JSON lines): the brief it was given (its
/// first user message) and the report it handed back through the hand-back tool, if it used it.
/// </summary>
internal sealed partial class SubagentTranscript
{
    private const string HandBackTool = "SubagentHandback";
    private const string PackFile = "review-pack.md";

    private SubagentTranscript(string? brief, string? handBack)
    {
        Brief = brief;
        HandBack = handBack;
    }

    public string? Brief { get; }

    /// <summary>The message of the last hand-back call, or null when the agent answered in plain text.</summary>
    public string? HandBack { get; }

    /// <summary>A path ending in review-pack.md: quoted (it may hold spaces) or bare.</summary>
    [GeneratedRegex("""["'`]([^"'`\r\n]*review-pack\.md)["'`]|(\S*review-pack\.md)""", RegexOptions.CultureInvariant)]
    private static partial Regex PackPath();

    [GeneratedRegex(@"^/([a-zA-Z])/")]
    private static partial Regex GitBashDrive();

    /// <summary>Reads the transcript; null when there is none or it cannot be read. Malformed lines are skipped.</summary>
    public static SubagentTranscript? Read(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;

        string? brief = null;
        string? handBack = null;
        try
        {
            foreach (var line in File.ReadLines(path))
            {
                // Only two kinds of line matter; skip the parse of the rest, which may be large.
                var maybeBrief = brief is null && line.Contains("\"user\"", StringComparison.Ordinal);
                var maybeHandBack = line.Contains(HandBackTool, StringComparison.Ordinal);
                if (!maybeBrief && !maybeHandBack) continue;

                try
                {
                    using var doc = JsonDocument.Parse(line);
                    if (doc.RootElement.ValueKind != JsonValueKind.Object) continue;
                    if (!doc.RootElement.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object) continue;
                    var role = message.TryGetProperty("role", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;

                    if (maybeBrief && role == "user") brief = Text(message);
                    if (maybeHandBack && role == "assistant") handBack = HandBackMessage(message) ?? handBack;
                }
                catch (JsonException)
                {
                    // A torn or foreign line: skip it.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return new SubagentTranscript(brief, handBack);
    }

    /// <summary>
    /// The state directory of the review pack the brief cites, when the pack exists there and that directory belongs to
    /// the repository of <paramref name="cwd"/>: its own, or that of a worktree of the same repository. Relative paths are
    /// taken from <paramref name="cwd"/>.
    /// </summary>
    public string? PackStateDir(string cwd)
    {
        if (Brief is null || Repo.Find(cwd) is not { } repo) return null;
        var commonGitDir = CommonGitDir(repo.GitDir);

        foreach (Match match in PackPath().Matches(Brief))
        {
            var cited = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            if (OperatingSystem.IsWindows()) cited = GitBashDrive().Replace(cited, "$1:/");

            string full;
            try
            {
                full = Path.GetFullPath(cited, cwd);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (Path.GetFileName(full) != PackFile || !File.Exists(full)) continue;
            var dir = Path.GetDirectoryName(full);
            var gitDir = dir is null ? null : Path.GetDirectoryName(dir);
            if (gitDir is null || !full.Equals(Path.Combine(new Repo("", gitDir).StateDir, PackFile), PathComparison)) continue;

            // The repository's own git directory, or <common>/worktrees/<name> of one of its linked worktrees.
            var parent = Path.GetDirectoryName(gitDir);
            var ofThisRepo = SamePath(gitDir, commonGitDir)
                || (parent is not null && Path.GetFileName(parent) == "worktrees" && SamePath(Path.GetDirectoryName(parent), commonGitDir));
            if (ofThisRepo) return dir;
        }

        return null;
    }

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool SamePath(string? a, string? b) =>
        a is not null && b is not null
        && Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), PathComparison);

    /// <summary>The main git directory: a linked worktree's git directory names it in its <c>commondir</c> file.</summary>
    private static string CommonGitDir(string gitDir)
    {
        var commonDirFile = Path.Combine(gitDir, "commondir");
        try
        {
            if (File.Exists(commonDirFile)) return Path.GetFullPath(File.ReadAllText(commonDirFile).Trim(), gitDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Treat it as the main one.
        }

        // Without the file (a test fixture, an old git), the shape of the path tells.
        var parent = Path.GetDirectoryName(gitDir);
        return parent is not null && Path.GetFileName(parent) == "worktrees" ? Path.GetDirectoryName(parent) ?? gitDir : gitDir;
    }

    private static string? Text(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content)) return null;
        if (content.ValueKind == JsonValueKind.String) return content.GetString();
        if (content.ValueKind != JsonValueKind.Array) return null;

        var parts = new List<string>();
        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind == JsonValueKind.Object
                && block.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == "text"
                && block.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
            {
                parts.Add(text.GetString()!);
            }
        }

        return parts.Count == 0 ? null : string.Join('\n', parts);
    }

    private static string? HandBackMessage(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) return null;

        string? found = null;
        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind == JsonValueKind.Object
                && block.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == "tool_use"
                && block.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == HandBackTool
                && block.TryGetProperty("input", out var input) && input.ValueKind == JsonValueKind.Object
                && input.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
            {
                found = m.GetString();
            }
        }

        return found;
    }
}
