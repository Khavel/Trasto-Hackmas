using System.Text.RegularExpressions;

namespace Trasto.Lens;

internal static partial class PublicResearch
{
    // Match short, explicit public billing clauses. An annual option is not a
    // commitment. The examples below cannot establish which plan was selected.
    static readonly (string Key,Regex Pattern)[] Signals = [
        Rule("cancel", @"\b(?:(?:early )?(?:cancellation|termination) (?:fee|penalty)s?|(?:penalizaci[oó]n|cargo|comisi[oó]n) por (?:cancelaci[oó]n|baja)(?: anticipada)?)\b"),
        Rule("commit", @"\b(?:(?:annual|yearly|12[- ]month) (?:commitment|contract)|(?:minimum (?:term|commitment)(?: of| is)?|permanencia(?: m[ií]nima)?(?: de)?) 12 (?:months|meses)|compromiso anual|12 monthly payments (?:are )?required|(?:se requieren |obligaci[oó]n de )12 pagos mensuales)\b"),
        Rule("extra", @"\b(?:(?:additional|extra|mandatory|one[- ]time) (?:processing |service |setup |activation )?fees?|(?:setup|activation|processing|service) fees? (?:of|appl\w+|will|are)|plus (?:a |an )?(?:service|processing|activation) fee|(?:gastos|cargos|costes) adicionales|(?:cuota|gastos|cargo) de (?:alta|activaci[oó]n|gesti[oó]n)|m[aá]s IVA|IVA no incluido|(?:excludes|excluding) (?:VAT|tax(?:es)?))\b"),
        Rule("checkout", @"\b(?:renewal (?:price|amount)|precio de renovaci[oó]n).{0,55}(?:checkout|al pagar)\b"),
        Rule("annual", @"\b(?:(?:paid|paying|billed|pay|bill|charged|invoiced) (?:annually|yearly)|annual billing|(?:annual|yearly) (?:subscription|plan|membership)\b[^.!?;]{0,62}\b(?:billed|paid|charged) up ?front|facturaci[oó]n anual|pago anual|se factura anualmente)\b"),
        Rule("seat", @"\b(?:per (?:member|seat|user|person)|por (?:usuario|persona))\b|/\s*(?:user|usuario|seat|member)\b")
    ];
    static (string,Regex) Rule(string key,string pattern)=>(key,new Regex(pattern,
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(80)));

    static Finding Enrich(Finding result,string[] lines,string[] clauses)
    {
        if(result.Public is not { } meta)return result;
        var found=new Dictionary<string,(string Text,bool Legal)>();
        foreach(var (rows,legal) in new[]{(clauses,true),(lines,false)})
        foreach(var sentence in rows)
        foreach(var row in Regex.Split(sentence,@"(?<=[.!?;])\s+|,\s+(?:but|pero)\s+",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(80)))
        {
            foreach(var (key,pattern) in Signals)
            {
                var m=pattern.Match(row);
                if(!m.Success)continue;
                if(key=="seat"&&(!Has(row,@"(?:[$€£]|\b(?:price|cost|billed|monthly|month|mes|tarifa|precio)\b)")||
                    Has(row,@"\b(?:prompts?|storage|GB|MB|TB|credits?|messages?|requests?|files?|tokens?|minutes?|projects?|tasks?|AI actions?)\b")))continue;
                if(key=="extra"&&
                    (Has(row,@"\b(?:optional|optionally|porting|add-ons?|fax|additional services|opcional|env[ií]os?)\b")||
                    legal&&!Has(row,@"\b(?:subscription|renewal|membership|suscripci[oó]n|renovaci[oó]n|cuota)\b")))continue;
                // Negation belongs to this sentence, not every plan on the page.
                // "IVA no incluido" itself describes an exclusion.
                var context=key=="extra"&&Has(m.Value,@"\bIVA no incluido\b")?
                    row.Remove(m.Index,m.Length):row;
                if(row.EndsWith('?')||Has(context,@"\b(no|not|never|free of|without|sin|ning[uú]n[ao]?|exent[oa]|gratuit[oa]|waiv\w*|eliminad\w*|zero|avoid|unavailable|isn['’]t|doesn['’]t)\b"))
                    continue;
                if(key is "cancel" or "extra"&&
                   Has(context,@"[$€£]\s*0(?:[.,]00)?(?!\d|[.,]\d)|(?<![\d.,])0(?:[.,]00)?\s*[$€£]|\b(?:free|gratis)\b"))continue;
                found.TryAdd(key,(Snippet(row,m),legal));
            }
        }
        var flags=Signals.Select(s=>s.Key).Where(k=>found.ContainsKey(k))
            .OrderBy(k=>k=="checkout"?0:1).ToArray();
        if(flags.Length>0)
        {
            var quote=found[flags[0]];
            return result with {Public=meta with { Flags=flags,Evidence=quote.Text,FromTerms=quote.Legal }};
        }
        if(meta.Reason is "seat" or "annual" or "checkout")return result with {Public=meta with {Reason="unknown"}};
        return result;
    }

    static string Snippet(string text,Match m)
    {
        int start=Math.Max(0,m.Index-54),end=Math.Min(text.Length,start+165);
        if(char.IsLowSurrogate(text[start]))start++;
        if(end<text.Length&&char.IsLowSurrogate(text[end]))end--;
        return (start>0?"…":"")+Regex.Replace(text[start..end],@"[\p{Cc}\p{Cf}]","")+(end<text.Length?"…":"");
    }
}
