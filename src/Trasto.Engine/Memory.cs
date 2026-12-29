using Trasto.Decisions;

namespace Trasto.Engine;

// One personal Sprite, one shelf. Retain the last comparison, never a document or free text.
internal sealed record NightMemory(int BatchNumber, Comparison[] Lanes, string? Ticket, bool Read)
{
    internal static Check[] Issues(IEnumerable<Comparison> lanes) =>
        lanes.Select(c => c.Current).Where(c => c.Passed < c.Total).OrderBy(c => c.Lane, StringComparer.Ordinal).ToArray();

    internal static FailureDelta? Changes(Comparison[] lanes)
    {
        int recovered = 0, persistent = 0, regressions = 0;
        bool matched = false;
        foreach (var lane in lanes)
        {
            if (lane.Latest is not { } latest) continue;
            if (latest.SharedFailures is not { } shared) return null;
            matched = true;
            recovered += lane.First.Total - lane.First.Passed - shared;
            persistent += shared;
            regressions += latest.Total - latest.Passed - shared;
        }
        return matched ? new(recovered, persistent, regressions) : null;
    }

    internal static string Reason(Comparison[] lanes)
    {
        if (Issues(lanes).Length == 0) return lanes.Any(c => c.First.Passed < c.First.Total) ? "recovered" : "all-passed";
        return Changes(lanes)?.Regressions > 0 ? "new-failure" : "still-failing";
    }

    internal bool Valid(DateTimeOffset now)
    {
        if (Lanes is not { Length: > 0 and <= 6 } || Lanes.Any(c => c?.First is null || c.First.SharedFailures != null)) return false;
        // A previous observation may be older than a day. Validate it relative to its own newest run.
        if (Lanes.Any(c => !Wire.Time(c.Current.CompletedUtc, out var time) || time > now) ||
            !Wire.Time(Lanes.Max(c => c.Current.CompletedUtc), out var newest) ||
            !new Batch(1, BatchNumber, Lanes.Select(c => c.First).ToArray()).Valid(newest) ||
            Lanes.Any(c => c.First.NeedsLatest != (c.Latest != null) ||
                c.Latest is { } next && (!next.Valid(newest) || !Follows(c.First, next)))) return false;
        return Issues(Lanes).Length == 0 ? Ticket is null && !Read :
            Request.ValidTicket(Ticket) && Ticket![0] == 'g';
    }

    internal static bool Follows(Check earlier, Check next) =>
        earlier.SharedFailures == null && next.Lane == earlier.Lane && next.RunNumber > earlier.RunNumber &&
        next.Total == earlier.Total && (earlier.Lane != "trx" || next.SharedFailures != null) &&
        (next.SharedFailures is not { } shared ||
            shared >= 0 && shared <= earlier.Total - earlier.Passed && shared <= next.Total - next.Passed &&
            next.Total - next.Passed - shared <= earlier.Passed) &&
        string.CompareOrdinal(next.CompletedUtc, earlier.CompletedUtc) > 0;

    // A recheck cannot quietly drop an outstanding suite, go backwards, or rewrite an earlier result.
    internal bool Accepts(NightProof proof, DateTimeOffset now)
    {
        if (proof.BatchNumber < BatchNumber) return false;
        bool same = proof.BatchNumber == BatchNumber;
        if (same && proof.Lanes.Length != Lanes.Length) return false;
        foreach (var old in Lanes)
        {
            var next = proof.Lanes.SingleOrDefault(x => x.First.Lane == old.First.Lane);
            if (next is null)
            {
                if (same || (old.Current.Total > old.Current.Passed && Wire.Fresh(old.Current.CompletedUtc, now)))
                    return false;
                continue;
            }
            if (same && next.First != old.First) return false;
            if (same && next.Current == old.Current) continue;
            // Do not lose the ability to identify regressions halfway through a matched batch.
            if (same && old.Latest?.SharedFailures != null && next.Latest?.SharedFailures == null) return false;
            // A rolling pair starts at the exact previous result. Only the overlap
            // count relative to its own predecessor is absent from the new baseline.
            if(!same && old.Latest is {Lane:"trx"} tail && next.Latest!=null &&
                next.First==(tail with {SharedFailures=null}) && Follows(next.First,next.Latest))continue;
            var incoming = same ? next.Current : next.First;
            if (incoming.RunNumber <= old.Current.RunNumber ||
                string.CompareOrdinal(incoming.CompletedUtc, old.Current.CompletedUtc) <= 0) return false;
        }
        return true;
    }
}

internal sealed record PriceMemory(string CheckedUtc, int FirstCents, int RenewalCents, string? Ticket, bool Read)
{
    internal bool Valid(DateTimeOffset now) =>
        Wire.Time(CheckedUtc, out var time) && time <= now && FirstCents is >= 0 and <= 99_999_999 &&
        RenewalCents is >= 0 and <= 99_999_999 &&
        (RenewalCents > FirstCents ? Request.ValidTicket(Ticket) && Ticket![0] == 'p' : Ticket is null && !Read);

    internal bool Accepts(PriceProof proof) => string.CompareOrdinal(proof.CheckedUtc, CheckedUtc) > 0 ||
        proof.CheckedUtc == CheckedUtc && proof.FirstCents == FirstCents && proof.RenewalCents == RenewalCents;
}

internal sealed record Memory(int Schema, string Source, NightMemory? Guard, PriceMemory? Checkout)
{
    internal bool Valid(string source, DateTimeOffset now) => Schema == 1 && Source == source &&
        (Guard?.Valid(now) ?? true) && (Checkout?.Valid(now) ?? true);
}

internal sealed record Outcome(Receipt Receipt, Memory Next);
