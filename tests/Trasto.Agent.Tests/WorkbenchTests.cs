using System.Text.Json;
using Trasto.Workbench;
using Xunit;
using BrowserSession = Trasto.Workbench.Session;

namespace Trasto.Agent.Tests;

public sealed class WorkbenchTests
{
    readonly BrowserSession _browser = new();

    static async Task<Snapshot> Send(BrowserSession session, string input)
    {
        string result = await session.RunAsync(input);
        Assert.DoesNotContain("g-", result, StringComparison.Ordinal);
        Assert.DoesNotContain("p-", result, StringComparison.Ordinal);
        var summary = JsonSerializer.Deserialize(result, BrowserSession.Json.Snapshot)!;
        if (summary.Receipt is { } receipt)
        {
            Assert.Null(receipt.Ticket);
            Assert.Equal("workbench", receipt.Source);
            Assert.All(receipt.Reads, row => Assert.Equal(0, row.Calls));
        }
        return summary;
    }

    Task<Snapshot> Step(string topic, string mode = "normal", int login = 0, int cart = 1,
        int first = 500, int renewal = 2000, bool advance = false) =>
        Send(_browser, JsonSerializer.Serialize(new Input(topic,mode,login,cart,first,renewal,advance), BrowserSession.Json.Input));

    [Fact]
    public async Task RecreatesTheLiveSequenceWithoutAConnector()
    {
        var path = new[] { "browse","guard","guard","read-guard","guard","checkout","guard","checkout" };
        var deliveries = new[] { "none","show","repeat","read","read","show","withdraw","withdraw" };
        int[] reads = [0,2,2,0,2,1,2,1];
        for (int i = 0; i < path.Length; i++)
        {
            var step = await Step(path[i], cart:i == 6 ? 0 : 1, renewal:i == 7 ? 500 : 2000);
            Assert.Null(step.Error);
            Assert.Equal(i+1, step.Steps);
            Assert.Equal(deliveries[i], step.Receipt!.Delivery);
            Assert.Equal(reads[i], step.Receipt.Reads.Length);
            Assert.Equal(reads.Take(i+1).Sum(), step.Documents);
            if (i == 5) Assert.Equal(22500, step.Receipt.Price!.YearCents);
            if (i != 7) continue;
            Assert.Equal("none", step.Guard);
            Assert.Equal("none", step.Price);
            Assert.Equal(2, step.Alerts);
            Assert.Equal(10, step.Documents);
        }
    }

    [Theory]
    [InlineData("missing","unconfigured")]
    [InlineData("old","inconclusive-recheck")]
    [InlineData("incomplete","inconclusive-recheck")]
    [InlineData("other","inconclusive-recheck")]
    public async Task FailedRecheckPreservesTheLastReliableWarning(string mode, string why)
    {
        await Step("guard");
        var step = await Step("guard",mode,cart:0);
        Assert.Equal("unknown",step.Receipt!.State);
        Assert.Equal(why,step.Receipt.Reason);
        Assert.Equal("pending",step.Guard);
        Assert.Equal(1,step.Failures);
        Assert.Equal("repeat",(await Step("guard")).Receipt!.Delivery);
        Assert.Equal("withdraw",(await Step("guard",cart:0)).Receipt!.Delivery);
    }

    [Theory]
    [InlineData("missing","unconfigured")]
    [InlineData("old","invalid-time")]
    [InlineData("other","different-offer")]
    [InlineData("different-plan","invalid-terms")]
    public async Task DifferentTermsDoNotRemovePriceEvidence(string mode,string why)
    {
        await Step("checkout");
        await Step("read-price");
        var step = await Step("checkout",mode,first:0,renewal:0);
        Assert.Equal("unknown",step.Receipt!.State);
        Assert.Equal(why,step.Receipt.Reason);
        Assert.Equal("read",step.Price);
        Assert.Equal("read",(await Step("checkout")).Receipt!.Delivery);
        Assert.Equal("withdraw",(await Step("checkout",renewal:0)).Receipt!.Delivery);
    }

    [Fact]
    public async Task UpdatingASingleLaneOrAWholeBatchChangesOnlyTheRightDelivery()
    {
        await Step("guard",login:2,cart:1);
        await Step("read-guard");
        Assert.Equal("read",(await Step("guard",login:0,cart:1)).Receipt!.Delivery);
        Assert.Equal("read",(await Step("guard",login:0,cart:1)).Receipt!.Delivery);
        Assert.Equal("show",(await Step("guard",advance:true)).Receipt!.Delivery);
        var clean = await Step("guard","green");
        Assert.Single(clean.Receipt!.Reads);
        Assert.Equal("all-passed",clean.Receipt.Reason);
        Assert.Equal("withdraw",clean.Receipt.Delivery);
        Assert.Equal("none",(await Step("guard","green")).Receipt!.Delivery);
        Assert.Equal("show",(await Step("guard")).Receipt!.Delivery);
    }

    [Fact]
    public async Task TwoSessionsAreIndependentAndResetForgetsBothTopics()
    {
        await Step("guard");
        await Step("checkout");
        Assert.Equal("pending",(await Step("read-guard")).Price);
        var other = await Send(new(),"""{ "event": "browse" }""");
        Assert.Equal(0,other.Documents);
        Assert.Equal("none",other.Price);
        Assert.Equal("none",other.Guard);
        var state=await Step("reset");
        Assert.Equal(new Snapshot(null,0,"none","none",0,0,0),state);
        Assert.Equal("no-ticket",(await Step("read-price")).Error);
        Assert.Equal("no-ticket",(await Step("read-guard")).Error);
        Assert.Equal("show",(await Step("guard")).Receipt!.Delivery);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("""{"event":"read-price","ticket":"untrusted"}""")]
    [InlineData("""{"event":"guard","mode":"normal","login":3}""")]
    [InlineData("""{"event":"guard","cart":-1}""")]
    [InlineData("""{"event":"guard","event":"checkout"}""")]
    [InlineData("""{"event":null}""")]
    [InlineData("""{"event":"checkout","first":-1}""")]
    [InlineData("""{"event":"checkout","renewal":100000000}""")]
    [InlineData("""{"event":"checkout","mode":"incomplete"}""")]
    [InlineData("""{"event":"box","url":"not-supported"}""")]
    public async Task InvalidChoicesProduceNoEvent(string input)
    {
        var seen=await Step("checkout");
        var failed=await Send(_browser,input);
        Assert.Equal("invalid-request",failed.Error);
        Assert.Equal(seen.Price,failed.Price);
        Assert.Equal(1,failed.Steps);
        Assert.Equal(1,failed.Documents);
        Assert.Equal("invalid-request",(await Send(_browser,new string('X',513))).Error);
        Assert.Equal("repeat",(await Step("checkout")).Receipt!.Delivery);
    }

    [Fact]
    public async Task ExhaustiveMoneyBoundariesAndMixedEventsStayConsistent()
    {
        int[] values = [0,1,9,10,99,100,101,499,500,999,1099,99_999_999];
        foreach (var first in values)
        foreach (var renewal in values)
        {
            var price = await Step("checkout", first:first, renewal:renewal);
            Assert.Null(price.Error);
            Assert.Equal(first + renewal*11L,price.Receipt!.Price!.YearCents);
            Assert.Equal(first<renewal?"pending":"none",price.Price);
            Assert.Equal(first<renewal?"alert":"quiet",price.Receipt.State);
            var night = await Step("guard",login:first%3,cart:renewal%2);
            Assert.Equal(price.Price,night.Price);
            Assert.Equal(first%3+renewal%2,night.Failures);
        }
    }

    [Fact]
    public async Task FailsClosedAtTheSessionBudgetAndCanStartFresh()
    {
        string read="""{"event":"browse"}""";
        for(int i=0;i<4096;i++)await _browser.RunAsync(read);
        var over=await Step("guard");
        Assert.Equal("reset-needed",over.Error);
        Assert.Equal(4096,over.Steps);
        await Step("reset");
        Assert.Equal("show",(await Step("guard")).Receipt!.Delivery);
    }
}
