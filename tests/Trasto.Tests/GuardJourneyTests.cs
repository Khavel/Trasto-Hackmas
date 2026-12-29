using System.Text.Json;
using Trasto.Local;
using Xunit;

namespace Trasto.Tests;

// Exercise real hook parsing, local files, simulated Codex transport, scheduling and durable marks together.
// No UI, external service, real metadata or global hook configuration is required.
public sealed class GuardJourneyTests : IDisposable
{
    readonly DirectoryInfo root=Directory.CreateTempSubdirectory("trasto-journey-");
    readonly ReceiptPlan plan=new();
    readonly Guid first=Guid.NewGuid(), second=Guid.NewGuid();
    readonly DateTimeOffset opened=DateTimeOffset.UtcNow.AddMinutes(-1);
    string LedgerPath=>Path.Combine(root.FullName,"guardia.local.json");
    string Signals=>Path.Combine(root.FullName,"Agentes");
    string History=>Path.Combine(root.FullName,"Historial");
    public void Dispose()=>root.Delete(recursive:true);

    void Emit(Guid id,Agent agent=Agent.Codex,string action="Stop")
    {
        using var input=new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new {
            session_id=id,hook_event_name=action,session_title="NOT_ON_DISK",
            cwd="C:/NOT_ON_DISK",last_assistant_message="He actualizado NOT_ON_DISK."
        }));
        Assert.Equal(0,SessionInbox.Relay(input,agent,Signals,null,digest:true));
    }

    DigestRow[] Pending(ReadLedger ledger,DateTimeOffset time) =>
        ledger.Rows(NoteStore.Read(History,time),SessionInbox.Recent(Signals,time),time,false);

    async Task<int> Sync(ReadLedger ledger,DateTimeOffset at,Func<Guid,bool?> hasUnread,Action? whenRequested=null)
    {
        var signals=SessionInbox.Recent(Signals,at);
        foreach (var s in signals.Where(s=>ReceiptPlan.Eligible(s) && ledger.Unread(Note.From(s))))
            plan.Enqueue(s,at,true,true);
        var jobs=plan.Start(at);
        var lines=new List<string>{"""{"id":1,"result":{}}"""};
        var requested=new List<Guid>();
        int seq=1;
        foreach (var job in jobs)
        {
            var id=job.Signal.Session!.Value;
            requested.Add(id);
            bool? unread=hasUnread(id);
            object? position=unread==true ? new{type="turn",turnId="t"} : null;
            lines.Add(JsonSerializer.Serialize(new {id=++seq,result=new {
                thread=new{id,updatedAt=at.ToUnixTimeSeconds(),preview="NOT_ON_DISK",name="NOT_ON_DISK"},
                readState=unread==null ? null : new{firstUnread=position,revision="NOT_ON_DISK"}
            }}));
        }
        whenRequested?.Invoke();
        Dictionary<Guid,CodexReceipt> replies=[];
        using var sent=new StringWriter();
        using var received=new StringReader(string.Join("\n",lines));
        await CodexLookup.Exchange(sent,received,requested,replies,CancellationToken.None);
        Assert.DoesNotContain("NOT_ON_DISK",sent.ToString());
        Assert.DoesNotContain("thread/readState/update",sent.ToString());
        var current=SessionInbox.Recent(Signals,at).ToDictionary(s=>s.FileName);
        var marks=jobs.Where(j=>plan.Complete(j,replies[j.Signal.Session!.Value],current.GetValueOrDefault(j.Signal.FileName),at))
            .Select(j=>Note.From(j.Signal)).ToArray();
        if (marks.Length>0) ledger.Mark(marks,at);
        Assert.True(ledger.Saved);
        return marks.Length;
    }

    [Fact]
    public async Task ReadElsewhereSurvivesRestartThenNewReplyRestoresOnlyThatThread()
    {
        var ledger=new ReadLedger(LedgerPath,opened);
        Emit(first);
        Emit(second);
        Emit(first,Agent.Claude);
        var time=DateTimeOffset.UtcNow.AddMinutes(2);
        Assert.Equal(3,Pending(ledger,time).Length);
        Assert.Equal(0,await Sync(ledger,time,_=>true));
        Assert.Equal(1,await Sync(ledger,time.AddSeconds(2),id=>id!=first));
        var restart=new ReadLedger(LedgerPath,time.AddSeconds(3));
        var left=Pending(restart,time.AddSeconds(3));
        Assert.Equal(2,left.Length);
        Assert.Contains(left,row=>row.Last.Agent==Agent.Claude && row.Last.Session==first);
        Assert.Contains(left,row=>row.Last.Agent==Agent.Codex && row.Last.Session==second);
        Assert.Equal(3,NoteStore.Read(History,time).Length);
        Emit(first);
        var back=Pending(restart,time.AddSeconds(4));
        Assert.Equal(3,back.Length);
        var newReply=Assert.Single(back,r=>r.Last.Session==first && r.Last.Agent==Agent.Codex);
        Assert.Equal(1,newReply.Count);
        Assert.Equal(Hint.Changes,newReply.Last.Hint);
        foreach (var file in root.EnumerateFiles("*",SearchOption.AllDirectories))
            Assert.DoesNotContain("NOT_ON_DISK",File.ReadAllText(file.FullName));
    }

    [Fact]
    public async Task NewStopDuringLookupCannotBeClearedByAnEarlierReceipt()
    {
        var ledger=new ReadLedger(LedgerPath,opened);
        Emit(first);
        var time=DateTimeOffset.UtcNow.AddMinutes(2);
        Assert.Equal(0,await Sync(ledger,time,_=>false,()=>Emit(first)));
        Assert.Equal(2,Assert.Single(Pending(ledger,time)).Count);
        Assert.Equal(0,await Sync(ledger,time.AddSeconds(2),_=>true));
        Assert.Equal(1,await Sync(ledger,time.AddSeconds(4),_=>false));
        Assert.Empty(Pending(ledger,time.AddSeconds(5)));
    }

    [Fact]
    public async Task PermissionAndMissingReceiptRemainEvenIfOtherReadsAreConfirmed()
    {
        var ledger=new ReadLedger(LedgerPath,opened);
        Emit(first);
        Emit(second);
        Emit(Guid.NewGuid(),action:"PermissionRequest");
        var time=DateTimeOffset.UtcNow.AddMinutes(2);
        Assert.Equal(1,await Sync(ledger,time,id=>id==second ? null : false));
        var left=Pending(ledger,time);
        Assert.Equal(2,left.Length);
        Assert.Equal(Activity.Waiting,left[0].Last.State);
        Assert.Equal(second,left[1].Last.Session);
        Assert.Equal(1,await Sync(ledger,time.AddSeconds(2),_=>false));
        Assert.Equal(Activity.Waiting,Assert.Single(Pending(ledger,time)).Last.State);
        Assert.Empty(Pending(ledger,time.AddDays(1)));
    }
}
