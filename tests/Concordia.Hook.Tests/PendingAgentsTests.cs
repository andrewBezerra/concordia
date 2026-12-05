using System.Text.Json;
using Concordia.Hook.Commands;
using Concordia.Hook.Gate;

namespace Concordia.Hook.Tests;

/// <summary>A Stop while background subagents run is not the end of the work: the gate waits for the last one, then runs in full.</summary>
public class PendingAgentsTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);
    // Claude Code writes the angle brackets of a notification as they are.
    private static readonly JsonSerializerOptions Raw = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly string _root = Directory.CreateTempSubdirectory("concordia-pending-").FullName;

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void An_agent_launched_in_the_background_is_pending()
    {
        var path = Transcript(Launch("toolu_1", Now.AddMinutes(-1)));

        Assert.True(PendingAgents.Any(path, Now));
    }

    [Theory]
    [InlineData("completed")]
    [InlineData("failed")]
    [InlineData("killed")]
    public void An_agent_that_reported_is_no_longer_pending(string status)
    {
        var path = Transcript(Launch("toolu_1", Now.AddMinutes(-2)), Notification("toolu_1", status));

        Assert.False(PendingAgents.Any(path, Now));
    }

    [Fact]
    public void One_agent_reporting_leaves_the_other_pending()
    {
        var path = Transcript(Launch("toolu_1", Now.AddMinutes(-2)), Launch("toolu_2", Now.AddMinutes(-2)), Notification("toolu_1", "completed"));

        Assert.True(PendingAgents.Any(path, Now));
    }

    [Fact]
    public void A_launch_older_than_the_limit_does_not_hold_the_gate_off()
    {
        var path = Transcript(Launch("toolu_1", Now - PendingAgents.MaxAge - TimeSpan.FromMinutes(1)));

        Assert.False(PendingAgents.Any(path, Now));
    }

    [Fact]
    public void A_foreground_agent_or_a_tool_result_is_not_pending()
    {
        var foreground = JsonSerializer.Serialize(new { type = "user", toolUseResult = new { status = "completed", agentId = "a1" }, timestamp = Now.ToString("o") });

        Assert.False(PendingAgents.Any(Transcript(foreground), Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("does-not-exist.jsonl")]
    public void Without_a_readable_transcript_nothing_is_pending(string? path) =>
        Assert.False(PendingAgents.Any(path is null || path.Length == 0 ? path : Path.Combine(_root, path), Now));

    [Fact]
    public void A_transcript_that_cannot_be_parsed_leaves_the_gate_on()
    {
        var path = Transcript(Launch("toolu_1", Now.AddMinutes(-1)), "{ not json async_launched");

        Assert.False(PendingAgents.Any(path, Now));
    }

    [Fact]
    public void The_gate_skips_red_tests_while_an_agent_is_pending_and_blocks_once_it_has_reported()
    {
        Git("init", "-q");
        Git("config", "user.email", "test@concordia.local");
        Git("config", "user.name", "Concordia Tests");
        Write("src/App.cs", "class App {}");
        Write("concordia.json", """{ "commands": { "format": "", "build": "echo build ok", "test": "echo 'Failed T.One' && exit 1" }, "watch": ["**/*.cs"] }""");
        Git("add", "-A");
        Git("commit", "-q", "-m", "initial");
        Write("tests/NewTests.cs", "class NewTests {}");

        var launched = Launch("toolu_1", DateTimeOffset.UtcNow.AddSeconds(-5));
        var pending = Transcript(launched);
        Assert.Equal(0, Stop(pending).Code);

        var done = Transcript(launched, Notification("toolu_1", "completed"));
        var (code, stderr) = Stop(done);

        Assert.Equal(StopCommand.Block, code);
        Assert.Contains("tests failed", stderr);
    }

    private (int Code, string StdErr) Stop(string transcript)
    {
        var stderr = new StringWriter();
        var code = StopCommand.Run(new HookInput { Cwd = _root, SessionId = "s", TranscriptPath = transcript }, new StringWriter(), stderr);
        return (code, stderr.ToString());
    }

    private string Transcript(params string[] lines)
    {
        var path = Path.Combine(_root, $"t{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(path, lines);
        return path;
    }

    private static string Launch(string toolUseId, DateTimeOffset at) =>
        JsonSerializer.Serialize(new
        {
            type = "user",
            message = new { role = "user", content = new[] { new { tool_use_id = toolUseId, type = "tool_result", content = "Async agent launched successfully." } } },
            toolUseResult = new { isAsync = true, status = "async_launched", agentId = "a" + toolUseId },
            timestamp = at.ToString("o"),
        });

    private static string Notification(string toolUseId, string status) =>
        JsonSerializer.Serialize(new
        {
            type = "queue-operation",
            operation = "enqueue",
            content = $"<task-notification>\n<task-id>x</task-id>\n<tool-use-id>{toolUseId}</tool-use-id>\n<output-file>f</output-file>\n<status>{status}</status>\n</task-notification>",
        }, Raw);

    private void Write(string relative, string content)
    {
        var full = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private void Git(params string[] args)
    {
        var info = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = _root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(info)!;
        p.WaitForExit();
    }
}
