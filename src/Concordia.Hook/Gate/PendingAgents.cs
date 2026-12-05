using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Concordia.Hook.Gate;

/// <summary>
/// Tells whether the session still has background subagents running. A Stop with agents pending is not the end of the
/// work: the session is woken again when each one reports, and the final Stop runs the whole gate. Verifying earlier only
/// meets the red tests that the test-author wrote on purpose, blocks, and wakes the session to say "expected".
/// </summary>
internal static partial class PendingAgents
{
    /// <summary>A launch older than this no longer counts, so an agent that died without reporting cannot switch the gate off for good.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);

    [GeneratedRegex(@"<tool-use-id>(?<id>[^<]+)</tool-use-id>.*?<status>(?<status>[a-z_]+)</status>", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Notification();

    public static bool Any(string? transcriptPath, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(transcriptPath) || !File.Exists(transcriptPath)) return false;

        try
        {
            var launched = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
            using var stream = new FileStream(transcriptPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                if (line.Contains("async_launched", StringComparison.Ordinal)) Launch(line, launched);
                else if (line.Contains("<task-notification>", StringComparison.Ordinal)) Report(line, launched);
            }

            return launched.Values.Any(at => now - at <= MaxAge);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable transcript: verify as usual. Failing open here would skip the gate.
            return false;
        }
    }

    private static void Launch(string line, Dictionary<string, DateTimeOffset> launched)
    {
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        if (!root.TryGetProperty("toolUseResult", out var result) || result.ValueKind != JsonValueKind.Object) return;
        if (!result.TryGetProperty("status", out var status) || status.GetString() != "async_launched") return;
        if (!result.TryGetProperty("agentId", out _)) return;
        if (!root.TryGetProperty("message", out var message) || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) return;

        var at = root.TryGetProperty("timestamp", out var stamp) && DateTimeOffset.TryParse(stamp.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : DateTimeOffset.UtcNow;
        foreach (var block in content.EnumerateArray())
        {
            if (block.TryGetProperty("tool_use_id", out var id) && id.GetString() is { } key) launched[key] = at;
        }
    }

    private static void Report(string line, Dictionary<string, DateTimeOffset> launched)
    {
        // The text sits inside a JSON string, so its line breaks are escaped; the pattern does not depend on them.
        foreach (Match match in Notification().Matches(line))
        {
            if (match.Groups["status"].Value is "completed" or "failed" or "killed" or "cancelled") launched.Remove(match.Groups["id"].Value);
        }
    }
}
