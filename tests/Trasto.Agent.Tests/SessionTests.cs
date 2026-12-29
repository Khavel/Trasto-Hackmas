using System.Text.Json;
using Xunit;

namespace Trasto.Agent.Tests;

public sealed class SessionTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("trasto-test-").FullName;
    readonly Books books = new();
    string FileName => Path.Combine(root, ".trasto-replay.json");
    Session Open() => new(root, books, new Clock());

    [Fact]
    public async Task PrivateMemorySurvivesProcessBoundariesWithoutDocuments()
    {
        var guard = await Open().RunAsync(new("guard"), default);
        await Open().RunAsync(new("ack", guard.Ticket), default);
        var offer = await Open().RunAsync(new("checkout", FirstCents:500), default);
        var reloaded = await Open().RunAsync(new("guard"), default);
        Assert.Equal(guard.Ticket, reloaded.Ticket);
        Assert.Equal("read", reloaded.Delivery);
        Assert.Equal("show", offer.Delivery);
        Assert.Equal("repeat", (await Open().RunAsync(new("checkout", FirstCents:500), default)).Delivery);
        var content = File.ReadAllText(FileName);
        Assert.DoesNotContain("Plan", content);
        Assert.DoesNotContain("http", content);
        Assert.DoesNotContain("clause", content);
        Assert.Empty(Directory.GetFiles(root, "*.tmp"));
        Assert.True(new FileInfo(FileName).Length < 2048);
    }

    [Fact]
    public async Task BrowseLeavesNoFootprint()
    {
        Assert.Equal("no-intent", (await Open().RunAsync(new("browse"), default)).Reason);
        Assert.Empty(books.Requested);
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public async Task OnlyOneSessionOwnsAnObservation()
    {
        using (var competing = new FileStream(FileName + ".lock", FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None))
        {
            var result = await Open().RunAsync(new("guard"), default);
            Assert.Equal("busy", result.Reason);
            Assert.Empty(books.Requested);
        }
        Assert.Equal("show", (await Open().RunAsync(new("guard"), default)).Delivery);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"schema":1,"source":"box","guard":null,"checkout":null}""")]
    [InlineData("""{"schema":1,"source":"replay","guard":{"batchNumber":2,"lanes":[null],"ticket":null,"read":true},"checkout":null}""")]
    [InlineData("""{"schema":1,"source":"replay","guard":null,"checkout":{"checkedUtc":"2026-12-27T06:00:00Z","firstCents":200,"renewalCents":400,"ticket":"bad","read":false}}""")]
    public async Task InvalidMemoryCannotTriggerAReadOrGetOverwritten(string text)
    {
        File.WriteAllText(FileName, text);
        var receipt = await Open().RunAsync(new("guard"), default);
        Assert.Equal("invalid-memory", receipt.Reason);
        Assert.Empty(books.Requested);
        Assert.Equal(text, File.ReadAllText(FileName));
        Assert.DoesNotContain("bad", JsonSerializer.Serialize(receipt));
    }

    [Fact]
    public async Task CancellationPreservesTheLastGoodObservation()
    {
        var first = await Open().RunAsync(new("guard"), default);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var result = await Open().RunAsync(new("ack", first.Ticket), cancellation.Token);
        Assert.Equal("interrupted", result.Reason);
        Assert.Equal("repeat", (await Open().RunAsync(new("guard"), default)).Delivery);
    }

    [Fact]
    public async Task ReplayIsExplicitAndBounded()
    {
        Samples.Write(root, Clock.Now);
        var shelf = Wire.Read<Shelf>(File.ReadAllBytes(Path.Combine(root,"shelf.json")));
        var local = new Session(root, new ReplayShelf(root, shelf), new Clock());
        Assert.Equal("show", (await local.RunAsync(new("guard"), default)).Delivery);
        File.WriteAllBytes(Path.Combine(root,"again.json"), new byte[16385]);
        var receipt = await local.RunAsync(new("guard"), default);
        Assert.Equal("too-large", receipt.Reason);
        Assert.Null(receipt.Night);
        Assert.Equal("replay", receipt.Source);
        Assert.Throws<IOException>(() => Samples.Write(root, Clock.Now));
    }

    public void Dispose()
    {
        // Only the files of the fresh per-test directory. Never follow a directory tree.
        foreach (var file in Directory.EnumerateFiles(root)) File.Delete(file);
        Directory.Delete(root);
    }
}
