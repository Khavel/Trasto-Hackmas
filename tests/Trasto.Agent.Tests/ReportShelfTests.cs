using System.Text;
using System.Text.Json;
using Trasto.Decisions;
using Xunit;

namespace Trasto.Agent.Tests;

public sealed class ReportShelfTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("trasto-reports-").FullName;
    readonly Clock clock = new();
    readonly Shelf reports = new("start.trx","end.trx",Format:"trx");
    string Initial => Path.Combine(root,reports.Night!);
    string Latest => Path.Combine(root,reports.Again!);
    string State => Path.Combine(root,".trasto-replay.json");

    Task<Receipt> Run(string action="guard", string? ticket=null) =>
        new Session(root,reports.Open(root,null,clock),clock)
            .RunAsync(new(action,ticket,500),default);

    static string Report(int minutesAgo, int failing = 1)
    {
        var bytes = TrxExample.Make(Clock.Now.AddMinutes(1-minutesAgo),failing).Retry;
        return Encoding.UTF8.GetString(bytes).Replace("<UnitTestResult ",
            """<UnitTestResult testName="PRIVATE_METHOD" computerName="SECRET_MACHINE" """);
    }

    [Fact]
    public void OnlyAnExplicitPairMayUseTheLargerReportFormat()
    {
        Assert.True(reports.Valid(false));
        Assert.False(reports.Valid(true));
        Assert.True(new Shelf("1","2",Format:"trx").Valid(true));
        foreach (var bad in new[] {
            reports with {Night=null}, reports with {Again=null}, reports with {Terms="terms.json"},
            reports with {Format="TRX"}, reports with {Format=null}, reports with {Night="same.json"},
            reports with {Night="../private.trx"}, reports with {Night="start.trx\n"},
            reports with {Night="end.trx"}, new Shelf("start.json","end.json",Format:"trx")
        })
        {
            Assert.False(bad.Valid(false));
            Assert.False(bad.Valid(true));
        }
        Assert.False(new Shelf("1","2","3",Format:"trx").Valid(true));
        Assert.False(new Shelf("1","1",Format:"trx").Valid(true));
        Assert.DoesNotContain("format", JsonSerializer.Serialize(new Shelf("1","2"),Wire.Strict));
    }

    [Theory]
    [InlineData(0,0,"all-passed",0,0,0)]
    [InlineData(0,1,"new-failure",0,0,1)]
    [InlineData(1,1,"still-failing",0,1,0)]
    [InlineData(1,3,"new-failure",1,0,1)]
    [InlineData(1,0,"recovered",1,0,0)]
    public async Task AlwaysReadBothValidReportsAndOnlyPersistTheAggregates(int a,int b,
        string reason,int fixedCount,int remaining,int fresh)
    {
        File.WriteAllText(Initial,Report(40,a) + new string(' ',16*1024));
        File.WriteAllText(Latest,Report(10,b));
        Assert.Empty((await Run("browse")).Reads);
        Assert.False(File.Exists(State));
        Assert.Equal("unconfigured",(await Run("checkout")).Reason);
        Assert.False(File.Exists(State));
        var result = await Run();
        Assert.Equal(reason,result.Reason);
        Assert.Equal(["night","again"],result.Reads.Select(x=>x.Slot));
        Assert.All(result.Reads,x=>Assert.Equal(0,x.Calls));
        var proof=Assert.IsType<NightProof>(result.Night);
        Assert.Equal(new FailureDelta(fixedCount,remaining,fresh),proof.Changes);
        var lane=Assert.Single(proof.Lanes);
        Assert.Equal("trx",lane.First.Lane);
        Assert.Equal(proof.BatchNumber,lane.First.RunNumber);
        Assert.Equal(remaining,lane.Latest!.SharedFailures);
        Assert.Equal(b!=0,DeskRecord.From(result,Clock.Now).Pending);
        foreach (string text in new[] { File.ReadAllText(State),JsonSerializer.Serialize(result,Wire.Strict) })
        foreach (string fragment in new[] {"PRIVATE_METHOD","SECRET_MACHINE","d0c0cafe","testId","start.trx","end.trx",root})
            Assert.DoesNotContain(fragment,text);
        Assert.True(new FileInfo(State).Length < 1024);
    }

    [Fact]
    public async Task OnlyAProvenFixCanWithdrawEvenAfterAnAcknowledgement()
    {
        File.WriteAllText(Initial,Report(60,3));
        File.WriteAllText(Latest,Report(50,3));
        var initial=await Run();
        Assert.Equal("still-failing",initial.Reason);
        Assert.Equal("repeat",(await Run()).Delivery);
        Assert.Empty((await Run("ack",initial.Ticket)).Reads);
        Assert.Equal("read",(await Run()).Delivery);
        var snapshot=File.ReadAllText(State);
        File.Delete(Latest);
        Assert.Equal("missing-report",(await Run()).Reason);
        foreach(var body in new[] {
            Report(65,0), Report(60,0), Report(50,0), Report(51,0),
            Report(40,0).Replace("d0c0cafe","d0c0caff"),
            Report(40,0).Replace("47ec00000003","47ec00000002"),
            Report(40,0).Replace("outcome=\"Passed\"","outcome=\"Skipped\""),
            Report(40,0).Replace("total=\"3\"","total=\"4\""),
            "<TestRun>", "{}", Report(-1,0), Report(40,0).Substring(0,150)
        })
        {
            File.WriteAllText(Latest,body);
            var missing=await Run();
            Assert.Equal("unknown",missing.State);
            Assert.Equal("none",missing.Delivery);
            Assert.Equal(snapshot,File.ReadAllText(State));
        }
        File.WriteAllText(Latest,Report(30,1));
        var changed=await Run();
        Assert.Equal("show",changed.Delivery);
        Assert.Equal("new-failure",changed.Reason);
        Assert.NotEqual(initial.Ticket,changed.Ticket);
        Assert.Equal("obsolete-ticket",(await Run("ack",initial.Ticket)).Reason);
        File.WriteAllText(Latest,Report(15,0));
        var clear=await Run();
        Assert.Equal("withdraw",clear.Delivery);
        Assert.False(DeskRecord.From(clear,Clock.Now).Pending);
        Assert.Equal("none",(await Run()).Delivery);
        File.WriteAllText(Latest,Report(30,1));
        Assert.Equal("conflicting-night",(await Run()).Reason);
    }

    [Fact]
    public async Task StopAtAnInvalidFirstDocumentAndPreserveTheByteBound()
    {
        foreach(string value in new[] {"not XML",Report(1440),Report(-2),Report(20).Replace("Passed","Failed")})
        {
            File.WriteAllText(Initial,value);
            var result=await Run();
            Assert.Equal("invalid-document",result.Reason);
            Assert.Single(result.Reads);
            Assert.False(File.Exists(State));
        }
        const int cap=2*1024*1024;
        File.WriteAllText(Initial,Report(5).PadRight(cap));
        File.WriteAllText(Latest,Report(2).PadRight(cap+1));
        var tooBig=await Run();
        Assert.Equal("too-large",tooBig.Reason);
        Assert.Equal(2,tooBig.Reads.Length);
        Assert.False(File.Exists(State));
        File.WriteAllText(Latest,Report(2));
        Assert.Equal("still-failing",(await Run()).Reason);
        await File.AppendAllTextAsync(Initial," ");
        Assert.Single((await Run()).Reads);
    }

    [Fact]
    public async Task NoTrxClaimsByJsonOrInvalidReceipts()
    {
        File.WriteAllText(Initial,Report(80,0));
        File.WriteAllText(Latest,Report(40,1));
        var result=await Run();
        var proof=result.Night!;
        var pair=Assert.Single(proof.Lanes);
        var books=new Books();
        books.Set["night.json"]=new Batch(1,proof.BatchNumber,[pair.First]);
        var output=await new Lookout(books,clock).HandleAsync(new("guard"),new(1,"replay",null,null),default);
        Assert.Equal("invalid-night",output.Receipt.Reason);
        Assert.Single(output.Receipt.Reads);
        foreach (var bad in new[]{
            pair with { Latest=null },
            pair with { Latest=pair.Latest! with { SharedFailures=null } },
            pair with { Latest=pair.Latest! with { RunNumber=pair.Latest.RunNumber+1 } },
            pair with { First=pair.First with {RunNumber=pair.First.RunNumber-1} }
        })
            Assert.Throws<InvalidDataException>(()=>DeskRecord.From(
                result with { Night=proof with { Lanes=[bad] } },Clock.Now));
        Assert.Throws<InvalidDataException>(()=>DeskRecord.From(
            result with { Night=proof with { BatchNumber=proof.BatchNumber-1 } },Clock.Now));
        Assert.Throws<InvalidDataException>(()=>DeskRecord.From(
            result with { Night=proof with { Lanes=[pair,new(books.Again.Checks[0],null)] } },Clock.Now));
    }

    public void Dispose()=>Directory.Delete(root,true);
}
