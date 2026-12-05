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
    public static int PromptSubmit(HookInput input, TextWriter stdout) => PromptSubmit(input, stdout, UserFolder.Path);

    /// <summary>
    /// Inside a repository the request goes to its state directory. A session may start outside one (a parent folder of
    /// several repositories), so there it goes to <paramref name="userDir"/>/requests, one file per request.
    /// </summary>
    public static int PromptSubmit(HookInput input, TextWriter stdout, string userDir)
    {
        var prompt = input.Prompt?.Trim();
        if (string.IsNullOrEmpty(prompt) || !prompt.StartsWith(Prefix, StringComparison.Ordinal)) return 0;

        var space = prompt.IndexOfAny([' ', '\n', '\t']);
        var request = space < 0 ? "" : prompt[(space + 1)..].Trim();
        if (request.Length == 0) return 0;

        string path;
        if (Repo.Find(input.WorkingDirectory) is { } repo)
        {
            Directory.CreateDirectory(repo.StateDir);
            path = RequestFile(repo);
        }
        else
        {
            var dir = Path.Combine(userDir, "requests");
            Directory.CreateDirectory(dir);
            // One file per session, replaced by the next request, as request.md is in a repository.
            var session = string.Concat((input.SessionId ?? "").Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').Take(64));
            path = Path.Combine(dir, session.Length > 0 ? $"request-{session}.md" : $"request-{DateTime.UtcNow:yyyyMMddHHmmssfff}.md");
        }

        File.WriteAllText(path, request);
        stdout.WriteLine(
            $"Concordia saved the user's request, verbatim, to \"{GlobSet.Normalize(path)}\". " +
            "Do not copy it into another file: point the subagents' briefs at this path.");
        return 0;
    }

    /// <summary>
    /// SubagentStop: saves the final answer of a reviewer, for <c>review-merge --last</c>. An answer handed back through
    /// the hand-back tool is not in <c>last_assistant_message</c> (that holds only text), so it is read from the agent's
    /// transcript. It is saved next to the pack the reviewer was given, which may be in another worktree than the
    /// session's directory; without a pack in the brief, in the repository of the session's directory.
    /// </summary>
    public static int SubagentStop(HookInput input)
    {
        if (input.AgentType is not { } type || !type.EndsWith("reviewer", StringComparison.Ordinal)) return 0;

        var transcript = SubagentTranscript.Read(input.AgentTranscriptPath);
        var answer = transcript?.HandBack ?? input.LastAssistantMessage;
        if (string.IsNullOrWhiteSpace(answer)) return 0;

        var stateDir = transcript?.PackStateDir(input.WorkingDirectory) ?? Repo.Find(input.WorkingDirectory)?.StateDir;
        if (stateDir is null) return 0;

        var dir = Path.Combine(stateDir, "reviews");
        Directory.CreateDirectory(dir);
        var name = $"review-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Directory.GetFiles(dir).Length + 1}.json";
        File.WriteAllText(Path.Combine(dir, name), answer);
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
