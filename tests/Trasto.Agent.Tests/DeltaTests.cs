using System.Text;
using System.Text.Json;
using Trasto.Decisions;
using Xunit;

namespace Trasto.Agent.Tests;

public sealed class DeltaTests
{
    readonly Books _books = new();
    Memory _memory = new(1, "replay", null, null);

    async Task<Receipt> Observe(string? ack = null)
    {
        Request request = ack is null ? new("guard") : new("ack", ack);
        var outcome = await new Lookout(_books, new Clock()).HandleAsync(request, _memory, default);
        Assert.True(outcome.Next.Valid(_books.Source,Clock.Now));
        _memory = outcome.Next;
        return outcome.Receipt;
    }

    void Overlap(int? login, int? cart, int loginPassed=40, int cartPassed=17)
    {
        _books.Set["again.json"] = _books.Again with { Checks = [
            _books.Again.Checks[0] with { SharedFailures=login, Passed=loginPassed },
            _books.Again.Checks[1] with { SharedFailures=cart, Passed=cartPassed }
        ]};
    }

    static MemoryStream Trx(int mask, int ago, bool backwards=false)
    {
        int count=0;
        var rows = new StringBuilder();
        for (int p=0; p<6; p++)
        {
            int n=backwards?6-p:p+1;
            bool failed=(mask & (1<<(n-1)))!=0;
            if (failed) count++;
            rows.Append($"""
                <UnitTestResult testName="PRIVATE_{n}" testId="12345678-1000-4000-abcd-{n:D12}" outcome="{(failed?"Failed":"Passed")}"/>
                """);
        }
        var at=Wire.Stamp(Clock.Now.AddMinutes(-ago));
        string report=$"""
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
            <Times start="{at}" finish="{at}" />
            <Results>{rows}</Results>
            <ResultSummary outcome="{(count==0?"Completed":"Failed")}">
              <Counters total="6" executed="6" passed="{6-count}" failed="{count}" />
            </ResultSummary>
            </TestRun>
            """;
        return new(Encoding.UTF8.GetBytes(report));
    }

    [Fact]
    public void ExhaustiveSixTestTransitionsUseIdsInsteadOfRowsOrCounts()
    {
        for(int left=0;left<64;left++)
        for(int right=0;right<64;right++)
        {
            using var a=Trx(left,20);
            using var b=Trx(right,10,true);
            var pair=TrxReader.CompareDetailed(b,a,Clock.Now,true);
            static int Bits(int set)=>System.Numerics.BitOperations.PopCount((uint)set);
            Assert.Equal(6-Bits(left),pair.First.Passed);
            Assert.Equal(6-Bits(right),pair.Retry.Passed);
            Assert.Equal(new FailureDelta(Bits(left&~right),Bits(left&right),Bits(right&~left)),pair.Changes);
        }
    }

    [Fact]
    public async Task SameNumberOfFailuresCanHideADifferentBrokenTest()
    {
        Overlap(1,1,38,17);
        var first=await Observe();
        Assert.Equal("new-failure",first.Reason);
        Assert.Equal("show",first.Delivery);
        Assert.Equal(new FailureDelta(1,2,1),first.Night!.Changes);
        var wire=JsonSerializer.SerializeToUtf8Bytes(first,Wire.Strict);
        var entry=DeskRecord.From(Wire.Read<Receipt>(wire),Clock.Now);
        Assert.Equal(first.Night.Changes,NightMemory.Changes(entry.Guard!.Lanes));
        Assert.Equal("repeat",(await Observe()).Delivery);
        Assert.Equal("read",(await Observe(first.Ticket)).Delivery);
        Assert.Equal("read",(await Observe()).Delivery);
        var saved=_memory;
        Overlap(2,1,38,17);
        Assert.Equal("conflicting-night",(await Observe()).Reason);
        Assert.Equal(saved,_memory);
    }

    [Fact]
    public async Task NewEvidenceOfAllNewFailuresCanBeShownAndCleared()
    {
        Overlap(0,0,38,17);
        var broken=await Observe();
        Assert.Equal(new FailureDelta(3,0,3),broken.Night!.Changes);
        Assert.Equal("new-failure",broken.Reason);
        Assert.True(DeskRecord.From(broken,Clock.Now).Pending);
        _books.Set["again.json"] = _books.Again with { Checks = _books.Again.Checks.Select(x=>x with
            { RunNumber=x.RunNumber+1, CompletedUtc=Wire.Stamp(Clock.Now.AddMinutes(-1)), Passed=x.Total }).ToArray() };
        var fixedRun=await Observe();
        Assert.Equal("withdraw",fixedRun.Delivery);
        Assert.Equal(new FailureDelta(3,0,0),fixedRun.Night!.Changes);
        Assert.False(DeskRecord.From(fixedRun,Clock.Now).Pending);
    }

    [Fact]
    public async Task LegacyAndPartialDataNeverInventAnIdentityMatch()
    {
        var bare=await Observe();
        string json=JsonSerializer.Serialize(bare,Wire.Strict);
        Assert.DoesNotContain("changes",json,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sharedFailures",json,StringComparison.OrdinalIgnoreCase);
        Assert.Equal("still-failing",bare.Reason);
        _memory=new(1,"replay",null,null);
        Overlap(null,0);
        var partial=await Observe();
        Assert.Null(partial.Night!.Changes);
        Assert.Equal("still-failing",partial.Reason);
        var invented=partial with { Night=partial.Night with { Changes=new(3,0,1) } };
        Assert.Throws<InvalidDataException>(()=>DeskRecord.From(invented,Clock.Now));
    }

    [Theory]
    [InlineData(-1,1,39,17)]
    [InlineData(0,2,40,16)]
    [InlineData(1,0,40,17)]
    [InlineData(0,0,0,17)]
    [InlineData(0,0,39,0)]
    public async Task CountsMustDescribeRealizableSets(int left, int right, int login, int cart)
    {
        Overlap(left,right,login,cart);
        var receipt=await Observe();
        Assert.Equal("unknown",receipt.State);
        Assert.Null(_memory.Guard);
    }

    [Fact]
    public async Task FirstReportCannotPredictItsRerun()
    {
        _books.First.Checks[0]=_books.First.Checks[0] with { SharedFailures=0 };
        Assert.Equal("invalid-night",(await Observe()).Reason);
        Assert.Equal([Slot.Night],_books.Requested);
    }

    [Fact]
    public async Task CorrectedSummaryCannotDropEvidenceDuringTheSameBatch()
    {
        Overlap(0,1);
        var live=await Observe();
        var before=DeskRecord.From(live,Clock.Now);
        _books.Set["again.json"]=_books.Set["repaired.json"];
        var result=await Observe();
        Assert.Equal("conflicting-night",result.Reason);
        Assert.Equal(live.Ticket,_memory.Guard!.Ticket);
        Assert.True(before.Pending);
        Assert.Throws<InvalidDataException>(()=>DeskRecord.From(live with
            { Night=live.Night! with { Changes=null } },Clock.Now));
        Assert.Throws<InvalidDataException>(()=>DeskRecord.From(live with
            { Night=live.Night! with { Changes=new(3,0,1) } },Clock.Now));
        Assert.Throws<InvalidDataException>(()=>DeskRecord.From(live with { Reason="new-failure" },Clock.Now));
    }
}
