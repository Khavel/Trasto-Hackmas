using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Trasto.Local;
using Xunit;

namespace Trasto.Tests;

public sealed class AgentSignalTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("trasto-events-").FullName;
    public void Dispose() => Directory.Delete(folder, true);

    static List<Activity> Receive(Agent agent, string content, bool hook = true)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        List<Activity> result = [];
        AgentSignal.Consume(stream, agent, hook, result.Add);
        return result;
    }

    [Theory]
    [InlineData("Claude", "UserPromptSubmit", "Started")]
    [InlineData("Codex", "UserPromptSubmit", "Started")]
    [InlineData("Claude", "Stop", "Finished")]
    [InlineData("Codex", "Stop", "Finished")]
    [InlineData("Codex", "PermissionRequest", "Waiting")]
    [InlineData("Claude", "PermissionRequest", "Waiting")]
    [InlineData("Claude", "StopFailure", "Failed")]
    [InlineData("Claude", "Interrupt", "Interrupted")]
    [InlineData("Codex", "Interrupt", "Interrupted")]
    public void AcceptsSingleMultilineHook(string agent, string name, string expected)
    {
        var input = "{\n  \"hook_event_name\": \"" + name + "\"\n}\n";
        Assert.Equal(expected, Assert.Single(Receive(Enum.Parse<Agent>(agent), input)).ToString());
    }

    [Fact]
    public void OnlyPermissionPromptsRequireAttention()
    {
        Assert.Empty(Receive(Agent.Claude, """{"hook_event_name":"Notification","notification_type":"idle_prompt"}"""));
        Assert.Equal(Activity.Waiting, Assert.Single(Receive(Agent.Claude,
            """{"hook_event_name":"Notification","notification_type":"permission_prompt"}""")));
    }

    [Fact]
    public void IgnoresMessagesAndResynchronizesAfterOversizedOrMalformedLines()
    {
        string input = """
            {"type":"turn.started"}
            {"type":"item.completed","item":{"text":"turn.completed"}}
            {"type":"turn.completed","type":"turn.failed"}
            bad json
            {"type":"error"}
            """ + "\r\n" + new string(' ', 1024 * 1024) + "{\"type\":\"turn.completed\"}\n" +
            "{\"type\":\"turn.failed\"}\n\n{\"type\":\"turn.completed\"}";
        Assert.Equal([Activity.Started, Activity.Failed, Activity.Finished], Receive(Agent.Codex, input, false));
        Assert.Empty(Receive(Agent.Claude, input, false));
    }

    [Fact]
    public void RequiresExplicitClaudeResult()
    {
        string input = """
            {"type":"system","subtype":"init"}
            {"type":"assistant"}
            {"type":"result","subtype":"success"}
            {"type":"result","subtype":"success","is_error":true}
            {"type":"result","subtype":"success","is_error":false}
            """;
        Assert.Equal([Activity.Started, Activity.Failed, Activity.Finished], Receive(Agent.Claude, input, false));
        Assert.Empty(Receive(Agent.Codex, input, false));
    }

    [Fact]
    public void WritesOnlyThreeFieldsAndIsolatesProviders()
    {
        const string input = """
            {"hook_event_name":"Stop","session_id":"SECRET","cwd":"SECRET","last_assistant_message":"SECRET","transcript_path":"SECRET"}
            """;
        var now = DateTimeOffset.UtcNow;
        foreach (var provider in Enum.GetValues<Agent>())
        {
            new AgentSignal(provider, Activity.Started, now.AddMinutes(-1)).Save(folder);
            new AgentSignal(provider, Assert.Single(Receive(provider, input)), now).Save(folder);
            var text = File.ReadAllText(Path.Combine(folder, provider + ".json"));
            Assert.DoesNotContain("SECRET", text);
            using var json = JsonDocument.Parse(text);
            Assert.Equal(["agent", "at", "state"], json.RootElement.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(Activity.Finished, AgentSignal.Read(folder, provider, now)?.State);
        }
        Assert.Equal(2, Directory.GetFiles(folder).Length);
        Assert.Null(AgentSignal.Read(folder, Agent.Codex, now.AddDays(1)));
        Assert.Null(AgentSignal.Read(folder, Agent.Claude, now.AddSeconds(-1)));
    }

    [Fact]
    public void RejectsMismatchedAndInvalidFiles()
    {
        var now = DateTimeOffset.UtcNow;
        new AgentSignal(Agent.Claude, Activity.Started, now).Save(folder);
        var path = Path.Combine(folder, "Codex.json");
        File.Copy(Path.Combine(folder, "Claude.json"), path);
        Assert.Null(AgentSignal.Read(folder, Agent.Codex, now));
        foreach (var data in new[] { "{", "{}", new string('x', 513),
            """{"agent":"Codex","state":"Started","at":"2026-01-01T10:00:00Z","prompt":"x"}""" })
        {
            File.WriteAllText(path, data);
            Assert.Null(AgentSignal.Read(folder, Agent.Codex, DateTimeOffset.Parse("2026-01-01T10:10:00Z")));
        }
    }

    [Fact]
    public async Task WatcherSeesCreationAndReplacementFromBothAgents()
    {
        var events = Channel.CreateUnbounded<bool>();
        using var watcher = AgentSignal.Watch(folder, () => events.Writer.TryWrite(true), () => events.Writer.TryWrite(false));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        foreach (var provider in Enum.GetValues<Agent>())
        foreach (var state in new[] { Activity.Started, Activity.Finished })
        {
            var signal = new AgentSignal(provider, state, DateTimeOffset.UtcNow);
            signal.Save(folder);
            do { Assert.True(await events.Reader.ReadAsync(timeout.Token)); }
            while (AgentSignal.Read(folder, provider, DateTimeOffset.UtcNow) != signal);
        }
    }
}
