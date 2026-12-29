using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Trasto.Local;
using Xunit;

namespace Trasto.Tests;

public sealed class SessionTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("trasto-threads-").FullName;
    public void Dispose() => Directory.Delete(folder,true);

    [Fact]
    public void TerminalSignalsFollowThreadIdentityAndIgnoreMessageContents()
    {
        Guid id = Guid.NewGuid();
        string data = JsonSerializer.Serialize(new{type="thread.started", thread_id=id})+"\n"+
            """{"type":"turn.started"}"""+"\n"+
            JsonSerializer.Serialize(new{type="item.completed",thread_id=Guid.NewGuid(),text="SECRET"})+"\n"+
            """{"type":"turn.completed"}""";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(data));
        Assert.Equal(0,AgentSignal.Relay(Agent.Codex,false,stream,folder));
        var ended = Assert.Single(SessionInbox.Recent(folder,DateTimeOffset.UtcNow));
        Assert.Equal(id,ended.Session);
        Assert.Equal(Activity.Finished,ended.State);
    }

    [Fact]
    public async Task FiveConcurrentThreadsKeepTheirOwnStateAndDropPrivateData()
    {
        Guid[] ids = Enumerable.Range(0,5).Select(_ => Guid.NewGuid()).ToArray();
        var events = Channel.CreateUnbounded<bool>();
        using var watch = AgentSignal.Watch(folder, () => events.Writer.TryWrite(true), () => events.Writer.TryWrite(false));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        await Task.WhenAll(ids.Select(id => Task.Run(() =>
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new {session_id=id, hook_event_name="Stop",
                cwd=@"C:\PRIVATE\Trasto",last_assistant_message="PRIVATE",transcript_path="PRIVATE",prompt="PRIVATE"});
            SessionInbox.FromHook(bytes,Agent.Codex,null,DateTimeOffset.UtcNow,folder)!.Save(folder);
        })));
        Assert.True(await events.Reader.ReadAsync(timeout.Token));
        new AgentSignal(Agent.Codex,Activity.Waiting,DateTimeOffset.UtcNow,ids[0]).Save(folder);
        var all = SessionInbox.Recent(folder,DateTimeOffset.UtcNow);
        Assert.Equal(5,all.Length);
        Assert.Equal(4,all.Count(s => s.State == Activity.Finished && s.Group=="Trasto"));
        Assert.Equal(ids[0],Assert.Single(all,s => s.State==Activity.Waiting).Session);
        foreach (var file in Directory.EnumerateFiles(folder)) Assert.DoesNotContain("PRIVATE",File.ReadAllText(file));
    }

    [Fact]
    public void FiltersForeignThreadsSubagentsAndInvalidIds()
    {
        var id = Guid.NewGuid();
        foreach (var val in new[]{"", "../escape", Guid.Empty.ToString(),Guid.NewGuid().ToString()})
        {
            var data = JsonSerializer.SerializeToUtf8Bytes(new{session_id=val,hook_event_name="Stop"});
            Assert.Null(SessionInbox.FromHook(data,Agent.Codex,id,DateTimeOffset.UtcNow,folder));
        }
        var nested = JsonSerializer.SerializeToUtf8Bytes(new{session_id=id,hook_event_name="Stop",agent_id="child"});
        Assert.Null(SessionInbox.FromHook(nested,Agent.Codex,id,DateTimeOffset.UtcNow,folder));
        Assert.False(SessionInbox.IsSignal("../Codex.json"));
    }

    [Fact]
    public void CustomClaudeTitleSurvivesCompletionAndNeverGeneratesCodexLink()
    {
        Guid id=Guid.NewGuid();
        byte[] start=JsonSerializer.SerializeToUtf8Bytes(new {session_id=id,hook_event_name="UserPromptSubmit",
            session_title="Revisar\n la\u202e   factura",cwd="/home/user/Trasto"});
        var signal=SessionInbox.FromHook(start,Agent.Claude,null,DateTimeOffset.UtcNow,folder)!;
        signal.Save(folder);
        var stop=JsonSerializer.SerializeToUtf8Bytes(new {session_id=id,hook_event_name="Stop",cwd="/home/user/Trasto"});
        var finish=SessionInbox.FromHook(stop,Agent.Claude,null,DateTimeOffset.UtcNow,folder)!;
        Assert.Equal("Revisar la factura",finish.Title);
        Assert.Equal("Trasto",finish.Group);
        Assert.Null(SessionLabel.Link(finish));
    }

    [Fact]
    public void CodexUsesTitleAndProjectBeforeSectionAndFolder()
    {
        Guid id=Guid.NewGuid();
        var thread=JsonSerializer.SerializeToElement(new {id,name="🔵 En curso · Demo",preview="PRIVATE",
            project=new {name="Trasto"},section=new {name="Hackatones"},cwd=@"C:\PRIVATE\Vida"});
        Assert.Equal(new SessionLabel("Demo","Trasto"),SessionLabel.Parse(thread,id));
        Assert.Throws<InvalidDataException>(()=>SessionLabel.Parse(thread,Guid.NewGuid()));
        var other=JsonSerializer.SerializeToElement(new {id,preview="PRIVATE",section=new {name="Hackatones"},cwd="/root/Vida"});
        Assert.Equal(new SessionLabel(null,"Hackatones"),SessionLabel.Parse(other,id));
        var simple=JsonSerializer.SerializeToElement(new {id,cwd="/home/test/Vida/",preview="PRIVATE"});
        Assert.Equal(new SessionLabel(null,"Vida"),SessionLabel.Parse(simple,id));
        Assert.Equal($"codex://threads/{id:D}",SessionLabel.Link(new(Agent.Codex,Activity.Finished,DateTimeOffset.UtcNow,id)));
        Assert.Null(SessionLabel.Link(new(Agent.Codex,Activity.Finished,DateTimeOffset.UtcNow)));
    }

    [Fact]
    public void RejectsMismatchedSessionFilesAndCleansExpiredFilesOnlyInOwnNamespace()
    {
        Guid id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var signal = new AgentSignal(Agent.Codex,Activity.Finished,now.AddDays(-2),id);
        signal.Save(folder);
        string file = Path.Combine(folder,signal.FileName);
        File.SetLastWriteTimeUtc(file,now.AddDays(-2).UtcDateTime);
        var other = Path.Combine(folder,"unrelated.json");
        File.WriteAllText(other,"{}");
        File.SetLastWriteTimeUtc(other,now.AddDays(-2).UtcDateTime);
        Assert.Empty(SessionInbox.Recent(folder,now,true));
        Assert.True(File.Exists(other));
        Assert.False(File.Exists(file));
        signal = signal with { At = now };
        signal.Save(folder);
        File.Move(file,Path.Combine(folder,$"Codex-{Guid.NewGuid():N}.json"));
        Assert.Empty(SessionInbox.Recent(folder,now));
    }

    [Fact]
    public void LimitsTitlesAndIsolatesSessionFromLegacySignal()
    {
        var now=DateTimeOffset.UtcNow;
        var title=SessionInbox.Clean(new string('ñ', 120));
        Assert.Equal(96,title!.Length);
        new AgentSignal(Agent.Claude,Activity.Waiting,now,Guid.NewGuid(),title,title).Save(folder);
        new AgentSignal(Agent.Claude,Activity.Interrupted,now).Save(folder);
        Assert.Equal(2,SessionInbox.Recent(folder,now).Length);
        Assert.Equal(Activity.Interrupted,AgentSignal.Read(folder,Agent.Claude,now)?.State);
    }
}
