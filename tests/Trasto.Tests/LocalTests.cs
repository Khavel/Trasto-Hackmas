using System.Text;
using System.Text.Json;
using System.Xml;
using Trasto.Decisions;
using Trasto.Local;
using Xunit;

namespace Trasto.Tests;

public sealed class LocalTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name));
    static readonly string Offer = Sample("coffee/offer.txt");
    static readonly string Terms = Sample("coffee/conditions.txt");

    static NightReport Export(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return TrxExporter.Read(stream, 43, Now);
    }

    [Fact]
    public void ExportsOnlyFourPublicValuesInUtc()
    {
        var report = Export(Sample("failures.trx").Replace("Sample1", "private-name")
            .Replace("</Results>", "</Results><Output>secret text</Output>"));
        Assert.Equal("""{"runNumber":43,"total":40,"passed":38,"completedUtc":"2026-12-26T07:30:00Z"}""",
            JsonSerializer.Serialize(report, JsonSerializerOptions.Web));
    }

    [Theory]
    [InlineData("outcome=\"Failed\"", "outcome=\"NotExecuted\"")]
    [InlineData("executed=\"40\"", "executed=\"39\"")]
    [InlineData("passed=\"38\" failed=\"2\"", "passed=\"37\" failed=\"3\"")]
    [InlineData("total=\"40\"", "total=\"40\" aborted=\"1\"")]
    [InlineData("2026-12-26T08:30:00+01:00", "2026-12-26T08:30:00")]
    [InlineData("08:30:00", "08:28:00")]
    [InlineData("08:30:00", "19:30:00")]
    [InlineData("<Results>", "<Results/><Results>")]
    [InlineData("<Counters", "<Counters total=\"2\"/><Counters")]
    [InlineData("<ResultSummary outcome=\"Failed\"", "<ResultSummary outcome=\"Completed\"")]
    [InlineData("TeamTest/2010", "Other/2010")]
    public void IncompleteOrConflictingResultsDoNotYieldAReport(string before, string after)
    {
        var xml = Sample("failures.trx");
        Assert.Contains(before, xml);
        Assert.Throws<InvalidDataException>(() => Export(xml.Replace(before, after)));
    }

    [Fact]
    public void XunitCanLogTheSameFailureInResultsAndRunInfos()
    {
        const string entry = """<RunInfo outcome="Error"><Text>Private test name [FAIL]</Text></RunInfo>""";
        string Document(int copies) => Sample("failures.trx").Replace("</ResultSummary>",
            $"<RunInfos>{string.Concat(Enumerable.Repeat(entry, copies))}</RunInfos></ResultSummary>");
        Assert.Equal(new NightReport(43, 40, 38, "2026-12-26T07:30:00Z"), Export(Document(2)));
        Assert.Throws<InvalidDataException>(() => Export(Document(3)));
    }

    [Fact]
    public void RejectsDtd() =>
        Assert.Throws<XmlException>(() => Export("<!DOCTYPE TestRun><TestRun/>"));

    [Fact]
    public void BrowsingNeverReadsAnOfferOrItsConditions()
    {
        var result = PriceCheck.Inspect(false, () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(), Now);
        Assert.Equal(new PriceResult(new("quiet", "no-intent")), result);
    }

    [Fact]
    public void UnrecognizedOfferDoesNotTriggerResearch()
    {
        var result = PriceCheck.Inspect(true, () => "Plan sin identificar",
            () => throw new InvalidOperationException(), Now);
        Assert.Equal("unsupported-offer", result.Decision.Reason);
    }

    [Theory]
    [InlineData("20", 22500, "225 €")]
    [InlineData("6,75", 7925, "79,25 €")]
    [InlineData("5,01", 6011, "60,11 €")]
    public void QuotesTheSeparateDocumentAndComputesTheFirstYear(string renewal, int cents, string formatted)
    {
        var document = Terms.Replace("20 €", renewal + " €");
        var result = PriceCheck.Inspect(true, () => Offer, () => new(document, Now), Now);
        Assert.Equal("alert", result.Decision.State);
        Assert.Equal(cents, result.Decision.AnnualCents);
        Assert.Equal(document.Trim(), result.Quote);
        Assert.Contains(formatted, result.Message);
    }

    [Theory]
    [InlineData("20 €", "5 €", "quiet")]
    [InlineData("20 €", "3 €", "quiet")]
    [InlineData("20 €", "20,999 €", "unknown")]
    [InlineData("5 €", "6 €", "unknown")]
    [InlineData("20 €", "20 $", "unknown")]
    [InlineData("Café", "Pro", "unknown")]
    [InlineData("incluido", "excluido", "unknown")]
    [InlineData("al mes", "al año", "unknown")]
    [InlineData("España", "Italia", "unknown")]
    [InlineData("Nuevas altas.", "Nuevas altas. En realidad, 30 €.", "unknown")]
    public void NoWarningForLowerPricesOrUnsupportedClauses(string before, string after, string state)
    {
        var result = PriceCheck.Inspect(true, () => Offer, () => new(Terms.Replace(before, after), Now), Now);
        Assert.Equal(state, result.Decision.State);
        Assert.Null(result.Message);
        Assert.Null(result.Quote);
    }

    [Fact]
    public void StaleOrMissingEvidenceCannotBecomeAnAlert()
    {
        foreach (Snapshot? s in new Snapshot?[] { null, new(Terms, Now.AddDays(-1)), new(Terms, Now.AddSeconds(1)) })
            Assert.Equal("unknown", PriceCheck.Inspect(true, () => Offer, () => s, Now).Decision.State);
    }
}
