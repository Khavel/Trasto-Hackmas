using System.Text;
using System.Text.Json;
using Xunit;

namespace Trasto.Agent.Tests;

public sealed class DeskTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("trasto-desk-").FullName;
    readonly Books books = new();
    readonly Clock clock = new();
    static DateTimeOffset Now => Clock.Now;
    DeskMailbox Box => new(folder);

    async Task<Receipt> Get(string topic = "guard")
    {
        var next = await new Lookout(books, clock).HandleAsync(new(topic, FirstCents:500),
            new(1, "replay", null, null), default);
        return next.Receipt;
    }

    static Receipt Cloud(Receipt local) => local with
    {
        Source = "box",
        Reads = local.Reads.Select(x => x with { Calls = 1 }).ToArray()
    };

    DeskRecord[] List()
    {
        var items = Box.List(Now, out var failed);
        Assert.False(failed);
        return items;
    }

    [Fact]
    public async Task OnePopupUntilReadEvenAcrossRestartsAndProducerRestarts()
    {
        var receipt = await Get();
        var sent = Box.Deliver(receipt, Now);
        Assert.True(sent.Pending);
        Assert.False(sent.Announced);
        Assert.True(Box.TryMark(sent, false, Now));
        Assert.False(Box.TryMark(sent, false, Now));
        var pending = Assert.Single(List());
        Assert.True(pending.Announced);
        Assert.True(pending.Pending);
        Assert.True(Box.Deliver(receipt, Now).Announced);
        Assert.True(Box.TryMark(sent, true, Now));
        Assert.False(Box.TryMark(sent, true, Now));
        Assert.True(Box.Deliver(receipt with { Delivery = "repeat" }, Now).Seen);

        var repeated = await Get();
        Assert.NotEqual(receipt.Ticket, repeated.Ticket);
        Assert.True(Box.Deliver(repeated, Now).Seen);
        Assert.False(Assert.Single(List()).Pending);
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Fact]
    public async Task StaleClickCannotAcknowledgeAChangedResult()
    {
        var old = Box.Deliver(await Get(), Now);
        var cart = books.Again.Checks[1];
        books.Again.Checks[1] = cart with { RunNumber = 48, CompletedUtc = Wire.Stamp(Now.AddMinutes(-3)), Passed = 15 };
        var changed = await Get();
        Assert.Throws<InvalidDataException>(() => Box.Deliver(changed with { Ticket = old.Ticket }, Now));
        Assert.NotEqual(old.Ticket, Box.Deliver(changed, Now).Ticket);
        Assert.False(Box.TryMark(old, true, Now));
        Assert.True(Assert.Single(List()).Pending);
    }

    [Fact]
    public async Task RecordedAndCloudPriceAndNightAreFourIndependentChannels()
    {
        var guard = await Get();
        var price = await Get("checkout");
        var cloud = Box.Deliver(Cloud(guard), Now);
        var local = Box.Deliver(guard, Now);
        Box.Deliver(Cloud(price), Now);
        Box.Deliver(price, Now);
        Assert.Equal(4, List().Length);
        Assert.True(Box.TryMark(local, true, Now));
        Assert.Equal(3, List().Count(x => x.Pending));
        Assert.True(List().Single(x => x.FileName == cloud.FileName).Pending);

        books.Set["again.json"] = books.Set["repaired.json"];
        var fixedNight = (await Get()) with { Delivery = "withdraw" };
        Assert.False(Box.Deliver(Cloud(fixedNight), Now).Pending);
        Assert.Throws<InvalidDataException>(() => Box.Deliver(Cloud(guard), Now));
        Assert.False(Box.TryMark(cloud, true, Now));
        Assert.Equal(2, List().Count(x => x.Pending));

        books.Set["terms.json"] = books.Set["steady.json"];
        var flat = (await Get("checkout")) with { Delivery = "withdraw" };
        Assert.Null(Box.Deliver(flat, Now).Ticket);
        Assert.Throws<InvalidDataException>(() => Box.Deliver(price, Now));
        Assert.Equal("box-checkout.local.json", Assert.Single(List(), x => x.Pending).FileName);
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            string body = File.ReadAllText(file);
            foreach (string text in new[] { "Clause", "PriceProof", "Spain", "Café", "IVA", "http", "plan", folder })
                Assert.DoesNotContain(text, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ObsoleteAndMissingEvidenceCannotSilenceAnAlert()
    {
        var initial = await Get();
        var record = Box.Deliver(initial, Now);
        books.Set.Remove("again.json");
        var unknown = await Get();
        Assert.Throws<InvalidDataException>(() => Box.Deliver(unknown, Now));
        Assert.Throws<InvalidDataException>(() => Box.Deliver(initial with
        { ObservedUtc = Wire.Stamp(Now.AddSeconds(-1)) }, Now));
        Assert.True(Assert.Single(List()).Pending);

        var day = Now.AddDays(1);
        Assert.Throws<InvalidDataException>(() => Box.Deliver(initial, day));
        Assert.Empty(Box.List(day, out var errors));
        Assert.False(errors);
        Assert.False(Box.TryMark(record, false, day));
    }

    [Fact]
    public async Task ReviewBothNumbersAndQuoteBeforeAcceptingTheTotal()
    {
        var item = await Get("checkout");
        var cost = item.Price!;
        foreach (var corrupt in new[]
        {
            cost with { Clause = cost.Clause + " go somewhere" },
            cost with { CheckedUtc = Wire.Stamp(Now.AddSeconds(1)) },
            cost with { YearCents = 6000 },
            cost with { FirstCents = 0, YearCents = 22000 },
            cost with { Plan = "unknown" },
            cost with { RenewalCents = -1 }
        })
            Assert.Throws<InvalidDataException>(() => Box.Deliver(item with { Price = corrupt }, Now));
        Assert.Empty(Directory.GetFileSystemEntries(folder));
        var p = Box.Deliver(item, Now);
        Assert.True(p.Pending);
        Assert.True(Box.Deliver(item with { Delivery = "read" }, Now).Seen);
        Assert.True(Box.Deliver(item, Now).Seen);
    }

    [Fact]
    public async Task PendingReservationsAreNotLostWhenARepeatArrivesBeforeDisplay()
    {
        var raw = await Get();
        Box.Deliver(raw, Now);
        var duplicate = Box.Deliver(raw with { Delivery = "repeat" }, Now);
        Assert.False(duplicate.Announced);
        Assert.True(Box.TryMark(duplicate, false, Now));
    }

    [Fact]
    public async Task UnsupportedReceiptsCreateNoFiles()
    {
        var n = await Get();
        var a = n.Night!;
        var first = a.Lanes[0];
        var price = await Get("checkout");
        foreach (var item in new[]
        {
            n with { Event = "browse" }, n with { Schema = 2 }, n with { Source = "other" },
            n with { Reason = "all-passed" }, n with { State = "unknown" },
            n with { Ticket = null }, n with { Ticket = price.Ticket }, n with { Delivery = "withdraw" },
            n with { Night = null }, n with { Price = price.Price },
            n with { Reads = [] }, n with { Reads = [null!] },
            n with { Reads = [new("terms", "read", 0), n.Reads[1]] },
            n with { Reads = [n.Reads[0]] }, n with { Source = "box" },
            n with { ObservedUtc = Wire.Stamp(Now.AddSeconds(5)) },
            n with { Night = a with { Lanes = [null!] } },
            n with { Night = a with { Lanes = [first,first] } },
            n with { Night = a with { Lanes = [first with { Latest = null }] } }
        })
            Assert.Throws<InvalidDataException>(() => Box.Deliver(item, Now));
        Assert.Empty(Directory.GetFileSystemEntries(folder));
    }

    [Fact]
    public async Task ContentionAndMalformedFilesDoNotClearOtherSlotsOrOverwriteThem()
    {
        var n = await Get();
        var record = Box.Deliver(n, Now);
        Box.Deliver(await Get("checkout"), Now);
        string file = Path.Combine(folder, record.FileName);
        using (var competing = new FileStream(file + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(Box.TryMark(record, true, Now));
            Assert.Throws<IOException>(() => Box.Deliver(n, Now));
        }
        Assert.Equal(2, List().Count(x => x.Pending));
        File.WriteAllText(file, "{}");
        var other = Assert.Single(Box.List(Now, out var errors));
        Assert.True(errors);
        Assert.Equal("checkout",other.Topic);
        Assert.Throws<JsonException>(() => Box.Deliver(n, Now));
        Assert.Equal("{}", File.ReadAllText(file));
    }

    [Fact]
    public async Task ReadASingleBoundedJsonDocumentFromStdin()
    {
        var sample = await Get();
        string text = JsonSerializer.Serialize(sample, Wire.Strict);
        static MemoryStream Bytes(string x) => new(Encoding.UTF8.GetBytes(x));
        Assert.Equal(sample.Ticket, (await DeskMailbox.Input(Bytes(text + "\r\n"), default)).Ticket);
        await Assert.ThrowsAsync<JsonException>(() => DeskMailbox.Input(Bytes(text + text), default));
        await Assert.ThrowsAsync<JsonException>(() => DeskMailbox.Input(Bytes("not json"), default));
        await Assert.ThrowsAsync<InvalidDataException>(() => DeskMailbox.Input(Bytes(""), default));
        await Assert.ThrowsAsync<InvalidDataException>(() => DeskMailbox.Input(Bytes(new string(' ', 16385)), default));
    }

    public void Dispose()
    {
        foreach (var item in Directory.EnumerateFiles(folder)) File.Delete(item);
        Directory.Delete(folder);
    }
}
