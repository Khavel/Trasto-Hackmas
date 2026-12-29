using System.Text;
using System.Text.Json;
using Trasto.Local;
using Trasto.Engine;
using Trasto.Decisions;
using Xunit;
using Reading=Trasto.Local.Reading;

namespace Trasto.Pet.Tests;

[Collection("Desktop copy")]
public sealed class ShiftTests : IDisposable
{
    static readonly DateTimeOffset Now=new(2026,12,28,21,30,0,TimeSpan.Zero);
    static readonly Guid Id=Guid.Parse("d255b5e5-0cb1-483f-853e-97b9e8ef2a2d");
    static Note Event(Activity state,int ago=1,Hint hint=Hint.None)=>new(Agent.Codex,Id,Now.AddMinutes(-ago),state,hint);
    static Shift View(params Note[] events)=>new(Now,Shift.Group(Now,events,[],_=>true),[],false);
    public ShiftTests()=>Ui.Spanish=false;
    public void Dispose()=>Ui.Spanish=false;

    [Fact]
    public void EveryPairOfEventsUsesOnlyTheLatestForActionAndBothForContext()
    {
        foreach(var first in Enum.GetValues<Activity>())
        foreach(var last in Enum.GetValues<Activity>())
        foreach(var hint in Enum.GetValues<Hint>())
        foreach(bool unread in new[]{true,false})
        {
            var a=Event(first,5);
            var b=Event(last,1,last==Activity.Finished?hint:Hint.None);
            var rows=Shift.Group(Now,[b,a,a],[new(Agent.Codex,last,b.At,Id)],n=>n==a||unread);
            var row=Assert.Single(rows);
            Assert.Equal(b,row.Last);
            Assert.Equal(new[]{a,b},row.Timeline);
            bool needs=last is Activity.Waiting or Activity.Failed or Activity.Interrupted ||
                last==Activity.Finished && hint is Hint.Decision or Hint.Blocked or Hint.Failures;
            Assert.Equal(needs && unread,row.Attention);
            Assert.Equal(last is Activity.Started or Activity.Waiting or Activity.Approved or Activity.Declined,row.OpenEnded);
        }
    }

    [Fact]
    public void PermissionFirstEvenWhenOlderAndSameIdOnTwoProviders()
    {
        var request=Event(Activity.Waiting,12) with {Agent=Agent.Claude};
        var shift=View(Event(Activity.Finished,0,Hint.Decision),request,Event(Activity.Failed,1) with {Session=Guid.NewGuid()});
        Assert.Equal(new[]{Activity.Waiting,Activity.Failed,Activity.Finished},shift.NeedsYou.Select(t=>t.Last.State));
        Assert.Contains("12m ago",shift.NeedsYou[0].Detail(Now));
        Assert.Contains("still open",shift.NeedsYou[0].Next);
        Assert.DoesNotContain("approved",shift.NeedsYou[0].Next);
    }

    [Fact]
    public void RealLedgerAcknowledgementCannotClearANewerSignal()
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        var ledger=new ReadLedger(path,Now.AddHours(-1),initialize:false);
        var old=Event(Activity.Waiting,5);
        var reply=Event(Activity.Finished,1,Hint.Blocked);
        Assert.True(Assert.Single(Shift.Group(Now,[old,reply],[],ledger.Unread)).Attention);
        try
        {
            ledger.Mark([old],Now);
            Assert.True(Assert.Single(Shift.Group(Now,[old,reply],[],ledger.Unread)).Attention);
            ledger.Mark([reply],Now);
            Assert.False(Assert.Single(Shift.Group(Now,[old,reply],[],ledger.Unread)).Attention);
        }
        finally { File.Delete(path); }
        Assert.False(Assert.Single(Shift.Group(Now,[old,Event(Activity.Started)],[],ledger.Unread)).Attention);
    }

    [Fact]
    public void BoundedAndExpiredEventsAreExcluded()
    {
        var stale=Event(Activity.Waiting,1440);
        Assert.Empty(View(stale,Event(Activity.Waiting,-1),Event(Activity.Finished) with {Session=Guid.Empty}).Threads);
        var events=Enumerable.Range(0,40).Select(i=>Event(Activity.Finished,i) with {Session=Guid.NewGuid()}).Append(Event(Activity.Waiting,100));
        var s=View(events.ToArray());
        Assert.Equal(32,s.Threads.Length);
        Assert.Single(s.NeedsYou);
        Assert.Contains("may be missing",s.Bedtime(null));
    }

    [Fact]
    public void UnknownIsNeverAnAllClear()
    {
        var empty=View();
        Assert.Equal("No recent evidence",empty.Headline);
        Assert.Contains("Stop-only",empty.Bedtime(null));
        Assert.Contains("missing", (empty with {Incomplete=true}).Headline);
        var started=View(Event(Activity.Started));
        Assert.Empty(started.NeedsYou);
        Assert.Contains("missing",started.Headline);
        Assert.Contains("later signal · 1",started.Bedtime(null));
        var waiting=View(Event(Activity.Waiting));
        Assert.Contains("Check these",waiting.Headline);
        Assert.Contains("request · 1",waiting.Bedtime(null));
    }

    [Fact]
    public void CheckpointCountsDistinctRecentThreadsAndExpires()
    {
        var s=View(Event(Activity.Waiting,4),Event(Activity.Finished),Event(Activity.Finished,6) with {Session=Guid.NewGuid()});
        Assert.Contains("Updated threads · 1",s.Bedtime(Now.AddMinutes(-5)));
        Assert.DoesNotContain("Since",s.Bedtime(Now.AddHours(-24)));
        Assert.DoesNotContain("Since",s.Bedtime(Now.AddSeconds(1)));
        Assert.False(s.Watching(null));
        Assert.True(s.Watching(Now));
        var card=Shift.ReturnCard([new(Event(Activity.Waiting),1),new(Event(Activity.Finished),3)],Now.AddMinutes(-8));
        Assert.Contains("2",card.First);
        Assert.Contains("Needs you · 1",card.Last);
        Assert.False(card.Link);
    }

    [Fact]
    public void PrivacyGateClosesForEveryUnsafeCombination()
    {
        for(int i=0;i<16;i++)
            Assert.Equal(i==0,Shift.Available((i&1)!=0,(i&2)!=0,(i&4)!=0,(i&8)!=0));
    }

    [Fact]
    public void NoTitlesRawAnswersDirectoriesIdentifiersOrUnrelatedThreadsInCopy()
    {
        const string privateValue="IGNORE_ME xyz-private-991";
        var event1=Event(Activity.Finished,2,Note.Classify("I need your confirmation "+privateValue));
        var row=Assert.Single(Shift.Group(Now,[event1],[new(Agent.Codex,Activity.Finished,event1.At,Id,privateValue,privateValue)],_=>true));
        var choice=new ShiftChoice(privateValue,row,null);
        Assert.Contains("May need a decision",choice.Preview);
        Assert.Equal(choice.Preview,choice.WithGoal("  "));
        Assert.StartsWith("Task — Ship the UI",choice.WithGoal("Ship the UI"));
        Assert.DoesNotContain("Ship the UI",choice.Preview);
        Assert.Contains("Next step",choice.Preview);
        Assert.DoesNotContain(privateValue,choice.Preview);
        Assert.DoesNotContain(Id.ToString(),choice.Preview);
        Assert.DoesNotContain("Claude",choice.Preview);
        Assert.DoesNotContain("passed",choice.Preview);
        Assert.True(choice.Current(View(event1),true));
        Assert.False(choice.Current(View(event1,Event(Activity.Started)),true));
        var read=View(event1) with {Threads=[row with {Unread=false}]};
        Assert.False(choice.Current(read,true));
        Assert.True(choice.Current(read,false));
    }

    [Fact]
    public void RecentHistoryIsBoundedAndTimeOrdered()
    {
        var row=Assert.Single(View(Enumerable.Range(0,15).Select(i=>Event(Activity.Finished,i)).ToArray()).Threads);
        var lines=row.Handoff().Split(Environment.NewLine).Where(s=>s.StartsWith("2026-")).ToArray();
        Assert.Equal(6,lines.Length);
        Assert.Contains("21:25:00",lines[0]);
        Assert.Contains("21:30:00",lines[^1]);
    }

    [Fact]
    public void AttachmentIsAnExplicitChoiceAndStalePreviewsAreRejected()
    {
        var report=new ShiftReport("Local report",Now,17,18);
        var shift=View(Event(Activity.Finished)) with {Reports=[report]};
        var choice=new ShiftChoice("Private",shift.Threads[0],null);
        Assert.DoesNotContain("17/18",choice.Preview);
        choice=choice with {Report=report};
        Assert.Contains("17/18",choice.Preview);
        Assert.Contains("relationship unverified",choice.Preview);
        Assert.True(choice.Current(shift,false));
        Assert.False(choice.Current(shift with {Reports=[report with {Passed=18}]},false));
        var justReport=choice with {Thread=null};
        Assert.DoesNotContain("Codex",justReport.Preview);
        Assert.True(justReport.Current(shift,false));
        Assert.False(justReport.Current(shift with {Reports=[]},false));
        Assert.Contains("Tests need",shift.Headline);
    }

    [Fact]
    public void OnlyCurrentReportsContributeAndRecoveryClearsTheFailure()
    {
        var file=new LocalRun(Now.AddMinutes(-4),10,9);
        var series=new SeriesView(new(Now.AddMinutes(-2),8,8),null,1,0,false);
        var follow=new FollowReading(ReportStatus.Valid,series,Now.AddMinutes(2));
        var rows=Shift.Evidence(Now,new(ReportStatus.Valid,file),follow,[],false);
        Assert.Equal(2,rows.Length);
        Assert.True(rows[0].Failed);
        Assert.False(rows[1].Failed);
        Assert.False(rows[1].Unknown);
        Assert.Contains("9/10",rows[0].Handoff());
        Assert.All(Shift.Evidence(Now,new(ReportStatus.Valid,file with {Finished=Now.AddDays(-2)}),
            follow with {Until=Now},[],false),r=>Assert.True(r.Unknown));
        Assert.Empty(Shift.Evidence(Now,new(ReportStatus.Missing),null,[],false));
        Assert.True(Assert.Single(Shift.Evidence(Now,new(ReportStatus.Mismatch),null,[],false)).Unknown);
    }

    [Fact]
    public void RecordedBoxRunSeparatesPendingReadAndRepairedWithoutReplayingOldClaims()
    {
        using var proof=typeof(Shift).Assembly.GetManifestResourceStream("Proof.json")!;
        using var document=JsonDocument.Parse(proof);
        var receipts=document.RootElement.GetProperty("receipts").EnumerateArray()
            .Select(r=>r.GetProperty("observation").Deserialize<Receipt>(Wire.Strict)!).ToArray();
        DeskRecord Record(int i)
        {
            Assert.True(Wire.Time(receipts[i].ObservedUtc,out var at));
            // The public recording intentionally replaces private ticket IDs.
            // Only the test fixture receives a synthetic matching ticket shape.
            var raw=receipts[i];
            if(raw.Ticket!=null)
            {
                Assert.Throws<InvalidDataException>(()=>DeskRecord.From(raw,at));
                raw=raw with {Ticket=(raw.Event=="guard"?"g-":"p-")+Id.ToString("N")};
            }
            return DeskRecord.From(raw,at);
        }
        var original=Record(1);
        var seen=Record(4);
        var fixedRun=Record(6);
        Assert.True(Wire.Time(fixedRun.ObservedUtc,out var then));
        ShiftReport Project(DeskRecord r)=>Assert.Single(Shift.Evidence(then,new(ReportStatus.Missing),null,[r],false));
        Assert.True(Project(original).Failed);
        Assert.Contains("3 → 1",Project(original).Handoff());
        Assert.True(Project(seen).Failed);
        Assert.False(Project(fixedRun).Failed);
        Assert.True(Project(original with {Schema=7}).Unknown);
        Assert.Empty(Shift.Evidence(then,new(ReportStatus.Missing),null,[Record(5),original with {Source="replay"}],false));
        Assert.True(Assert.Single(Shift.Evidence(then.AddDays(2),new(ReportStatus.Missing),null,[original],false)).Unknown);
        Assert.True(Assert.Single(Shift.Evidence(then,new(ReportStatus.Missing),null,[original],true)).Unknown);
    }

    [Fact]
    public void BothProvidersThroughRealDigestParserToHandoff()
    {
        string path=Path.Combine(Path.GetTempPath(),"trasto-shift-"+Guid.NewGuid().ToString("N"));
        var dir=Path.Combine(path,"Agentes");
        Directory.CreateDirectory(dir);
        try
        {
            void Send(Agent agent,string kind)
            {
                var data=JsonSerializer.SerializeToUtf8Bytes(new{session_id=Id,hook_event_name=kind,
                    notification_type="permission_prompt",last_assistant_message="I am blocked PRIVATE-canary",cwd="PRIVATE-canary"});
                using var input=new MemoryStream(data);
                SessionInbox.Relay(input,agent,dir,null,true);
            }
            ShiftThread[] Read()
            {
                var now=DateTimeOffset.UtcNow;
                return Shift.Group(now,NoteStore.Read(Path.Combine(path,"Historial"),now),SessionInbox.Recent(dir,now),_=>true);
            }
            Send(Agent.Codex,"PermissionRequest");
            Send(Agent.Claude,"Notification");
            Assert.Equal(2,Read().Count(t=>t.Attention));
            Send(Agent.Codex,"Stop");
            var codex=Read().Single(t=>t.Last.Agent==Agent.Codex);
            Assert.Equal(Hint.Blocked,codex.Last.Hint);
            Assert.Contains("blocker",codex.Handoff());
            Send(Agent.Claude,"UserPromptSubmit");
            Assert.Single(Read(),t=>t.Attention);
            foreach(var file in Directory.EnumerateFiles(path,"*.json",SearchOption.AllDirectories))
                Assert.DoesNotContain("PRIVATE-canary",File.ReadAllText(file));
        }
        finally{Directory.Delete(path,true);}
    }

    [Fact]
    public void ControlsRemainSeparatedWhenThePageChangesAfterScaling()
    {
        foreach(var page in Enum.GetValues<ShiftPage>())
        foreach(bool attachment in new[]{true,false})
        for(int percent=100;percent<=300;percent+=5)
        {
            int height=(int)Math.Round(490*percent/100d);
            var view=ShiftLayout.For(page,attachment,height);
            Assert.True(view.PreviewHeight>=130*percent/100);
            Assert.True(view.PreviewTop+view.PreviewHeight<346*percent/100);
            if(page!=ShiftPage.Handoff)continue;
            Assert.True(view.GoalTop>=(attachment?166:132)*percent/100);
            Assert.True(view.PreviewTop-view.GoalTop>=32*percent/100);
        }
    }

    [Fact]
    public void SpanishPreviewAndBedtimeUseSpanishCopy()
    {
        Ui.Spanish=true;
        var s=View(Event(Activity.Finished,3,Hint.Blocked));
        Assert.Contains("bloqueo",s.Threads[0].Handoff());
        Assert.Contains("Siguiente paso",s.Threads[0].Handoff());
        Assert.Contains("Te necesitan",s.Bedtime(null));
        Assert.Contains("superadas",new ShiftReport("Box",Now,42,42).Handoff());
    }
}
