using Trasto.Decisions;

namespace Trasto.Engine;

// A desktop record is a local projection, not a credential or proof of account ownership.
// Recheck the facts. Even an edited input can never ask the desktop to display a URL,
// execute an action, or save document text.
internal sealed record DeskRecord(int Schema, string Source, string Topic, string ObservedUtc,
    NightMemory? Guard, PriceMemory? Checkout, bool Announced)
{
    internal string? Ticket => Guard?.Ticket ?? Checkout?.Ticket;
    internal bool Seen => Guard?.Read ?? Checkout?.Read ?? false;
    internal bool Pending => Ticket != null && !Seen;
    internal string FileName => Source + "-" + Topic + ".local.json";
    internal bool Valid()
    {
        if (Schema != 1 || Source is not ("box" or "replay") || !Wire.Time(ObservedUtc, out var time) ||
            !Announced && !Pending) return false;
        return Topic switch
        {
            "guard" => Checkout == null && Guard != null && Guard.Valid(time) &&
                Guard.Lanes.All(c => Wire.Fresh(c.First.CompletedUtc, time)) &&
                Guard.Lanes.Select(c => c.First.Lane).SequenceEqual(
                    Guard.Lanes.Select(c => c.First.Lane).Order(StringComparer.Ordinal)),
            "checkout" => Guard == null && Checkout != null && Checkout.Valid(time) &&
                Wire.Fresh(Checkout.CheckedUtc, time),
            _ => false
        };
    }

    internal bool Fresh(DateTimeOffset now) => Wire.Fresh(ObservedUtc, now) &&
        (Guard?.Lanes.All(c => Wire.Fresh(c.First.CompletedUtc, now)) ?? true) &&
        (Checkout == null || Wire.Fresh(Checkout.CheckedUtc, now));

    internal DeskRecord MarkSeen() => this with
    {
        Announced = true,
        Guard = Guard is null ? null : Guard with { Read = true },
        Checkout = Checkout is null ? null : Checkout with { Read = true }
    };

    internal static DeskRecord From(Receipt raw, DateTimeOffset now)
    {
        if (raw.Schema != 1 || raw.Source is not ("box" or "replay") ||
            !Wire.Fresh(raw.ObservedUtc, now) || !Wire.Time(raw.ObservedUtc, out var time) ||
            raw.Reads is not { Length: > 0 and <= 2 } ||
            raw.Reads.Any(r => r is not { Result:"read" } ||
                (raw.Source == "box" ? r.Calls is not (1 or 2) : r.Calls != 0)))
            throw new InvalidDataException();

        bool read = raw.Delivery == "read";
        NightMemory? guard = null;
        PriceMemory? price = null;
        string reason;
        if (raw is { Event:"guard", Night: { } report, Price:null })
        {
            guard = new(report.BatchNumber, report.Lanes, raw.Ticket, read);
            if (!guard.Valid(time)) throw new InvalidDataException();
            bool retried = guard.Lanes.Any(c => c.Latest != null);
            if (report.Changes != NightMemory.Changes(guard.Lanes)) throw new InvalidDataException();
            reason = NightMemory.Reason(guard.Lanes);
            if (raw.Reads[0].Slot != "night" ||
                (retried ? raw.Reads.Length != 2 || raw.Reads[1].Slot != "again" : raw.Reads.Length != 1))
                throw new InvalidDataException();
        }
        else if (raw is { Event:"checkout", Night:null, Price:{ Plan:Request.Plan } deal } &&
            raw.Reads is [{ Slot:"terms" }] && Wire.Time(deal.CheckedUtc, out var at))
        {
            price = new(deal.CheckedUtc, deal.FirstCents, deal.RenewalCents, raw.Ticket, read);
            if (!price.Valid(time) || deal.YearCents != deal.FirstCents + 11L * deal.RenewalCents ||
                string.IsNullOrWhiteSpace(deal.Clause))
                throw new InvalidDataException();
            var intro = new Request("checkout", FirstCents:deal.FirstCents);
            var match = PriceCheck.Inspect(true, intro.Intro, () => new(deal.Clause, at), time);
            if (match.FirstCents != deal.FirstCents || match.RenewalCents != deal.RenewalCents)
                throw new InvalidDataException();
            reason = match.Decision.Reason;
        }
        else throw new InvalidDataException();

        var entry = new DeskRecord(1, raw.Source, raw.Event, raw.ObservedUtc, guard, price, raw.Delivery != "show");
        bool active = entry.Ticket != null;
        if (!entry.Valid() || !entry.Fresh(now) || raw.Reason != reason ||
            raw.State != (active ? "alert" : "quiet") ||
            (active ? raw.Delivery is not ("show" or "repeat" or "read") :
                raw.Delivery is not ("none" or "withdraw")))
            throw new InvalidDataException();
        return entry;
    }

    // Only the source and topic define a channel. Neither is used in a path until verified.
    internal DeskRecord Merge(DeskRecord? old, DateTimeOffset now)
    {
        if (!Valid() || !Fresh(now)) throw new InvalidDataException();
        if (old is null) return this;
        if (!old.Valid() || Source != old.Source || Topic != old.Topic ||
            string.CompareOrdinal(ObservedUtc, old.ObservedUtc) < 0)
            throw new InvalidDataException();

        bool same;
        if (Guard is { } night && old.Guard is { } prior)
        {
            if (!prior.Accepts(new(night.BatchNumber, night.Lanes), now)) throw new InvalidDataException();
            var previous = NightMemory.Issues(prior.Lanes);
            same = Ticket != null && NightMemory.Issues(night.Lanes).All(previous.Contains);
        }
        else if (Checkout is { } price && old.Checkout is { } before)
        {
            var order = string.CompareOrdinal(price.CheckedUtc, before.CheckedUtc);
            bool samePrices = price.FirstCents == before.FirstCents && price.RenewalCents == before.RenewalCents;
            if (order < 0 || order == 0 && !samePrices) throw new InvalidDataException();
            same = Ticket != null && samePrices && Wire.Fresh(before.CheckedUtc, now);
        }
        else throw new InvalidDataException();

        if (Ticket is null) return this;
        if (!same)
        {
            if (Ticket == old.Ticket) throw new InvalidDataException();
            return this;
        }
        // A producer can restart and issue a new ticket for unchanged facts.
        // Keep local read status even then. Never replay a popup on a duplicate delivery.
        return old.Seen || Seen ? MarkSeen() : this with { Announced = old.Announced };
    }
}
