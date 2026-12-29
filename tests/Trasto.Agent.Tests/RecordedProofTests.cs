using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Trasto.Agent.Tests;

public sealed class RecordedProofTests
{
    // A replay checks the decisions against independently regenerated inputs. It does not attest execution in Fly.
    sealed class RecordedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task ReproduceAllEightDecisionsFromTheOriginalSyntheticInputs()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "sprite-run.json");
        using var proof = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = proof.RootElement;
        Assert.Equal("recorded", root.GetProperty("mode").GetString());
        Assert.Equal("synthetic", root.GetProperty("content").GetString());
        Assert.True(root.GetProperty("removed").GetBoolean());
        var frames = root.GetProperty("receipts").EnumerateArray().ToArray();
        Assert.Equal(8, frames.Length);
        var books = new Books();
        var inputTime = new DateTimeOffset(2026, 12, 27, 9, 56, 4, TimeSpan.Zero);
        foreach (var (name, doc) in Samples.Documents(inputTime)) books.Set[name] = doc;
        Memory memory = new(1, "replay", null, null);
        var tickets = new Dictionary<string, string>(StringComparer.Ordinal);
        string? Ticket(string? id)
        {
            if (id is null) return null;
            if (!tickets.ContainsKey(id)) tickets[id] = "notice-" + (tickets.Count+1);
            return tickets[id];
        }
        int reads = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            if (i == 6)
            {
                books.Set["again.json"] = books.Set["repaired.json"];
                books.Set["terms.json"] = books.Set["steady.json"];
            }
            var expected = frames[i].GetProperty("observation").Deserialize<Receipt>(Wire.Strict)!;
            Assert.True(Wire.Time(expected.ObservedUtc, out var time));
            var request = i switch
            {
                0 => new Request("browse"),
                1 or 2 or 4 or 6 => new Request("guard"),
                3 => new Request("ack", memory.Guard!.Ticket),
                _ => new Request("checkout", FirstCents:500)
            };
            var result = await new Lookout(books, new RecordedClock(time)).HandleAsync(request, memory, default);
            memory = result.Next;
            var actual = result.Receipt;
            Assert.Equal("replay", actual.Source);
            Assert.Equal("box", expected.Source);
            Assert.All(expected.Reads, row => Assert.Equal(1, row.Calls));
            Assert.All(actual.Reads, row => Assert.Equal(0, row.Calls));
            reads += actual.Reads.Length;
            // Keep the meaningful difference between a replay (no HTTP) and the original run explicit.
            var normalized = expected with
            {
                Source = "replay",
                Reads = expected.Reads.Select(row => row with { Calls = 0 }).ToArray()
            };
            Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(normalized),
                JsonSerializer.SerializeToNode(actual with { Ticket = Ticket(actual.Ticket) })), $"Step {i+1}");
        }
        Assert.Equal(root.GetProperty("gatewayReads").GetInt32(), reads);
        Assert.Equal(10, books.Requested.Count);
        Assert.Equal(2, tickets.Count);
    }
}
