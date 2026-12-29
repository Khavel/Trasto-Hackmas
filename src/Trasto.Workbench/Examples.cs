using System.Globalization;
using System.Text.Json;
using Trasto.Engine;

namespace Trasto.Workbench;

// This is a document producer, not a second decision engine. A changed count
// advances only that suite. Replaying a fact preserves its original timestamp.
internal sealed class Examples
{
    Batch? _first;
    Batch? _retry;
    Conditions? _terms;
    int _sequence;

    internal void Reset()
    {
        _first = _retry = null;
        _terms = null;
        _sequence = 0;
    }

    internal IShelf View(Input input, DateTimeOffset now) =>
        new Session.Shelf(slot => Read(slot, input, now));

    static Document Doc(Batch batch) => new(JsonSerializer.SerializeToUtf8Bytes(batch, Wire.Evidence.Batch));
    static Document DocOf(Conditions terms) => new(JsonSerializer.SerializeToUtf8Bytes(terms, Wire.Evidence.Conditions));
    static Document Missing => new(null, "unconfigured");

    Document Read(Slot slot, Input input, DateTimeOffset now)
    {
        if (slot == Slot.Terms) return Terms(input, now);
        var clean = input.Mode == "green";
        var first = _first;
        if (first is null || clean != first.Checks.All(check => check.Total == check.Passed))
        {
            string at = Wire.Stamp(now.AddSeconds(-5));
            int initial = ++_sequence;
            _first = first = new Batch(1, initial, [
                new("login", initial, 40, clean ? 40 : 38, at),
                new("cart", initial, 18, clean ? 18 : 17, at),
                new("docs", initial, 8, 8, at)
            ]);
            _retry = null;
        }
        if (slot == Slot.Night) return Doc(first);
        if (input.Mode == "missing") return Missing;

        Check Recheck(string name, int total, int failed)
        {
            var was = _retry?.Checks.SingleOrDefault(c => c.Lane == name);
            if (!input.NewRun && was is not null && was.Total-was.Passed == failed) return was;
            return new(name, ++_sequence, total, total-failed, Wire.Stamp(now.AddSeconds(-1)));
        }
        var retry = new Batch(1, first.BatchNumber, [Recheck("login",40,input.Login), Recheck("cart",18,input.Cart)]);
        // Faults belong to the attempted read. A malformed response must not be
        // remembered as the user's new baseline by the synthetic producer.
        switch (input.Mode)
        {
            case "other": return Doc(retry with { BatchNumber = first.BatchNumber + 1 });
            case "old": return Doc(retry with { Checks = retry.Checks.Select(c => c with
                { CompletedUtc = Wire.Stamp(now.AddDays(-1)) }).ToArray() });
            case "incomplete": return Doc(retry with { Checks = [retry.Checks[0]] });
            default: _retry = retry; return Doc(retry);
        }
    }

    Document Terms(Input input, DateTimeOffset now)
    {
        if (input.Mode == "missing") return Missing;
        static string Euros(int cents) => (cents/100m).ToString(cents%100 == 0 ? "0" : "0.00",
            CultureInfo.InvariantCulture).Replace('.', ',');
        int first = input.Mode == "other" ? (input.First == 0 ? 1 : input.First - 1) : input.First;
        string text = $"Plan Café · {Euros(first)} € el primer mes. Desde el segundo mes, " +
            $"{Euros(input.Renewal)} € al mes. España · IVA incluido · Nuevas altas.";
        var terms = new Conditions(1, Request.Plan, Wire.Stamp(now.AddSeconds(-1)), text);
        switch (input.Mode)
        {
            case "old": return DocOf(terms with { CheckedUtc = Wire.Stamp(now.AddDays(-1)) });
            case "different-plan": return DocOf(terms with { Plan = "another-plan" });
            case "other": return DocOf(terms);
        }
        if (_terms?.Text != text) _terms = terms;
        return DocOf(_terms);
    }
}
