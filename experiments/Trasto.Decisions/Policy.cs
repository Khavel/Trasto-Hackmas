namespace Trasto.Decisions;

// Inputs to this experiment are verified facts from synthetic fixtures, never raw page text.
// Money is EUR cents. Both offers have a one-month intro followed by monthly renewal.
public sealed record Offer(string Plan, int FirstMonthCents);
public sealed record Terms(string Plan, int RenewalCents, DateTimeOffset CheckedAt, string SourceId);
public sealed record Run(int Total, int Passed, DateTimeOffset CompletedAt, string SourceId);
public sealed record Decision(string State, string Reason, string? SourceId = null, long? AnnualCents = null, int? Failed = null);

public static class Policy
{
    public static Decision Price(Offer offer, Terms? terms, DateTimeOffset now)
    {
        if (terms is null || string.IsNullOrWhiteSpace(terms.SourceId))
            return new("unknown", "missing-evidence");
        if (string.IsNullOrWhiteSpace(offer.Plan) || terms.Plan != offer.Plan)
            return new("unknown", "different-plan");
        if (terms.CheckedAt > now || now - terms.CheckedAt >= TimeSpan.FromDays(1))
            return new("unknown", "invalid-time");
        if (terms.RenewalCents < 0 || offer.FirstMonthCents < 0)
            return new("unknown", "invalid-amount");
        return terms.RenewalCents > offer.FirstMonthCents
            ? new("alert", "renewal-increase", terms.SourceId, offer.FirstMonthCents + 11L * terms.RenewalCents)
            : new("quiet", "no-increase");
    }

    public static Decision CatchUp(Run? run, DateTimeOffset lastSeen, DateTimeOffset now)
    {
        if (run is null || string.IsNullOrWhiteSpace(run.SourceId))
            return new("unknown", "missing-report");
        if (run.CompletedAt > now || run.Total <= 0 || run.Passed < 0 || run.Passed > run.Total)
            return new("unknown", "invalid-report");
        if (run.CompletedAt <= lastSeen)
            return new("quiet", "already-seen");
        return run.Passed == run.Total
            ? new("quiet", "all-passed")
            : new("alert", "tests-failed", run.SourceId, Failed: run.Total - run.Passed);
    }
}
