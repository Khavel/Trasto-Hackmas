using System.Globalization;
using System.Text.RegularExpressions;

namespace Trasto.Decisions;

public sealed record Snapshot(string Text, DateTimeOffset CheckedAt);
public sealed record PriceResult(Decision Decision, string? Quote = null, string? Message = null,
    string? FirstMonth = null, string? Renewal = null, string? FirstYear = null,
    int? FirstCents = null, int? RenewalCents = null);

public static partial class PriceCheck
{
    // One authorized demo catalogue, one exact template. No arbitrary page text in the result.
    const string Amount = @"(0|[1-9][0-9]{0,5})(?:,([0-9]{2}))? €";
    const string Qualifiers = @"España · IVA incluido · Nuevas altas\.";
    [GeneratedRegex(@"\APlan Café · " + Amount + @" el primer mes\. " + Qualifiers + @"\z")]
    private static partial Regex OfferText();
    [GeneratedRegex(@"\APlan Café · " + Amount + @" el primer mes\. Desde el segundo mes, "
        + Amount + @" al mes\. " + Qualifiers + @"\z")]
    private static partial Regex TermsText();

    public static PriceResult Inspect(bool checkout, Func<string> readOffer,
        Func<Snapshot?> readConditions, DateTimeOffset now, string evidenceId = "fixture:coffee/conditions.txt")
    {
        if (!checkout) return new(new("quiet", "no-intent"));
        var offer = OfferText().Match(readOffer().Trim());
        if (!offer.Success) return new(new("unknown", "unsupported-offer"));
        var snapshot = readConditions();
        if (snapshot == null) return new(new("unknown", "missing-evidence"));
        var terms = TermsText().Match(snapshot.Text.Trim());
        if (!terms.Success) return new(new("unknown", "unsupported-terms"));

        int first = Cents(offer, 1);
        if (first != Cents(terms, 1)) return new(new("unknown", "different-offer"));
        int renewal = Cents(terms, 3);
        var decision = Policy.Price(new("coffee", first),
            new("coffee", renewal, snapshot.CheckedAt, evidenceId), now);
        if (decision.State == "quiet") return new(decision, FirstCents: first, RenewalCents: renewal);
        if (decision is not { State: "alert", AnnualCents: long cost }) return new(decision);
        var message = $"He mirado debajo del asterisco. {Euros(first)} el primer mes y " +
            $"{Euros(renewal)} al mes después. Si sigues doce meses, pagarás {Euros(cost)}.";
        return new(decision, terms.Value, message, Euros(first), Euros(renewal), Euros(cost), first, renewal);
    }

    static int Cents(Match input, int index) =>
        100 * int.Parse(input.Groups[index].Value, CultureInfo.InvariantCulture)
        + (input.Groups[index + 1].Success
            ? int.Parse(input.Groups[index + 1].Value, CultureInfo.InvariantCulture) : 0);

    static string Euros(long cents) =>
        (cents / 100m).ToString(cents % 100 == 0 ? "0" : "0.00", CultureInfo.InvariantCulture)
            .Replace('.', ',') + " €";
}
