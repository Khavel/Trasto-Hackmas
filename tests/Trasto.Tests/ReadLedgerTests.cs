using Trasto.Local;
using Xunit;

namespace Trasto.Tests;

public sealed class ReadLedgerTests : IDisposable
{
    readonly string folder=Directory.CreateTempSubdirectory("guard-trasto-").FullName;
    readonly DateTimeOffset now=DateTimeOffset.UtcNow;
    readonly Guid id=Guid.NewGuid();
    string FileName=>Path.Combine(folder,"state.json");
    Note Event(int minutes) => new(Agent.Codex,id,now.AddMinutes(minutes),Activity.Finished,Hint.Changes);
    public void Dispose()=>Directory.Delete(folder,true);

    [Fact]
    public void ChangesBeforeInstallationRemainInHistory()
    {
        var ledger=new ReadLedger(FileName,now.AddMinutes(-60));
        var old=Event(-61);
        Assert.Empty(ledger.Rows([old],[],now,false));
        Assert.Single(Digest.Build([old],[],now));
        var dinner=Event(-30);
        Assert.Equal(dinner,Assert.Single(new ReadLedger(FileName,now).Rows([old,dinner],[],now,false)).Last);
    }

    [Fact]
    public void AnnouncingIsNotReadingAndRestartDoesNotRepeatWelcome()
    {
        var ledger=new ReadLedger(FileName,now.AddHours(-2));
        var note=Event(-1);
        ledger.Announced(note.At,now);
        var reloaded=new ReadLedger(FileName,now);
        Assert.True(reloaded.Unread(note));
        Assert.Equal(note.At,reloaded.Delivered);
        reloaded.Mark([note],now);
        var restart=new ReadLedger(FileName,now);
        Assert.True(restart.Saved);
        Assert.False(restart.Unread(note));
        Assert.True(restart.Unread(Event(0)));
        Assert.DoesNotContain("Changes",File.ReadAllText(FileName));
    }

    [Fact]
    public void AcknowledgingOneThreadDoesNotAffectOtherAgentsOrNewReplies()
    {
        var ledger=new ReadLedger(FileName,now.AddHours(-1));
        var note=Event(-5);
        var other=note with { Agent=Agent.Claude };
        var next=Event(-1);
        ledger.Mark([note],now);
        ledger.Mark([Event(-10)],now);
        var rows=ledger.Rows([note,next,other],[],now,false);
        Assert.Equal(2,rows.Length);
        Assert.All(rows,row=>Assert.Equal(1,row.Count));
        Assert.Contains(rows,r=>r.Last==next);
        Assert.Contains(rows,r=>r.Last==other);
    }

    [Fact]
    public void MarkAllIsLimitedToSnapshotEvenInDiscreetMode()
    {
        var ledger=new ReadLedger(FileName,now.AddHours(-3));
        var other=Event(-12) with { Session=Guid.NewGuid() };
        Note[] events=[Event(-40),Event(-30),other];
        var snapshot=ledger.Rows(events,[],now,true);
        Assert.All(snapshot,row=>Assert.Equal(Hint.None,row.Last.Hint));
        ledger.Mark(snapshot.Select(r=>r.Last),now);
        Assert.Empty(ledger.Rows(events,[],now,false));
        var update=Event(-1);
        var result=Assert.Single(ledger.Rows([..events,update],[],now,false));
        Assert.Equal(update,result.Last);
        Assert.Equal(1,result.Count);
    }

    [Fact]
    public void RecentPopupsGetTimeWithoutLosingUrgentOrMissedNotices()
    {
        var ledger=new ReadLedger(FileName,now.AddHours(-1));
        var note=Event(-1);
        var bubble=new AgentSignal(note.Agent,note.State,note.At,id);
        Assert.Empty(ledger.Rows([note],[bubble],now,false,[bubble]));
        Assert.Single(ledger.Rows([note],[bubble],now.AddSeconds(31),false,[bubble]));
        Assert.Single(ledger.Rows([note with { Hint=Hint.Decision }],[bubble],now,false,[bubble]));
        Assert.Single(ledger.Rows([Event(-2),note],[bubble],now,false,[bubble]));
        Assert.Single(ledger.Rows([note],[bubble],now,false));
    }

    [Fact]
    public void ReadReceiptExpiresAndInvalidStateDoesNotExposeBacklog()
    {
        var ledger=new ReadLedger(FileName,now.AddHours(-1));
        ledger.Mark([Event(-5)],now);
        _=new ReadLedger(FileName,now.AddDays(2));
        Assert.DoesNotContain(id.ToString(),File.ReadAllText(FileName));
        File.WriteAllText(FileName,"{");
        var reset=new ReadLedger(FileName,now);
        Assert.False(reset.Unread(Event(-2)));
    }

    [Fact]
    public void IdleTimeHandlesWrapAndMissingInput()
    {
        Assert.False(Absence.IsAway(null));
        Assert.False(Absence.IsAway(89_999));
        Assert.True(Absence.IsAway(90_000));
        Assert.True(Absence.IsAway(Absence.Elapsed(1500,uint.MaxValue-90000)));
        Assert.Equal(0u,Absence.Elapsed(200,201));
    }
}
