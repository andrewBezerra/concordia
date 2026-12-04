using Concordia.Hook.Cleanup;
using Concordia.Hook.Config;
using Concordia.Hook.Gate;
using Concordia.Hook.Infra;

namespace Concordia.Hook.Commands;

/// <summary>
/// SessionStart: records HEAD for this session and prints one short line of context.
/// Deliberately tiny: Concordia never preloads skills into the session.
/// </summary>
internal static class SessionStartCommand
{
    public static int Run(HookInput input, TextWriter stdout) =>
        Run(input, stdout, Environment.GetEnvironmentVariable("CLAUDE_ENV_FILE"), OperatingSystem.IsWindows());

    internal static int Run(HookInput input, TextWriter stdout, string? envFile, bool windows)
    {
        var tracking = TrackSession(input.SessionId, envFile, windows);

        var repo = Repo.Find(input.WorkingDirectory);
        if (repo is null)
        {
            // A session can start in a folder that holds several repositories: the skills still need the helper.
            stdout.WriteLine($"Concordia is installed. This folder is not a git repository, so nothing is gated here. Concordia helper: \"{HelperPath()}\".{tracking}");
            return 0;
        }

        var settings = ConfigLoader.Load(repo.Root);
        if (settings is null)
        {
            stdout.WriteLine($"Concordia is installed but not configured for this repository (run /concordia:init). Concordia helper: \"{HelperPath()}\".{tracking}");
            return 0;
        }

        if (!settings.Cleanup.Enabled) tracking = "";

        var store = new StateStore(repo);
        var state = store.Load();
        if (input.SessionId is not null)
        {
            // SessionStart also fires on resume and after compaction: the original starting point
            // must survive those, or the work done so far would stop counting as the session's.
            var known = state.SessionHeads.Remove(input.SessionId, out var head);
            state.SessionHeads[input.SessionId] = known ? head! : repo.Head();
            if (!state.SessionBaselines.ContainsKey(input.SessionId))
            {
                state.SessionBaselines[input.SessionId] = ChangeSet.Hashes(repo, ChangeSet.WatchedChanges(repo, settings.Watch));
            }

            // Pinned once, like the head: resuming must not adopt what changed during the session.
            if (!state.SessionConfigs.ContainsKey(input.SessionId))
            {
                state.SessionConfigs[input.SessionId] = ConfigLoader.ReadConfigText(repo.Root) ?? ConfigLoader.NoConfig;
            }

            if (!state.SessionTestCounts.ContainsKey(input.SessionId))
            {
                state.SessionTestCounts[input.SessionId] = TestGuard.Snapshot(repo, settings.TestGuard);
            }
        }

        store.Save(state);

        var gate = !settings.GateEnabled || state.Disabled ? "off" : "on";
        stdout.WriteLine(
            $"Concordia is active (stack: {settings.Stack}, verification gate: {gate}). " +
            $"Concordia helper: \"{HelperPath()}\". Use /concordia:feature or /concordia:fix for code changes.{tracking}");
        return 0;
    }

    /// <summary>
    /// Marks the session's Bash commands, and so everything they start, with <c>CONCORDIA_SESSION</c>: Claude Code
    /// sources <c>CLAUDE_ENV_FILE</c> before each Bash command. Its PowerShell tool does not, so on Windows the
    /// session gets the prefix to put in front of a PowerShell command. Returns that note, or "".
    /// </summary>
    internal static string TrackSession(string? sessionId, string? envFile, bool windows)
    {
        if (string.IsNullOrEmpty(sessionId) || !CleanupCommand.SafeSessionId().IsMatch(sessionId)) return "";

        if (!string.IsNullOrEmpty(envFile))
        {
            try
            {
                File.AppendAllText(envFile, $"export {CleanupPlan.Marker}='{sessionId}'\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Untracked processes are only left alone, as before.
            }
        }

        return windows
            ? $" In the PowerShell tool, begin commands that may leave processes running (build, test, server) with $env:{CleanupPlan.Marker}='{sessionId}'; so Concordia can stop what they leave behind."
            : "";
    }

    /// <summary>Path the agent should call: the launcher script when running as a plugin, else this binary.</summary>
    internal static string HelperPath()
    {
        var pluginRoot = Environment.GetEnvironmentVariable("CLAUDE_PLUGIN_ROOT");
        if (!string.IsNullOrEmpty(pluginRoot)) return GlobSet.Normalize(Path.Combine(pluginRoot, "bin", "concordia-hook"));
        return Environment.ProcessPath ?? "concordia-hook";
    }
}
