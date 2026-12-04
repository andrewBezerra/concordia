using Concordia.Hook.Infra;
using Concordia.Hook.Review;

namespace Concordia.Hook.Commands;

/// <summary>
/// Merges the JSON answers of the reviewer agents into one compact list and a verdict, so the main
/// agent does not spend tokens (or vary between runs) doing it by hand.
/// </summary>
internal static class ReviewMergeCommand
{
    public static int Run(string[] files, string cwd, TextWriter stdout, TextWriter stderr)
    {
        if (files.Contains("--last"))
        {
            // The SubagentStop hook saved each reviewer's final answer; the session never retypes it.
            var saved = Repo.Find(cwd) is { } repo ? SessionFilesCommand.SavedReviews(repo) : [];
            if (saved.Count == 0)
            {
                stderr.WriteLine("concordia-hook review-merge: no reviewer answer was saved since the last review-pack; save the answer to a file and pass it.");
                return 1;
            }

            files = [.. files.Where(f => f != "--last"), .. saved];
        }

        if (files.Length == 0)
        {
            stderr.WriteLine("concordia-hook review-merge: usage: review-merge <file>... | --last");
            return 1;
        }

        var inputs = files.Select(Read).ToList();
        stdout.WriteLine(ReviewMerger.Merge(inputs).Render());
        return 0;
    }

    private static ReviewInput Read(string path)
    {
        try
        {
            return new ReviewInput(path, File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new ReviewInput(path, null);
        }
    }
}
