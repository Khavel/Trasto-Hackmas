using Trasto.Decisions;
using Xunit;

namespace Trasto.Tests;

public class PolicyTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    static readonly Offer Coffee = new("coffee", 500);
    static readonly Terms Original = new("coffee", 2000, Now, "conditions#monthly");

    [Theory]
    [InlineData(2000, 22500)]
    [InlineData(3500, 39000)]
    [InlineData(501, 6011)]
    public void ReadsTheRenewalInsteadOfRepeatingTheTrailer(int price, int expected)
    {
        var result = Policy.Price(Coffee, Original with { RenewalCents = price }, Now);
        Assert.Equal("alert", result.State);
        Assert.Equal((long)expected, result.AnnualCents);
        Assert.Equal(Original.SourceId, result.SourceId);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(0)]
    public void NoIncreaseDoesNotInterrupt(int renewal) =>
        Assert.Equal("quiet", Policy.Price(Coffee, Original with { RenewalCents = renewal }, Now).State);

    [Fact]
    public void MissingOrIrrelevantTermsCannotBecomeAnAlert()
    {
        Terms?[] cases = [null, Original with { Plan = "pro" }, Original with { SourceId = " " },
            Original with { CheckedAt = Now.AddDays(-1) }, Original with { CheckedAt = Now.AddMinutes(1) },
            Original with { RenewalCents = -1 }];
        foreach (var terms in cases)
            Assert.Equal("unknown", Policy.Price(Coffee, terms, Now).State);
    }

    [Fact]
    public void LatestReportCarriesItsOwnEvidence()
    {
        var result = Policy.CatchUp(new(40, 38, Now, "tests#43"), Now.AddHours(-8), Now);
        Assert.Equal(new Decision("alert", "tests-failed", "tests#43", Failed: 2), result);
    }

    [Theory]
    [InlineData(40, 40, -1, "quiet")]
    [InlineData(40, 38, -8, "quiet")]
    [InlineData(40, 38, -9, "quiet")]
    [InlineData(40, 41, -1, "unknown")]
    [InlineData(40, 38, 1, "unknown")]
    [InlineData(0, 0, -1, "unknown")]
    public void DoNotInventNewFailures(int total, int passed, int hours, string expected) =>
        Assert.Equal(expected, Policy.CatchUp(new(total, passed, Now.AddHours(hours), "tests"),
            Now.AddHours(-8), Now).State);

    [Fact]
    public void MissingReportIsNotSuccess() =>
        Assert.Equal("unknown", Policy.CatchUp(null, Now.AddHours(-8), Now).State);
}
