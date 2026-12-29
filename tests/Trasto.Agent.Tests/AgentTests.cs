using System.Text;
using System.Text.Json;
using Xunit;

namespace Trasto.Agent.Tests;

sealed class Clock : TimeProvider
{
    internal static readonly DateTimeOffset Now = new(2026, 12, 27, 8, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class Books : IShelf
{
    public string Source => "replay";
    internal readonly Dictionary<string, object> Set = Samples.Documents(Clock.Now);
    internal Batch First => (Batch)Set["night.json"];
    internal Batch Again => (Batch)Set["again.json"];
    internal Conditions Terms => (Conditions)Set["terms.json"];
    internal readonly List<Slot> Requested = [];

    public Task<Document> ReadAsync(Slot slot, CancellationToken ct)
    {
        Requested.Add(slot);
        ct.ThrowIfCancellationRequested();
        if (!Set.TryGetValue(slot.ToString().ToLowerInvariant() + ".json", out var value))
            return Task.FromResult(new Document(null, "missing-report"));
        return Task.FromResult(new Document(value is string raw ? Encoding.UTF8.GetBytes(raw)
            : JsonSerializer.SerializeToUtf8Bytes(value, Wire.Strict)));
    }
}

public sealed class AgentTests
{
    readonly Books books = new();
    Memory memory = new(1, "replay", null, null);
    async Task<Receipt> Observe(string action = "guard", string? ticket = null, int first = 500)
    {
        var outcome = await new Lookout(books, new Clock()).HandleAsync(new(action, ticket, first), memory, default);
        memory = outcome.Next;
        Assert.True(memory.Valid("replay", Clock.Now));
        Assert.False(memory.Valid("box", Clock.Now));
        return outcome.Receipt;
    }

    [Fact]
    public async Task RechecksOnlyFailuresAndResolvesSupersededNotices()
    {
        var result = await Observe();
        Assert.Equal("show", result.Delivery);
        Assert.Equal("still-failing", result.Reason);
        Assert.Equal(["night", "again"], result.Reads.Select(x => x.Slot));
        Assert.All(result.Reads, row => Assert.Equal(0, row.Calls));
        var pending = Assert.Single(NightMemory.Issues(result.Night!.Lanes));
        Assert.Equal("cart", pending.Lane);
        Assert.Equal(45, pending.RunNumber);
        Assert.Equal(1, pending.Total - pending.Passed);
        Assert.Equal("repeat", (await Observe()).Delivery);
        Assert.Equal(result.Ticket, memory.Guard!.Ticket);
        books.Set["again.json"] = books.Set["repaired.json"];
        var recovered = await Observe();
        Assert.Equal("quiet", recovered.State);
        Assert.Equal("recovered", recovered.Reason);
        Assert.Equal("withdraw", recovered.Delivery);
        Assert.Null(recovered.Ticket);
        Assert.Equal("none", (await Observe()).Delivery);
        Assert.Equal("obsolete-ticket", (await Observe("ack", result.Ticket)).Reason);
    }

    [Fact]
    public async Task RecheckingAnUnchangedRunDoesNotRewritePersonalStorage()
    {
        await Observe();
        var old = memory;
        var next = await Observe();
        Assert.Equal("repeat", next.Delivery);
        Assert.Same(old, memory);
        Assert.Equal(2, next.Reads.Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FixingOnlyOneOfTwoFailuresCannotReviveOrRepeatAnotherNudge(bool seen)
    {
        var login = books.Again.Checks[0];
        books.Again.Checks[0] = login with { Passed = 39 };
        var old = await Observe();
        Assert.Equal(2, NightMemory.Issues(old.Night!.Lanes).Length);
        if (seen) await Observe("ack", old.Ticket);
        books.Again.Checks[0] = login with { RunNumber = 43, CompletedUtc = Wire.Stamp(Clock.Now.AddMinutes(-11)) };
        var partial = await Observe();
        Assert.Equal("cart", Assert.Single(NightMemory.Issues(partial.Night!.Lanes)).Lane);
        Assert.Equal(seen ? "read" : "repeat", partial.Delivery);
        Assert.Equal(old.Ticket, partial.Ticket);
        Assert.Equal(43, memory.Guard!.Lanes.Single(x => x.First.Lane == "login").Current.RunNumber);
        Assert.Equal("read", (await Observe("ack", old.Ticket)).Delivery);
        var cart = books.Again.Checks[1];
        books.Again.Checks[1] = cart with { RunNumber = 46, CompletedUtc = Wire.Stamp(Clock.Now) };
        var fresh = await Observe();
        Assert.Equal("show", fresh.Delivery);
        Assert.NotEqual(old.Ticket, fresh.Ticket);
        Assert.Equal("obsolete-ticket", (await Observe("ack", old.Ticket)).Reason);
        Assert.False(memory.Guard.Read);
    }

    [Theory]
    [InlineData("guard", 43)]
    [InlineData("checkout", 25)]
    public async Task AcknowledgementsExpireWithTheirObservationWithoutTouchingTheSource(string action, int age)
    {
        var offered = await Observe(action);
        var earlier = memory;
        var boundary = Clock.Now.AddDays(1).AddMinutes(-age);
        var request = new Request("ack", offered.Ticket);
        var reads = books.Requested.Count;
        var within = await new Lookout(books, new AsOf(boundary.AddTicks(-1))).HandleAsync(request, memory, default);
        Assert.Equal("acknowledged", within.Receipt.Reason);
        var expired = await new Lookout(books, new AsOf(boundary)).HandleAsync(request, memory, default);
        Assert.Equal("obsolete-ticket", expired.Receipt.Reason);
        Assert.Equal("none", expired.Receipt.Delivery);
        Assert.Same(earlier, expired.Next);
        Assert.Equal(reads, books.Requested.Count);
    }

    sealed class AsOf(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task AcknowledgementIsScopedToTheExactEvent()
    {
        var guard = await Observe();
        var offer = await Observe("checkout");
        int before = books.Requested.Count;
        Assert.Equal("read", (await Observe("ack", guard.Ticket)).Delivery);
        Assert.True(memory.Guard!.Read);
        Assert.False(memory.Checkout!.Read);
        Assert.Equal(before, books.Requested.Count);
        Assert.Equal("read", (await Observe()).Delivery);
        Assert.Equal("repeat", (await Observe("checkout")).Delivery);
        Assert.Equal("read", (await Observe("ack", offer.Ticket)).Delivery);
        Assert.Equal("read", (await Observe("checkout")).Delivery);
        var pending = books.Again.Checks.Single(c => c.Lane == "cart");
        books.Again.Checks[1] = pending with { RunNumber = 46, CompletedUtc = Wire.Stamp(Clock.Now), Passed = 15 };
        var next = await Observe();
        Assert.Equal("show", next.Delivery);
        Assert.NotEqual(guard.Ticket, next.Ticket);
        Assert.Equal("obsolete-ticket", (await Observe("ack", guard.Ticket)).Reason);
        Assert.False(memory.Guard!.Read);
    }

    [Fact]
    public async Task AnAllGreenNightSkipsTheSecondDocumentAndNeverReadsPrices()
    {
        books.Set["night.json"] = books.First with { Checks = [books.First.Checks[2]] };
        var result = await Observe();
        Assert.Equal("all-passed", result.Reason);
        Assert.Equal("none", result.Delivery);
        Assert.Equal([Slot.Night], books.Requested);
        Assert.Null(result.Night!.Lanes.Single().Latest);
    }

    [Fact]
    public async Task AbsentProofIsNeitherARecoveryNorAPermissionToForget()
    {
        var first = await Observe();
        books.Set.Remove("again.json");
        var result = await Observe();
        Assert.Equal("unknown", result.State);
        Assert.Equal("missing-report", result.Reason);
        Assert.Equal("none", result.Delivery);
        Assert.Equal(first.Ticket, memory.Guard!.Ticket);
    }

    [Fact]
    public async Task ANewBatchCannotDropAnUnresolvedSuite()
    {
        var first = await Observe();
        books.Set["night.json"] = new Batch(1, 28, [new("docs", 17, 8, 8, Wire.Stamp(Clock.Now))]);
        Assert.Equal("conflicting-night", (await Observe()).Reason);
        Assert.Equal(first.Ticket, memory.Guard!.Ticket);
    }

    [Fact]
    public async Task NeverRollBackARepairOrReinterpretTheSameRunNumber()
    {
        var previous = books.Again;
        await Observe();
        books.Set["again.json"] = books.Set["repaired.json"];
        Assert.Equal("recovered", (await Observe()).Reason);
        books.Set["again.json"] = previous;
        Assert.Equal("conflicting-night", (await Observe()).Reason);
        previous.Checks[1] = previous.Checks[1] with { RunNumber = 46, CompletedUtc = Wire.Stamp(Clock.Now) };
        Assert.Equal("conflicting-night", (await Observe()).Reason);
        Assert.Null(memory.Guard!.Ticket);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("""{"schema":1,"batchNumber":1,"checks":[null]}""")]
    [InlineData("""{"schema":1,"batchNumber":1,"checks":null}""")]
    [InlineData("""{"schema":1,"batchNumber":1,"batchNumber":2,"checks":[]}""")]
    [InlineData("""{"schema":1,"batchNumber":1,"checks":[],"private":"never-echo"}""")]
    [InlineData("""{"schema":1,"batchNumber":1,"checks":[{"lane":"never-echo"}]}""")]
    public async Task UnsupportedWireDataIsIsolated(string value)
    {
        books.Set["night.json"] = value;
        var error = await Observe();
        Assert.Equal("unknown", error.State);
        Assert.Null(error.Night);
        Assert.Null(memory.Guard);
        Assert.Single(books.Requested);
        Assert.DoesNotContain("never-echo", JsonSerializer.Serialize(error));
    }

    [Theory]
    [InlineData("batch")]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("duplicate")]
    [InlineData("same-time")]
    [InlineData("future")]
    [InlineData("older")]
    [InlineData("stale")]
    [InlineData("mismatch")]
    [InlineData("impossible")]
    public async Task ContradictoryOrStaleRechecksDoNotCloseOrOpenAnAlert(string kind)
    {
        var prior = await Observe();
        var a = books.Again.Checks[0];
        var b = books.Again.Checks[1];
        books.Set["again.json"] = books.Again with
        {
            BatchNumber = kind == "batch" ? 28 : 27,
            Checks = kind switch
            {
                "missing" => [a],
                "extra" => [a, b, books.First.Checks[2]],
                "duplicate" => [a, a],
                "same-time" => [a, b with { CompletedUtc = books.First.Checks[1].CompletedUtc }],
                "future" => [a, b with { CompletedUtc = Wire.Stamp(Clock.Now.AddSeconds(1)) }],
                "older" => [a with { RunNumber = 40 }, b],
                "stale" => [a with { CompletedUtc = Wire.Stamp(Clock.Now.AddDays(-1)) }, b],
                "mismatch" => [a, b with { Total = b.Total + 1 }],
                "impossible" => [a with { Passed = a.Total + 1 }, b],
                _ => [a,b]
            }
        };
        var result = await Observe();
        Assert.Equal("inconclusive-recheck", result.Reason);
        Assert.Equal("none", result.Delivery);
        Assert.Equal(prior.Ticket, memory.Guard!.Ticket);
    }

    [Fact]
    public async Task BrowseNeverReadsAnythingAndCheckoutNeverTouchesTheNight()
    {
        Assert.Equal("no-intent", (await Observe("browse")).Reason);
        Assert.Empty(books.Requested);
        var alert = await Observe("checkout");
        Assert.Equal([Slot.Terms], books.Requested);
        Assert.Equal("show", alert.Delivery);
        Assert.Equal(22500L, alert.Price!.YearCents);
        Assert.Equal(2000, alert.Price.RenewalCents);
        Assert.Equal(books.Terms.Text, alert.Price.Clause);
        var old = books.Terms;
        books.Set["terms.json"] = books.Set["steady.json"];
        var quiet = await Observe("checkout");
        Assert.Equal("withdraw", quiet.Delivery);
        Assert.Equal(6000L, quiet.Price!.YearCents);
        books.Set["terms.json"] = old;
        Assert.Equal("conflicting-terms", (await Observe("checkout")).Reason);
        books.Set["terms.json"] = old with { CheckedUtc = ((Conditions)books.Set["steady.json"]).CheckedUtc };
        Assert.Equal("conflicting-terms", (await Observe("checkout")).Reason);
    }

    [Fact]
    public async Task WrongPriceOrExpiredEvidenceCannotBeQuoted()
    {
        var original = books.Terms;
        Assert.Equal("different-offer", (await Observe("checkout", first:499)).Reason);
        foreach (var when in new[] { Clock.Now.AddDays(-1), Clock.Now.AddSeconds(1) })
        {
            books.Set["terms.json"] = original with { CheckedUtc = Wire.Stamp(when) };
            var result = await Observe("checkout");
            Assert.Equal("invalid-time", result.Reason);
            Assert.Null(result.Price);
        }
        books.Set["terms.json"] = original with { Text = original.Text + " never-echo" };
        Assert.Equal("unsupported-terms", (await Observe("checkout")).Reason);
        Assert.Null(memory.Checkout);
    }

    [Theory]
    [InlineData("guard unexpected")]
    [InlineData("browse https://example.invalid/")]
    [InlineData("checkout any 500")]
    [InlineData("checkout coffee-es 00005")]
    [InlineData("checkout coffee-es -1")]
    [InlineData("checkout coffee-es 500000000")]
    [InlineData("checkout coffee-es 500 extra")]
    [InlineData("ack x")]
    [InlineData("ack g-123")]
    public void InvalidCommandsNeverCreateRequests(string text) => Assert.Null(Request.Parse(text.Split(' ')));

    [Fact]
    public void ConfigurationCanOnlyNameLocalFixturesOrThreeExplicitBoxIds()
    {
        var shelf = new Shelf("1", "2", "3");
        Assert.True(shelf.Valid(true));
        Assert.False(shelf.Valid(false));
        Assert.False((shelf with { Terms = "2" }).Valid(true));
        Assert.False((shelf with { Terms = "https://example.test/3" }).Valid(true));
        var replay = new Shelf("a.json", "b.json", "c.json");
        Assert.True(replay.Valid(false));
        Assert.False((replay with { Again = "../b.json" }).Valid(false));
        Assert.False((replay with { Again = "123" }).Valid(false));
    }
}
