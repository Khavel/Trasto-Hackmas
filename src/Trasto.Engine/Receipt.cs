using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;
using Trasto.Decisions;

namespace Trasto.Engine;

// These are the only fields the client receives. No file ID, path, arbitrary error text, chat or URL.
internal sealed record Reading(string Slot, string Result, int Calls);
internal sealed record Comparison(Check First, Check? Latest)
{
    internal Check Current => Latest ?? First;
}

internal sealed record NightProof(int BatchNumber, Comparison[] Lanes,
    [property:JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FailureDelta? Changes = null);
internal sealed record PriceProof(string Plan, string CheckedUtc, int FirstCents, int RenewalCents,
    long YearCents, string Clause);

internal sealed record Receipt(int Schema, string Source, string Event, string ObservedUtc,
    string State, string Reason, string Delivery, string? Ticket, Reading[] Reads,
    NightProof? Night = null, PriceProof? Price = null);

// The request can ask about one supported catalogue item. It can never forward a page, document or query.
internal sealed record Request(string Event, string? Ticket = null, int? FirstCents = null)
{
    internal const string Plan = "coffee-es";
    internal static Request? Parse(string[] args) => args switch
    {
        ["guard"] => new("guard"),
        ["browse"] => new("browse"),
        ["checkout", Plan, var cents] when Regex.IsMatch(cents, @"\A(0|[1-9][0-9]{0,7})\z")
            => new("checkout", FirstCents:int.Parse(cents, CultureInfo.InvariantCulture)),
        ["ack", var ticket] when ValidTicket(ticket) => new("ack", ticket),
        _ => null
    };

    internal static bool ValidTicket(string? value) => Regex.IsMatch(value ?? "", @"\A[gp]-[0-9a-f]{32}\z");

    internal string Intro()
    {
        var amount = (FirstCents!.Value / 100m).ToString(
            FirstCents.Value % 100 == 0 ? "0" : "0.00", CultureInfo.InvariantCulture).Replace('.', ',');
        return $"Plan Café · {amount} € el primer mes. España · IVA incluido · Nuevas altas.";
    }
}
