using System.Text.Json;
using Trasto.Local;
using Xunit;

namespace Trasto.Tests;

public sealed class CodexReceiptTests
{
    static readonly Guid id=Guid.NewGuid();
    static readonly DateTimeOffset now=DateTimeOffset.Parse("2026-12-27T00:12:34Z");
    static readonly AgentSignal signal=new(Agent.Codex,Activity.Finished,now.AddSeconds(-10),id);
    static readonly CodexReceipt read=new(id,new("Demo","Project"),ReadFlag.Read,now.ToUnixTimeSeconds());

    [Theory]
    [InlineData("null","Unavailable")]
    [InlineData("{}","Unavailable")]
    [InlineData("{\"revision\":\"r\"}","Unavailable")]
    [InlineData("{\"revision\":\"\",\"firstUnread\":null}","Unavailable")]
    [InlineData("{\"revision\":17,\"firstUnread\":null}","Unavailable")]
    [InlineData("{\"revision\":\"r\",\"firstUnread\":false}","Unavailable")]
    [InlineData("{\"revision\":\"r\",\"firstUnread\":{}}","Unavailable")]
    [InlineData("{\"revision\":\"r\",\"firstUnread\":{\"type\":\"threadStart\"}}","Unread")]
    [InlineData("{\"revision\":\"r\",\"firstUnread\":{\"type\":\"turn\",\"turnId\":\"X\"}}","Unread")]
    [InlineData("{\"revision\":\"r\",\"firstUnread\":{\"type\":\"future\"}}","Unavailable")]
    [InlineData("{\"revision\":\"r\",\"firstUnread\":null}","Read")]
    public void ReceiptIsStrictlyTriState(string raw,string status)
    {
        var result=JsonSerializer.SerializeToElement(new {thread=new{id,name="Demo",preview="PRIVATE",
            turns=Array.Empty<object>(),updatedAt=now.ToUnixTimeSeconds()},readState=JsonSerializer.Deserialize<JsonElement>(raw)});
        var receipt=CodexReceipt.Parse(result,id);
        Assert.Equal(status,receipt.Flag.ToString());
        Assert.DoesNotContain("PRIVATE",receipt.ToString());
        Assert.Equal(status=="Read"?Disposition.Dismiss:Disposition.Keep,receipt.Decide(signal,signal,now));
    }

    [Fact]
    public void StatusAndTimestampsCannotStandInForReadState()
    {
        var result=JsonSerializer.SerializeToElement(new {thread=new{id,readState=new {firstUnread=(object?)null,revision="x"},
            status=new {type="idle"},updatedAt=now.ToUnixTimeSeconds(),recencyAt=now.ToUnixTimeSeconds()}});
        Assert.Equal(ReadFlag.Unavailable,CodexReceipt.Parse(result,id).Flag);
        var ephemeral=JsonSerializer.SerializeToElement(new {thread=new{id,ephemeral=true},
            readState=new {firstUnread=(object?)null,revision="r"}});
        Assert.Equal(ReadFlag.Unavailable,CodexReceipt.Parse(ephemeral,id).Flag);
        Assert.Throws<InvalidDataException>(()=>CodexReceipt.Parse(result,Guid.NewGuid()));
        Assert.Throws<InvalidDataException>(()=>CodexReceipt.Parse(JsonSerializer.SerializeToElement(
            new {thread=new{id,turns=new[]{"unexpected data"}}}),id));
    }

    [Fact]
    public void OnlyTheExactMatureCompletedEventCanBeRemoved()
    {
        Assert.Equal(Disposition.Dismiss,read.Decide(signal,signal,now));
        var later=signal with {At=now.AddMilliseconds(-200)};
        Assert.Equal(Disposition.Retry,read.Decide(later,later,now));
        Assert.Equal(Disposition.Keep,read.Decide(signal,later,now));
        Assert.Equal(Disposition.Keep,read.Decide(signal,null,now));
        Assert.Equal(Disposition.Keep,read.Decide(signal,signal with {Session=Guid.NewGuid()},now));
        Assert.Equal(Disposition.Keep,(read with {Updated=signal.At.ToUnixTimeSeconds()-1}).Decide(signal,signal,now));
        Assert.Equal(Disposition.Keep,(read with {Updated=now.AddHours(1).ToUnixTimeSeconds()}).Decide(signal,signal,now));
        Assert.Equal(Disposition.Keep,read.Decide(signal,signal,now.AddDays(1)));
        foreach(var state in Enum.GetValues<Activity>().Where(a=>a!=Activity.Finished))
        {
            var pending=signal with {State=state};
            Assert.Equal(Disposition.Keep,read.Decide(pending,pending,now));
        }
        var claude=signal with {Agent=Agent.Claude};
        Assert.Equal(Disposition.Keep,read.Decide(claude,claude,now));
    }

    [Fact]
    public async Task TransportOnlySendsIdAndExplicitlyOmitsTurns()
    {
        var other=Guid.NewGuid();
        var third=Guid.NewGuid();
        var rows=new[]{
            """{"id":1,"result":{}}""",
            """{"method":"ignored","params":{"threadId":"not-ours"}}""",
            """{"id":2,"error":{"code":-32000}}""",
            JsonSerializer.Serialize(new {id=3,result=new {thread=new {id=other,preview="SECRET"},
                readState=new {revision="rev",firstUnread=(object?)null}}}),
            JsonSerializer.Serialize(new {id=4,result=new {thread=new {id=other},readState=new {revision="rev",firstUnread=(object?)null}}})
        };
        using var fake=new StringReader(string.Join("\n",rows));
        using var output=new StringWriter();
        Dictionary<Guid,CodexReceipt> replies=[];
        await CodexLookup.Exchange(output,fake,[id,other,third,other,Guid.Empty],replies,CancellationToken.None);
        Assert.Equal(other,Assert.Single(replies).Key);
        Assert.Equal(ReadFlag.Read,replies[other].Flag);
        Assert.DoesNotContain("SECRET",replies[other].ToString());
        var commands=output.ToString().Split('\n',StringSplitOptions.RemoveEmptyEntries)
            .Select(line=>JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        Assert.Equal(new[]{"initialize","initialized","thread/read","thread/read","thread/read"},
            commands.Select(m=>m.GetProperty("method").GetString()).ToArray());
        var payloads=commands.Skip(2).Select(m=>m.GetProperty("params")).ToArray();
        Assert.Equal(new[]{id,other,third},payloads.Select(m=>m.GetProperty("threadId").GetGuid()));
        Assert.All(payloads,p=>
        {
            Assert.False(p.GetProperty("includeTurns").GetBoolean());
            Assert.Equal(2,p.EnumerateObject().Count());
        });
    }

    [Fact]
    public async Task DuplicateReadStateCannotClearAnItem()
    {
        string response="""{"id":2,"result":{"readState":null,"readState":{"firstUnread":null,"revision":"r"}}}""";
        using var fake=new StringReader("{\"id\":1,\"result\":{}}\n"+response);
        using var output=new StringWriter();
        Dictionary<Guid,CodexReceipt> replies=[];
        await Assert.ThrowsAsync<JsonException>(()=>CodexLookup.Exchange(output,fake,[id],replies,CancellationToken.None));
        Assert.Empty(replies);
    }

    [Fact]
    public void StaleResponseAfterANewTurnOrManualActionIsIgnored()
    {
        var plan=new ReceiptPlan();
        plan.Enqueue(signal,now,true,false);
        var a=Assert.Single(plan.Start(now));
        var next=signal with {At=now};
        plan.Enqueue(next,now.AddMilliseconds(10),true,false);
        Assert.False(plan.Complete(a,read,next,now.AddMilliseconds(30)));
        var b=Assert.Single(plan.Start(now.AddMilliseconds(40)));
        plan.Ignore(id,signal.At);
        Assert.NotNull(plan.HoldUntil([next],now.AddMilliseconds(100)));
        plan.Ignore(id,next.At);
        Assert.Null(plan.HoldUntil([next],now.AddMilliseconds(100)));
        Assert.False(plan.Complete(b,read,next,now.AddSeconds(1)));
        Assert.Null(plan.Next);
    }

    [Fact]
    public void DeliveryRaceWaitsForASecondReadingAndThenStops()
    {
        var plan=new ReceiptPlan();
        var fresh=signal with {At=now};
        plan.Enqueue(fresh,now,true,false);
        var job=Assert.Single(plan.Start(now));
        Assert.False(plan.Complete(job,read,fresh,now.AddSeconds(1)));
        Assert.NotNull(plan.HoldUntil([fresh],now.AddSeconds(3)));
        Assert.Null(plan.HoldUntil([fresh,fresh with {State=Activity.Waiting}],now));
        Assert.Empty(plan.Start(now.AddSeconds(4)));
        var second=Assert.Single(plan.Start(now.AddSeconds(6)));
        Assert.True(plan.Complete(second,read,fresh,now.AddSeconds(7)));
        Assert.Null(plan.Next);
        Assert.Null(plan.HoldUntil([fresh],now));
    }

    [Fact]
    public void FallbacksHaveFiniteCostAndCanBeRefreshedOnDemand()
    {
        var plan=new ReceiptPlan();
        plan.Enqueue(signal,now,true,false);
        var a=Assert.Single(plan.Start(now));
        Assert.False(plan.Complete(a,null,signal,now));
        var b=Assert.Single(plan.Start(now.AddSeconds(6)));
        Assert.False(plan.Complete(b,read with {Flag=ReadFlag.Unread},signal,now.AddSeconds(7)));
        var c=Assert.Single(plan.Start(now.AddMinutes(2)));
        Assert.False(plan.Complete(c,null,signal,now.AddMinutes(2)));
        Assert.Null(plan.Next);
        plan.Enqueue(signal,now.AddMinutes(3),true,false);
        Assert.Empty(plan.Start(now.AddMinutes(3)));
        plan.Enqueue(signal,now.AddMinutes(3),true,true);
        var d=Assert.Single(plan.Start(now.AddMinutes(3)));
        Assert.True(plan.Complete(d,read,signal,now.AddMinutes(3)));
        Assert.Null(plan.Next);
    }

    [Fact]
    public void CancellationAndOptOutInvalidateTheBatch()
    {
        var plan=new ReceiptPlan();
        plan.Enqueue(signal,now,true,false);
        plan.Enqueue(signal,now,true,false);
        plan.Enqueue(signal with {Agent=Agent.Claude},now,true,false);
        var job=Assert.Single(plan.Start(now));
        plan.Clear();
        Assert.False(plan.Complete(job,read,signal,now));
        Assert.Equal(0,plan.Count);
        plan.Enqueue(signal,now,false,true);
        var disabled=Assert.Single(plan.Start(now));
        Assert.False(plan.Complete(disabled,read,signal,now));
        Assert.Null(plan.Next);
    }

    [Fact]
    public void ReopeningTheMenuDoesNotSpendTheLaterChecks()
    {
        var plan=new ReceiptPlan();
        var fresh=signal with {At=now};
        DateTimeOffset Run(int after, bool force)
        {
            var instant=now.AddSeconds(after);
            plan.Enqueue(fresh,instant,true,force);
            var job=Assert.Single(plan.Start(instant));
            Assert.False(plan.Complete(job,read with {Flag=ReadFlag.Unread},fresh,instant));
            return plan.Next ?? default;
        }
        Assert.Equal(now.AddSeconds(15),Run(0,false));
        Assert.Equal(now.AddSeconds(15),Run(2,true));
        Assert.Equal(now.AddSeconds(15),Run(5,true));
        Assert.Equal(now.AddSeconds(92),Run(15,false));
        Assert.Equal(now.AddSeconds(92),Run(47,true));
        Assert.Equal(default,Run(92,false));
    }

    [Fact]
    public void SlowLookupAndReturnTriggerAtMostOneAdditionalCheck()
    {
        var plan=new ReceiptPlan();
        var old=signal with {At=now.AddMinutes(-4)};
        plan.Enqueue(old,now,true,true);
        var job=Assert.Single(plan.Start(now));
        for(int i=0;i<20;i++) plan.Enqueue(old,now.AddSeconds(2),true,true);
        Assert.False(plan.Complete(job,read with {Flag=ReadFlag.Unread},old,now.AddSeconds(3)));
        var retry=Assert.Single(plan.Start(now.AddSeconds(3)));
        Assert.True(plan.Complete(retry,read,old,now.AddSeconds(4)));
        Assert.Null(plan.Next);
    }

    [Fact]
    public void MissingMetadataIsExplicitAndCanRecoverWithoutCarryingOverToTheNextReply()
    {
        var plan=new ReceiptPlan();
        var n=Note.From(signal);
        plan.Enqueue(signal,now,true,false);
        Assert.False(plan.Unconfirmed(n));
        Assert.False(plan.Complete(Assert.Single(plan.Start(now)),null,signal,now));
        Assert.True(plan.Unconfirmed(n));
        Assert.False(plan.Unconfirmed(n with {Agent=Agent.Claude}));
        Assert.False(plan.Unconfirmed(n with {At=now}));
        plan.Enqueue(signal,now.AddSeconds(2),true,true);
        Assert.False(plan.Complete(Assert.Single(plan.Start(now.AddSeconds(2))),
            read with {Flag=ReadFlag.Unread},signal,now.AddSeconds(2)));
        Assert.False(plan.Unconfirmed(n));
        plan.Enqueue(signal,now.AddSeconds(4),true,true);
        Assert.False(plan.Complete(Assert.Single(plan.Start(now.AddSeconds(4))),
            read with {Updated=0},signal,now.AddSeconds(4)));
        Assert.True(plan.Unconfirmed(n));
        plan.Ignore(id,n.At);
        Assert.False(plan.Unconfirmed(n));
        Assert.Null(plan.Next);
    }

    [Fact]
    public void ExpiredJobsNeverStartEvenIfTheComputerWasAsleep()
    {
        var plan=new ReceiptPlan();
        plan.Enqueue(signal,now,true,false);
        Assert.Empty(plan.Start(now.AddDays(1)));
        Assert.Null(plan.Next);
        Assert.Equal(0,plan.Count);
    }

    [Fact]
    public void BatchCannotConsultMoreThanTheInboxLimit()
    {
        var plan=new ReceiptPlan();
        for (int i=0;i<SessionInbox.Limit+2;i++)
            plan.Enqueue(signal with {Session=Guid.NewGuid(),At=signal.At.AddSeconds(-i)},now,true,false);
        var jobs=plan.Start(now);
        Assert.Equal(SessionInbox.Limit,jobs.Length);
        Assert.Equal(signal.At,jobs[0].Signal.At);
        Assert.Equal(2,plan.Start(now).Length);
    }

    [Fact]
    public void MixedDigestRemovesOnlyTheReadEventAndNeverPullsInUnrelatedHistory()
    {
        var folder=Directory.CreateTempSubdirectory("trasto-guard-");
        try
        {
            string path=Path.Combine(folder.FullName,"ledger.json");
            var ledger=new ReadLedger(path,now.AddHours(-1));
            var other=signal with {Session=Guid.NewGuid(),At=signal.At.AddMinutes(-5)};
            var claude=signal with {Agent=Agent.Claude};
            var newer=signal with {At=now};
            var latest=new[]{signal,other,claude};
            var snapshot=ledger.Rows([],new[]{signal,claude},now,false);
            Assert.Equal(2,snapshot.Length);
            var plan=new ReceiptPlan();
            plan.Enqueue(signal,now,true,false);
            var job=Assert.Single(plan.Start(now));
            Assert.True(plan.Complete(job,read,signal,now));
            ledger.Mark([Note.From(signal)],now);
            var restored=new ReadLedger(path,now,initialize:false);
            Assert.True(restored.Saved);
            Assert.Equal(Agent.Claude,Assert.Single(restored.Remaining(snapshot,latest,now)).Last.Agent);
            Assert.Equal(2,restored.Rows([],latest,now,false).Length);
            Assert.True(restored.Unread(Note.From(newer)));
            Assert.False(restored.Unread(Note.From(signal)));
            Assert.Empty(restored.Remaining(snapshot,[newer,claude with {At=now}],now));
            Assert.Empty(restored.Remaining(snapshot,latest,now.AddDays(1)));
            Assert.DoesNotContain("Demo",File.ReadAllText(path));
        }
        finally {folder.Delete(recursive:true);}
    }
}
