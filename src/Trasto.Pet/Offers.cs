using System.Text.Json;
using Trasto.Lens;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

internal static class Offers
{
    internal static Scene Animation(Quote q)=>q.Topic switch {
        "cancel" or "extra" or "commit"=>Scene.Dig,
        "checkout" or "annual" or "seat"=>Scene.Sniff,
        _=>Scene.Pounce
    };
    internal static string Name(Quote q)=>q.Plan switch {
        "solo"=>"Premium Individual","duo"=>"Premium Duo","away"=>Pick("Away · No licence","Away · Sin licencia"),
        _=>q.Host??Pick("Public offer","Oferta pública")
    };
    internal static string Advice(Quote q)=>q.Topic switch {
        "cancel"=>Pick("I spotted a cancellation fee. Check when it applies.","Hay una cláusula de penalización. Comprueba cuándo se aplica."),
        "commit"=>Pick("Monthly payments can still tie you in for a year.","Pagar cada mes puede exigir un año de permanencia."),
        "annual"=>Pick("There’s a yearly option. Check how much is due today.","Hay una opción anual. Comprueba cuánto pagas hoy."),
        "extra"=>Pick("I found a possible extra charge. Check what’s included before you pay.","He visto un posible coste extra. Comprueba qué incluye el precio."),
        "seat"=>Pick("That rate may be per person. Count the seats before you multiply.","Puede ser un precio por persona. Cuenta los usuarios antes de multiplicar."),
        "checkout"=>Pick("The renewal amount appears at checkout. I can’t see your checkout.","La renovación se indica al pagar. No puedo ver tu compra."),
        "away"=>Pick("First paid month without a licence. The free trial ends on its own.","Primer mes de pago sin licencia. La prueba termina sola."),
        "trial"=>Pick("Public trial. Check eligibility and cancel before it ends to avoid automatic charges.","Prueba pública. Revisa los requisitos y cancela a tiempo para evitar cobros automáticos."),
        _=>Pick("Public rate. Check eligibility and the amount at checkout.","Precio público. Revisa los requisitos y el importe al pagar.")
    };
    internal static string Qualifier(Quote q)=>q.Topic=="trial"
        ?Pick("Public trial · yours may differ","Prueba pública · puede variar")
        :Pick("Public rate · yours may differ","Tarifa pública · puede variar");

    internal static string Rate(Quote q)=>
        $"{q.Duration} × {Money(q.First)} → {Money(q.Renewal)}"+Pick("/mo","/mes");

    internal static string Breakdown(Quote q)
    {
        if(q.Year is not long total)return Name(q);
        string label=q.Plan=="monthly"?Pick("Public example","Ejemplo público"):Name(q);
        return label+Pick($" · Est. {Money(total)} in year 1",$" · Año 1 ≈ {Money(total)}")+
            Environment.NewLine+Pick("Your offer may differ.","Tu oferta puede variar.");
    }

    internal static Card Caption(Quote q)
    {
        string action=q.Topic switch {
            "cancel"=>Pick("Tap to check when it applies","Pulsa para ver cuándo se aplica"),
            "annual"=>Pick("Tap for the billing details","Pulsa para ver cómo se cobra"),
            "seat"=>Pick("Tap to check the price per seat","Pulsa para ver el coste por plaza"),
            "checkout"=>Pick("Tap for the renewal details","Pulsa para ver la renovación"),
            _=>Pick("Tap for the fine print","Pulsa para ver la letra pequeña")
        };
        string main=q.Topic switch {
            "cancel"=>Pick("Leaving may cost you","Salir puede costarte"),
            "commit"=>Pick("A year? Hold on…","¿Todo un año?"),
            "extra"=>Pick("Psst… an extra fee?","¿Un coste extra?"),
            "checkout"=>Pick("Check the next bill","Ojo a la renovación"),
            "annual"=>Pick("Peek at the yearly bill","Ojo al pago anual"),
            "seat"=>Pick("How many seats?","¿Cuántas personas?"),
            _=>Rate(q)
        };
        if(q.Year!=null)
        {
            action=Qualifier(q);
            // The desktop wire has no free-text plan identifier. Keep generic
            // public examples in the receipt alongside the eligibility caveat.
            if(q.Plan=="monthly" || main.Length>25)
                main=Pick("Check the renewal","Revisa la renovación");
        }
        return new(Name(q),main,action,true);
    }
}

internal sealed record Renewal(string Host,DateTime Day)
{
    internal DateTime Due=>Day.Date.AddDays(-1).AddHours(9);
    internal bool Valid=>Day==Day.Date&&Day.Year is >=2026 and <=9998&&
        Host is {Length:>0 and <=100}&&SafeHost(Host);
    static bool SafeHost(string host)
    {
        try{PublicIntent.Create(host,"pricing");return true;}catch(InvalidDataException){return false;}
    }
}

internal sealed class RenewalBook(string path)
{
    internal List<Renewal> Items{get;private set;}=[];
    internal bool Unavailable{get;private set;}
    internal void Load()
    {
        try
        {
            if(!File.Exists(path))return;
            if(new FileInfo(path).Length>16384||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException();
            var items=JsonSerializer.Deserialize<List<Renewal>>(File.ReadAllText(path));
            if(items==null||items.Count>32||items.Any(i=>i==null||!i.Valid))throw new InvalidDataException();
            Items=items.OrderBy(i=>i.Day).ToList();
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        { Unavailable=true; }
    }
    internal bool Save(Renewal entry,bool remove=false)
    {
        if(Unavailable||!entry.Valid)return false;
        var updated=Items.Where(x=>x!=entry).ToList();
        if(!remove)updated.Add(entry);
        if(updated.Count>32)return false;
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
            File.WriteAllText(tmp,JsonSerializer.Serialize(updated));
            File.Move(tmp,path,true);
            Items=updated.OrderBy(i=>i.Day).ToList();
            return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
        finally {try{File.Delete(tmp);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}}
    }
}
