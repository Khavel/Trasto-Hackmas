using System.Text;
using System.Text.Json;
using Trasto.Local;
using Xunit;

namespace Trasto.Tests;

public sealed class DigestTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("trasto-digest-").FullName;
    public void Dispose() => Directory.Delete(root,true);
    static readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    readonly Guid first = Guid.NewGuid(), second = Guid.NewGuid();

    [Theory]
    [InlineData("Necesito tu confirmación para continuar","Decision")]
    [InlineData("No he podido compilar el proyecto.","Blocked")]
    [InlineData("2 pruebas fallidas.","Failures")]
    [InlineData("0 pruebas fallidas.","None")]
    [InlineData("No han fallado las pruebas.","None")]
    [InlineData("No puedo decir si falló.","None")]
    [InlineData("Han pasado las 91 pruebas.","Tests")]
    [InlineData("All tests passed.","Tests")]
    [InlineData("He implementado una opción.","Changes")]
    [InlineData("He revisado los contratos.","Review")]
    [InlineData("Esta es la contraseña SUPERSECRETA","None")]
    public void NoFreeTextLabels(string message,string expected)
        => Assert.Equal(expected, Note.Classify(message).ToString());

    [Fact]
    public void SuppressOversizedContentAndUnknownLanguages()
    {
        Assert.Equal(Hint.None,Note.Classify("Build failed "+new string('a',40000)));
        Assert.Equal(Hint.None,Note.Classify(null));
    }

    [Fact]
    public void ScopedDedupAndPriorities()
    {
        var old = new Note(Agent.Codex,first,now.AddHours(-2),Activity.Finished,Hint.Decision);
        var latest = old with { At=now, Hint=Hint.Changes };
        var wait = old with { Agent=Agent.Claude,State=Activity.Waiting,Hint=Hint.None };
        var failure = old with { Session=second,Hint=Hint.Failures };
        var rows=Digest.Build([old,latest,wait,failure],[new(Agent.Codex,Activity.Finished,now,first)],now);
        Assert.Equal(3,rows.Length);
        Assert.Equal(wait,rows[0].Last);
        Assert.Equal(failure,rows[1].Last);
        Assert.Equal(latest,rows[2].Last);
        Assert.Equal(2,rows[2].Count);
        Assert.Equal(latest,Assert.Single(Digest.Build([old,latest,wait,failure],[],now,now.AddHours(-1))).Last);
        Assert.Equal(Hint.None,Assert.Single(Digest.Build([failure],[],now,discreet:true)).Last.Hint);
    }

    [Fact]
    public void SkipStaleFutureAndSupersededActions()
    {
        var note=new Note(Agent.Codex,first,now.AddMinutes(-2),Activity.Waiting,Hint.None);
        Assert.Empty(Digest.Build([note,note with { Session=second,At=now.AddDays(-2) },
            note with { Session=second,At=now.AddMinutes(1) }],[new(Agent.Codex,Activity.Started,now,first)],now));
    }

    [Fact]
    public void OnlyStructuredFactsReachDiskEvenWhenDiscreet()
    {
        string folder=Path.Combine(root,"Agentes"), journal=Path.Combine(root,"Historial");
        void Relay(Guid id)
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new {session_id=id,hook_event_name="Stop",
                cwd=@"C:\SECRET\PRIVATE",prompt="SECRET",session_title="PRIVATE",transcript_path="PRIVATE",
                last_assistant_message="He corregido SECRET. 2 pruebas fallidas."});
            using var input=new MemoryStream(bytes);
            Assert.Equal(0,SessionInbox.Relay(input,Agent.Codex,folder,null,true));
        }
        Relay(first);
        File.WriteAllText(Path.Combine(root,"discreto.local"),"");
        Relay(second);
        Assert.Equal(2,SessionInbox.Recent(folder,DateTimeOffset.UtcNow).Length);
        var recorded=Assert.Single(NoteStore.Read(journal,DateTimeOffset.UtcNow));
        Assert.Equal(first,recorded.Session);
        Assert.Equal(Hint.Failures,recorded.Hint);
        foreach (var file in Directory.GetFiles(root,"*",SearchOption.AllDirectories))
        {
            string body=File.ReadAllText(file);
            foreach(string word in new[]{"SECRET","PRIVATE","corregido","pruebas","Description","Priority"})
                Assert.DoesNotContain(word,body);
        }
    }

    [Fact]
    public void OnlyKeepBoundedJournalAndSkipInvalidFiles()
    {
        var note=new Note(Agent.Codex,first,DateTimeOffset.UtcNow,Activity.Finished,Hint.None);
        for (int i=0;i<NoteStore.Limit+3;i++) NoteStore.Record(root,note with { Session=Guid.NewGuid() });
        Assert.Equal(NoteStore.Limit,NoteStore.Read(root,DateTimeOffset.UtcNow).Length);
        string file=Path.Combine(root,Guid.NewGuid().ToString("N")+".evt");
        File.WriteAllText(file,"garbage");
        Assert.Empty(NoteStore.Read(root,DateTimeOffset.UtcNow.AddDays(2),true));
        Assert.Empty(Directory.GetFiles(root));
    }
}
