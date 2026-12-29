using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Trasto.Decisions;

namespace Trasto.Engine;

// The agent only wakes for a decision. Each inspection decides which evidence, if any, to fetch next.
internal sealed class Lookout(IShelf shelf, TimeProvider clock)
{
    internal async Task<Outcome> HandleAsync(Request request, Memory current, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var trace = new List<Reading>(2);
        Outcome Finish(string state, string reason, string delivery = "none", string? ticket = null,
            NightProof? night = null, PriceProof? price = null, Memory? next = null) =>
            new(new(1, shelf.Source, request.Event, Wire.Stamp(now), state, reason, delivery, ticket,
                trace.ToArray(), night, price), next ?? current);
        Outcome Unknown(string reason) => Finish("unknown", reason);
        async Task<T?> Read<T>(Slot slot, JsonTypeInfo<T> type) where T : class
        {
            var doc = await shelf.ReadAsync(slot, ct);
            T? value = null;
            if (doc.Bytes != null)
            {
                try { value = JsonSerializer.Deserialize(doc.Bytes, type); }
                catch (JsonException) { /* Refuse the whole document. No fragments in a receipt. */ }
            }
            trace.Add(new(slot.ToString().ToLowerInvariant(), value is null
                ? doc.Error ?? "invalid-document" : "read", doc.Calls));
            return value;
        }

        if (!current.Valid(shelf.Source, now)) return Unknown("invalid-memory");
        if (request.Event == "browse") return Finish("quiet", "no-intent");
        if (request.Event == "ack")
        {
            if (request.Ticket is { } value)
            {
                if (current.Guard is { } night && night.Ticket == value &&
                    NightMemory.Issues(night.Lanes).All(issue => Wire.Fresh(issue.CompletedUtc, now)))
                    return Finish("quiet", "acknowledged", "read", value,
                        next:current with { Guard = night with { Read = true } });
                if (current.Checkout is { } price && price.Ticket == value && Wire.Fresh(price.CheckedUtc, now))
                    return Finish("quiet", "acknowledged", "read", value,
                        next:current with { Checkout = price with { Read = true } });
            }
            return Finish("quiet", "obsolete-ticket");
        }
        if (request.Event == "guard")
        {
            var first = await Read(Slot.Night, Wire.Evidence.Batch);
            if (first is null) return Unknown(trace[^1].Result);
            if (!first.Valid(now) || first.Checks.Any(c => c.SharedFailures != null ||
                (c.Lane == "trx") != shelf.PairedTrx)) return Unknown("invalid-night");
            var requested = first.Checks.Where(check => check.NeedsLatest).ToArray();
            Check[] reruns = [];
            if (requested.Length != 0)
            {
                var again = await Read(Slot.Again, Wire.Evidence.Batch);
                if (again is null) return Unknown(trace[^1].Result);
                if (!again.Valid(now) || again.BatchNumber != first.BatchNumber ||
                    again.Checks.Length != requested.Length ||
                    requested.Any(check => !again.Checks.Any(later => NightMemory.Follows(check, later))))
                    return Unknown("inconclusive-recheck");
                reruns = again.Checks;
            }
            var lanes = first.Checks.OrderBy(c => c.Lane, StringComparer.Ordinal).Select(c =>
                new Comparison(c, reruns.SingleOrDefault(next => next.Lane == c.Lane))).ToArray();
            var proof = new NightProof(first.BatchNumber, lanes, NightMemory.Changes(lanes));
            var prior = current.Guard;
            if (prior is not null && !prior.Accepts(proof, now)) return Unknown("conflicting-night");
            var issues = NightMemory.Issues(lanes);
            var previous = prior is null ? [] : NightMemory.Issues(prior.Lanes);
            var pending = issues.Length > 0;
            // A partial recovery can only remove work. Keep the receipt and its read state
            // for the remaining exact observations. A new run is a new piece of evidence.
            var same = pending && prior is not null && issues.All(previous.Contains);
            var ticket = pending ? (same ? prior!.Ticket : "g-" + Guid.NewGuid().ToString("N")) : null;
            var read = same && prior!.Read;
            var updated = prior != null && prior.BatchNumber == first.BatchNumber && prior.Lanes.SequenceEqual(lanes)
                ? prior
                : new NightMemory(first.BatchNumber, lanes, ticket, read);
            string reason = NightMemory.Reason(lanes);
            return Finish(pending ? "alert" : "quiet", reason,
                Delivery(pending, same, read, prior?.Ticket), ticket, night:proof,
                next:ReferenceEquals(prior, updated) ? current : current with { Guard = updated });
        }

        if (request is not { Event:"checkout", FirstCents: >= 0 and <= 99_999_999 })
            return Unknown("unsupported-request");
        var conditions = await Read(Slot.Terms, Wire.Evidence.Conditions);
        if (conditions is null) return Unknown(trace[^1].Result);
        if (conditions.Schema != 1 || conditions.Plan != Request.Plan ||
            !Wire.Time(conditions.CheckedUtc, out var issued)) return Unknown("invalid-terms");
        var result = PriceCheck.Inspect(true, request.Intro, () => new(conditions.Text, issued),
            now, shelf.Source + ":coffee-es");
        if (result.Decision.State == "unknown" || result.FirstCents is not int firstCents ||
            result.RenewalCents is not int renewalCents)
            return Unknown(result.Decision.Reason);
        var cost = new PriceProof(Request.Plan, conditions.CheckedUtc, firstCents, renewalCents,
            firstCents + 11L * renewalCents, result.Quote ?? conditions.Text.Trim());
        var old = current.Checkout;
        if (old is not null && !old.Accepts(cost)) return Unknown("conflicting-terms");
        bool identical = old is not null && old.FirstCents == firstCents && old.RenewalCents == renewalCents &&
            Wire.Fresh(old.CheckedUtc, now);
        bool raised = result.Decision.State == "alert";
        var id = raised ? (identical ? old!.Ticket : "p-" + Guid.NewGuid().ToString("N")) : null;
        var seen = identical && old!.Read;
        var memory = new PriceMemory(cost.CheckedUtc, firstCents, renewalCents, id, seen);
        return Finish(result.Decision.State, result.Decision.Reason, Delivery(raised, identical, seen, old?.Ticket),
            id, price:cost, next:current with { Checkout = memory });
    }

    static string Delivery(bool pending, bool same, bool read, string? previous) =>
        pending ? (read ? "read" : same ? "repeat" : "show") : previous is null ? "none" : "withdraw";
}
