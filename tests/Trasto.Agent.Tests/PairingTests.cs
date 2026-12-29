using System.Text.Json;
using Xunit;

namespace Trasto.Agent.Tests;

public sealed class PairingTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("trasto-trx-").FullName;
    string Out => Path.Combine(dir, "safe");
    const string A = "cafecafe-0000-4872-abcd-000000000001";
    const string B = "cafecafe-0000-4872-abcd-000000000002";
    const string C = "cafecafe-0000-4872-abcd-000000000003";

    string Make(string name, int min, bool green, string id1 = A, string id2 = B)
    {
        var path = Path.Combine(dir, name + ".trx");
        string at = Wire.Stamp(Clock.Now.AddMinutes(-min));
        File.WriteAllText(path, $"""
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010" name="PRIVATE_FIXTURE">
              <Times start="{at}" finish="{at}" />
              <Results>
                <UnitTestResult testName="PRIVATE_FIXTURE_Login" computerName="private-test-machine" testId="{id1}" outcome="Passed" />
                <UnitTestResult testName="PRIVATE_FIXTURE_Total" testId="{id2}" outcome="{(green ? "Passed" : "Failed")}">
                  <Output><StdOut>PRIVATE_FIXTURE</StdOut></Output>
                </UnitTestResult>
              </Results>
              <ResultSummary outcome="{(green ? "Completed" : "Failed")}">
                <Counters total="2" executed="2" passed="{(green ? 2 : 1)}" failed="{(green ? 0 : 1)}" />
              </ResultSummary>
            </TestRun>
            """);
        return path;
    }

    [Fact]
    public async Task PrivateTrxFilesBecomeAnIndependentReplayWithoutNamesOrIds()
    {
        var pairing = Pairing.Read(["9",
            "4", Make("initial", 110, false), "5", Make("last", 100, true, B, A),
            "1", Make("other", 60, false), "3", Make("later", 17, false),
            "7", Make("clean", 40, true), "-", "-"], Clock.Now);
        Assert.Equal(3, pairing.Night.Checks.Length);
        Assert.Equal(2, pairing.Again!.Checks.Length);
        pairing.Write(Out);
        Assert.Throws<IOException>(() => pairing.Write(Out));
        var shelf = Wire.Read<Shelf>(File.ReadAllBytes(Path.Combine(Out, "shelf.json")));
        Assert.True(shelf.Valid(false));
        Assert.False(shelf.Valid(true));
        Assert.Null(shelf.Terms);
        var session = new Session(Out, new ReplayShelf(Out, shelf), new Clock());
        var first = await session.RunAsync(new("guard"), default);
        Assert.Equal("show", first.Delivery);
        Assert.Equal("suite-2", Assert.Single(NightMemory.Issues(first.Night!.Lanes)).Lane);
        var unknown = await session.RunAsync(new("checkout", FirstCents:500), default);
        Assert.Equal("unconfigured", unknown.Reason);
        Assert.Equal(0, Assert.Single(unknown.Reads).Calls);
        foreach (var file in Directory.EnumerateFiles(Out))
        {
            string body = File.ReadAllText(file);
            foreach (var value in new[] { dir, ".trx", "PRIVATE_FIXTURE", "private-test-machine", "testId", A, B })
                Assert.DoesNotContain(value, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task AllPassedExportsOnlyTheNightAndNeedsNoRetryOrPriceFile()
    {
        var data = Pairing.Read(["9","15",Make("green", 5, true),"-","-"], Clock.Now);
        data.Write(Out);
        Assert.Equal(2, Directory.EnumerateFiles(Out).Count());
        var shelf = Wire.Read<Shelf>(File.ReadAllBytes(Path.Combine(Out, "shelf.json")));
        Assert.True(shelf.Valid(false));
        var session = new Session(Out, new ReplayShelf(Out, shelf), new Clock());
        var result = await session.RunAsync(new("guard"), default);
        Assert.Equal("all-passed", result.Reason);
        Assert.Single(result.Reads);
        Assert.Null(shelf.Again);
        Assert.Null(shelf.Terms);
    }

    [Theory]
    [InlineData("changed-id")]
    [InlineData("reused-id")]
    [InlineData("missing-id")]
    [InlineData("empty-id")]
    [InlineData("same-time")]
    [InlineData("future")]
    [InlineData("expired")]
    [InlineData("equal-runs")]
    [InlineData("earlier-rerun")]
    [InlineData("same-file")]
    [InlineData("clean-retry")]
    [InlineData("missing-retry")]
    public void AmbiguousPairsAreRejectedBeforeWritingAnything(string mode)
    {
        string first = Make("first", mode == "expired" ? 1440 : 100, mode == "clean-retry");
        int mins = mode switch { "same-time" => 100, "future" => -1, "earlier-rerun" => 120, _ => 40 };
        string nextId = mode switch
        {
            "changed-id" => C, "reused-id" => A, "missing-id" => "", "empty-id" => Guid.Empty.ToString(), _ => B
        };
        string second = Make("second", mins, true, A, nextId);
        string[] fields = ["9", "2", first, mode == "equal-runs" ? "2" : "3", mode == "same-file" ? first : second];
        if (mode == "missing-retry") { fields[3] = "-"; fields[4] = "-"; }
        Assert.Throws<InvalidDataException>(() => Pairing.Read(fields, Clock.Now));
        Assert.False(Directory.Exists(Out));
    }

    [Fact]
    public void UnsupportedArgumentsAndNonTrxInputsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => Pairing.Read([], Clock.Now));
        Assert.Throws<ArgumentException>(() => Pairing.Read(["0","1","f.trx","-","-"], Clock.Now));
        Assert.Throws<ArgumentException>(() => Pairing.Read(["1","2","f.txt","-","-"], Clock.Now));
        Assert.Throws<ArgumentException>(() => Pairing.Read(["1","-1","f.trx","-","-"], Clock.Now));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"again":"retry.json"}""")]
    [InlineData("""{"terms":"terms.json","again":"retry.json"}""")]
    [InlineData("""{"night":"a.json","again":"a.json"}""")]
    public void EmptyAndAmbiguousManifestsRemainInvalid(string input) =>
        Assert.False(JsonSerializer.Deserialize<Shelf>(input, Wire.Strict)!.Valid(false));

    [Fact]
    public void PriceOnlyAndGuardOnlyDoNotRequireUnrelatedFiles()
    {
        Assert.True(new Shelf(Terms:"terms.json").Valid(false));
        Assert.True(new Shelf(Terms:"55").Valid(true));
        Assert.True(new Shelf("123","234").Valid(true));
        Assert.True(new Shelf("123").Valid(true));
    }

    public void Dispose()
    {
        if (Directory.Exists(Out))
        {
            foreach (var file in Directory.EnumerateFiles(Out)) File.Delete(file);
            Directory.Delete(Out);
        }
        foreach (var file in Directory.EnumerateFiles(dir)) File.Delete(file);
        Directory.Delete(dir);
    }
}
