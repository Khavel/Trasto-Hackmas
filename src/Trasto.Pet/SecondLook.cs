using System.Text.Json;
using Trasto.Decisions;
using Trasto.Engine;

namespace Trasto.Pet;

internal static class DeskText
{
    internal static string Euros(long cents) => Ui.Money(cents);

    internal static Card Increase(string label,string first,string next,long year)
        => new(label, Ui.Pick($"{first} now, then {next}/mo.",$"{first} hoy. Luego {next}/mes."),
            Ui.Pick($"One year costs {Euros(year)}.",$"Un año sale por {Euros(year)}."));

    internal static Card Note(DeskRecord item, bool discreet=false)
    {
        if (!Wire.Time(item.ObservedUtc, out var time)) throw new InvalidDataException();
        string source = item.Source == "box" ? "BOX" : "LOCAL";
        string label = $"{source}   ·   {time.ToLocalTime():HH:mm}";
        if (discreet) return new(label, item.Pending ? Ui.Something : Ui.Checked,
            Ui.OpenSecondLook);
        if (item.Checkout is { } deal)
        {
            string first = Euros(deal.FirstCents), later = Euros(deal.RenewalCents);
            long year = deal.FirstCents + 11L * deal.RenewalCents;
            if (deal.FirstCents >= deal.RenewalCents)
                return new(label,Ui.SamePrice, Ui.Pick($"One year costs {Euros(year)}.",$"Un año sale por {Euros(year)}."));
            return first.Length + later.Length <= 13
                ? Increase(label,first,later,year)
                : new(label, Ui.PriceHike, Ui.Pick($"Now {later} a month.",$"Nueva cuota de {later}."));
        }
        var lanes = item.Guard!.Lanes;
        int total = lanes.Sum(x => x.Current.Total);
        int failed = total - lanes.Sum(x => x.Current.Passed);
        if (failed == 0) return new(label,total == 1 ? Ui.OnePass : Ui.Pick($"All {total} passed!",$"¡Pasan las {total}!"),
            Ui.BinAlert);
        if (NightMemory.Changes(lanes) is { Regressions: >0 } delta)
            return Regression(label,total,delta);
        string name = NightMemory.Issues(lanes) switch
        {
            [{ Lane:"cart" }] => Ui.Cart,
            [{ Lane:"login" }] => Ui.Login,
            [{ Lane:"docs" }] => Ui.Docs,
            [{ Lane:"trx" }] => Ui.Trx,
            [{ Lane:"suite-1" }] => Ui.SuiteOne,
            [{ Lane:"suite-2" }] => Ui.SuiteTwo,
            [{ Lane:"suite-3" }] => Ui.SuiteThree,
            _ => Ui.Suites
        };
        return new(label,failed == 1 ? Ui.Remains : Ui.Pick($"{failed} tests still fail.",$"Aún fallan {failed} pruebas."),
            name + Ui.Pick($" · {total-failed}/{total} passed",$" · {total-failed}/{total} en total"));
    }

    internal static Card Regression(string label, int total, FailureDelta changes)
    {
        var (fixedCount, remaining, fresh) = changes;
        if (fixedCount==1 && fresh==1 && remaining==0)
            return new(label,Ui.Different,total<10000 ? Ui.Pick($"Still {total-1} of {total} passing.",$"Otra vez {total-1} de {total} en verde.") : Ui.Pick($"{total-1} of {total} passed.",$"Pasan {total-1} de {total}."));
        string one = fresh==1 ? Ui.OneNew : Ui.Pick($"{fresh} new failures.",$"{fresh} fallos nuevos.");
        string repaired = fixedCount == 1 ? Ui.OneFixed : Ui.Pick($"{fixedCount} fixed",$"{fixedCount} resueltos");
        string pending = remaining == 1 ? Ui.OneStays : Ui.Pick($"{remaining} still failing",$"{remaining} persisten");
        if (fixedCount > 999 || remaining > 999)
            return new(label,one,Ui.Pick($"{fresh+remaining} of {total} now fail.",$"Ahora fallan {fresh+remaining} de {total}."));
        return new(label,one,repaired + " · " + pending);
    }

    internal static Card Pair(TrxComparison pair)
    {
        var (first,last,changes) = pair;
        int now = last.Total - last.Passed;
        var title = Ui.Pick($"YOUR TESTS   ·   {last.Finished.ToLocalTime():HH:mm}",$"TUS PRUEBAS   ·   {last.Finished.ToLocalTime():HH:mm}");
        if (changes.Regressions>0) return Regression(title,last.Total,changes);
        string result = now switch { 0=>Ui.AllGreen,1=>Ui.FailingOne,_=>Ui.Pick($"{now} tests are failing.",$"Fallan {now} pruebas.") };
        return new(title,result,Ui.Pick($"Before {first.Passed}/{first.Total}. Now {last.Passed}/{last.Total}.",$"Antes {first.Passed}/{first.Total}. Ahora {last.Passed}/{last.Total}."));
    }

    internal static Card CannotCompare => new(Ui.Tests,Ui.Mismatch,Ui.ChoosePair);
    internal static Card Unconfirmed => new(Ui.SecondTitle,Ui.NoticeChanged,Ui.Reopen);
}

// A short desktop play. The receipts are the same sanitized, fixed recording that powers
// the offline site. This class has no path to the live mailbox or any connector.
internal static class DeskTour
{
    internal readonly record struct Cue(int Until, int Pose, Card Card);
    // Relabel the fixed demonstration only when its language changes. No disk reads per frame.
    static Cue[]? night,trial;
    static bool inSpanish;
    static void CheckLanguage()
    {
        if (night!=null && trial!=null && inSpanish==Ui.Spanish) return;
        night=Build();
        trial=MakeSwitch();
        inSpanish=Ui.Spanish;
    }
    internal static Cue[] Cues { get { CheckLanguage(); return night!; } }
    internal static Cue[] SwitchCues { get { CheckLanguage(); return trial!; } }

    static Cue[] MakeSwitch()
    {
        var pair = TrxExample.Compare(DateTimeOffset.UtcNow);
        string label = Ui.PairDemo;
        string Count(TrxCounts x) => Ui.Pick($"{x.Passed} of {x.Total}",$"{x.Passed} de {x.Total}");
        var hint = new Card(label,
            Ui.Pick($"{Count(pair.First)} tests passed.",$"Pasan {Count(pair.First)} pruebas."),
            Ui.Pick($"Then {Count(pair.Retry)}. Same result?",$"Después, {Count(pair.Retry)}. ¿Todo igual?"));
        var reveal = DeskText.Regression(label,pair.Retry.Total,pair.Changes);
        var discard = new Card(label,Ui.Previous,Ui.Toss);
        return [
            new(3500,2,hint),
            new(4410,4,hint),
            new(8190,8,reveal),
            new(9900,5,discard),
            new(11100,4,discard),
            new(11750,3,discard)
        ];
    }

    static Cue[] Build()
    {
        using var recording = typeof(DeskTour).Assembly.GetManifestResourceStream("Proof.json")!;
        using var json = JsonDocument.Parse(recording);
        var root = json.RootElement;
        var rows = root.GetProperty("receipts").EnumerateArray()
            .Select(r => r.GetProperty("observation").Deserialize<Receipt>(Wire.Strict)!).ToArray();
        if (root.GetProperty("mode").GetString()!="recorded" || root.GetProperty("content").GetString()!="synthetic"
            || rows.Length!=8 || rows.Any(r=>r.Source!="box") || rows[0].Reads.Length!=0 ||
            rows[1].Delivery!="show" || rows[2].Delivery!="repeat" || rows[3].Delivery!="read" ||
            rows[4].Delivery!="read" || rows[5].Delivery!="show" || rows[6].Delivery!="withdraw" ||
            rows[7].Delivery!="withdraw") throw new InvalidDataException();

        var night = rows[1].Night!.Lanes;
        var cart = night.Single(x => x.First.Lane == "cart").Current;
        int initial = night.Sum(x => x.First.Total - x.First.Passed);
        int pending = night.Sum(x => x.Current.Total - x.Current.Passed);
        int total = rows[6].Night!.Lanes.Sum(x => x.Current.Total);
        var deal = rows[5].Price!;
        var fixedPrice = rows[7].Price!;
        if (initial!=3 || pending!=1 || cart.Passed+1!=cart.Total ||
            rows[6].Night!.Lanes.Any(x => x.Current.Passed != x.Current.Total) ||
            deal.YearCents != deal.FirstCents + 11L * deal.RenewalCents ||
            fixedPrice.YearCents!=12L*deal.FirstCents) throw new InvalidDataException();
        var first=DeskText.Euros(deal.FirstCents);
        var next=DeskText.Euros(deal.RenewalCents);
        const string title="DEMO   ·   FLY + BOX";
        var intro = new Card(title, Ui.Three, Ui.DoubleCheck);
        var ending = new Card(title, Ui.NoIncrease, Ui.NapTime);
        return [
            new(3100,3,intro),
            new(4030,4,intro),
            new(8150,5,new(title,Ui.CartOnly,Ui.Pick($"{cart.Passed} of {cart.Total} cart tests passed.",$"Carrito · Pasan {cart.Passed} de {cart.Total}."))),
            new(11550,1,new(title,Ui.AlreadySeen,Ui.IWillWait)),
            new(15500,6,new(title,Ui.Pick($"All {total} tests passed!",$"¡Pasan las {total}!"),Ui.SavedCookie)),
            new(18900,2,new(title,Ui.Pick($"Coffee for {first}*?",$"¿Café por {first}*?"),Ui.Chase)),
            new(23600,8,DeskText.Increase(title,first,next,deal.YearCents)),
            new(27400,3,new(title,Ui.Pick($"What if it stays at {first}?",$"¿Y si se queda en {first}?"), Ui.Pick($"That’s {DeskText.Euros(fixedPrice.YearCents)} a year.",$"Entonces son {DeskText.Euros(fixedPrice.YearCents)} al año."))),
            new(28500,4,ending),
            new(30400,1,ending)
        ];
    }

    internal static (Frame Frame,Card Card) At(int ms,bool reduced,bool swap=false)
    {
        int start = 0;
        foreach (var cue in swap ? SwitchCues : Cues)
        {
            if (ms >= cue.Until) { start = cue.Until; continue; }
            int delay = cue.Until - ms;
            if (!reduced && cue.Pose is 4 or 5 or 6 or 8 && ms-start < 420)
            {
                float p = (ms-start)/420f;
                float y = cue.Pose == 4 ? 0 : -5 * MathF.Sin(MathF.PI*p);
                return (new(cue.Pose,0,y,cue.Pose == 4 ? -p : p,0,1,Math.Min(32,delay)), cue.Card);
            }
            return (new(cue.Pose,0,0,0,0,1,delay),cue.Card);
        }
        return (Story.Sleep,default);
    }
}
