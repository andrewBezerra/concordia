namespace Concordia.Hook.Infra;

/// <summary>Where Concordia keeps what belongs to the user, not to a repository: <c>~/.claude/concordia</c>.</summary>
internal static class UserFolder
{
    public static string Path
    {
        get
        {
            var config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (string.IsNullOrWhiteSpace(config))
            {
                config = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
            }

            return System.IO.Path.Combine(config, "concordia");
        }
    }
}
