using Concordia.Hook.Infra;

namespace Concordia.Hook.Commands;

/// <summary>
/// Two small hooks that keep text out of the main session's output: the user's request is saved by the
/// UserPromptSubmit hook (so the session does not retype it into a file), and a reviewer's final answer is
/// saved by the SubagentStop hook (so the session does not retype that either).
/// </summary>
internal static class SessionFilesCommand
{
    private const string Prefix = "/concordia:";

    public static string RequestFile(Repo repo) => Path.Combine(repo.StateDir, "request.md");

    public static string ReviewsDir(Repo repo) => Path.Combine(repo.StateDir, "reviews");

    /// <summary>UserPromptSubmit: for a /concordia: command, saves what follows the command name and prints where.</summary>
    public static int PromptSubmit(HookInput input, TextWriter stdout)
    {
        var prompt = input.Prompt?.Trim();
        if (string.IsNullOrEmpty(prompt) || !prompt.StartsWith(Prefix, StringComparison.Ordinal)) return 0;
        if (Repo.Find(input.WorkingDirectory) is not { } repo) return 0;

        var space = prompt.IndexOfAny([' ', '\n', '\t']);
        var request = space < 0 ? "" : prompt[(space + 1)..].Trim();
        if (request.Length == 0) return 0;

        Directory.CreateDirectory(repo.StateDir);
        var path = RequestFile(repo);
        File.WriteAllText(path, request);
        stdout.WriteLine(
            $"Concordia saved the user's request, verbatim, to \"{GlobSet.Normalize(path)}\". " +
            "Do not copy it into another file: point the subagents' briefs at this path.");
        return 0;
    }

    /// <summary>SubagentStop: saves the final answer of a reviewer, for <c>review-merge --last</c>.</summary>
    public static int SubagentStop(HookInput input)
    {
        if (input.AgentType is not { } type || !type.EndsWith("reviewer", StringComparison.Ordinal)) return 0;
        if (string.IsNullOrWhiteSpace(input.LastAssistantMessage)) return 0;
        if (Repo.Find(input.WorkingDirectory) is not { } repo) return 0;

        var dir = ReviewsDir(repo);
        Directory.CreateDirectory(dir);
        var name = $"review-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Directory.GetFiles(dir).Length + 1}.json";
        File.WriteAllText(Path.Combine(dir, name), input.LastAssistantMessage);
        return 0;
    }

    /// <summary>Answers saved since the last review-pack, oldest first.</summary>
    public static IReadOnlyList<string> SavedReviews(Repo repo)
    {
        var dir = ReviewsDir(repo);
        if (!Directory.Exists(dir)) return [];
        return Directory.GetFiles(dir, "review-*.json").OrderBy(f => f, StringComparer.Ordinal).ToList();
    }

    /// <summary>A new review round starts: answers of the earlier round must not be merged into it.</summary>
    public static void ClearReviews(Repo repo)
    {
        var dir = ReviewsDir(repo);
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.GetFiles(dir, "review-*.json")) File.Delete(f);
    }
}
