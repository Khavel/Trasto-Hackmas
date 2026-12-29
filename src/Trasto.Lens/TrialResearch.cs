using AngleSharp.Dom;
using System.Text.RegularExpressions;

namespace Trasto.Lens;

// Small extractive text model. The only prediction is whether a clause
// describes trial conversion. Prices and plan identity always come from HTML.
internal static class TrialClassifier
{
    // Bilingual training examples authored for this task. No merchant names,
    // offer amounts, personal data or training on visits.
    static readonly string[] Positive=[
        "A free trial automatically converts to a paid subscription unless you cancel before it ends",
        "At the end of the trial we will automatically charge your payment method unless you cancel",
        "After the trial you automatically start paying the recurring monthly subscription fee",
        "Unless cancelled during the trial your first payment will be taken automatically after expiry",
        "Your subscription automatically renews at the regular rate when the trial expires",
        "Finalizada la prueba gratuita abonará el precio mensual del servicio, con renovación automática hasta su cancelación",
        "Si no se cancela antes del fin del periodo de prueba, el primer día posterior se realizará un cargo automático por el precio vigente de la suscripción recurrente según la periodicidad acordada con el cliente",
        "Unless you cancel before the trial period ends, the first subscription fee is automatically charged on the next day to your chosen payment method at the applicable recurring rate",
        "Tras la prueba se cobrará automáticamente la suscripción salvo que la canceles antes",
        "Al finalizar el periodo de prueba empezaremos a cobrarte automáticamente la cuota mensual",
        "Si no cancelas la prueba te convertirás automáticamente en suscriptor de pago",
        "El cargo recurrente se aplicará al método de pago al terminar la prueba a menos que se cancele",
        "Tras el periodo de prueba se renueva automáticamente el plan de pago y se carga la primera mensualidad"
    ];
    static readonly string[] Negative=[
        "Trial access expires automatically and there is no charge",
        "Your subscription ends on cancellation and your account reverts to the free plan",
        "We automatically delete your payment details after your trial",
        "After cancelling a paid plan you return to your free account automatically",
        "Your trial automatically switches to free access when cancelled before the end date",
        "Student discounts convert to a standard paid subscription when verification expires",
        "A promotional offer may apply to new users only",
        "You can cancel a subscription at any time and get a receipt for payments",
        "La prueba termina automáticamente sin coste ni cobro",
        "Se elimina automáticamente el método de pago de la cuenta al finalizar la prueba",
        "Los estudiantes pasan automáticamente al precio completo al acabar su descuento",
        "Si cancelas la prueba tu cuenta cambiará automáticamente a una cuenta gratuita",
        "Si se cancela la suscripción los miembros de la familia pierden el acceso automáticamente",
        "Para iniciar la prueba puedes registrar una tarjeta como método de pago"
    ];

    // Rocchio classifier over binary character n-grams. Unit-length training
    // documents, normalized class centroids, abstain on a weak cosine margin.
    static HashSet<string> Features(string text)
    {
        var result=new HashSet<string>(StringComparer.Ordinal);
        foreach(Match token in Regex.Matches(text.ToLowerInvariant(),@"\p{L}{4,}"))
        {
            string word="^"+token.Value+"$";
            for(int i=0;i+4<=word.Length;i++)result.Add(word.Substring(i,4));
        }
        return result;
    }

    static Dictionary<string,double> Train(string[] examples)
    {
        var weights=new Dictionary<string,double>(StringComparer.Ordinal);
        foreach(var example in examples)
        {
            var features=Features(example);
            foreach(string f in features)weights[f]=weights.GetValueOrDefault(f)+1/Math.Sqrt(features.Count);
        }
        double norm=Math.Sqrt(weights.Values.Sum(x=>x*x));
        foreach(string key in weights.Keys)weights[key]/=norm;
        return weights;
    }
    // Distinct class centroids prevent the distribution of languages across
    // the examples from becoming a predictor of the billing outcome.
    static bool Spanish(string text)=>Regex.IsMatch(text,@"\b(prueba|suscripción|cuenta|estudiantes)\b",RegexOptions.IgnoreCase);
    static readonly Dictionary<string,double> EsYes=Train(Positive.Where(Spanish).ToArray()),
        EsNo=Train(Negative.Where(Spanish).ToArray()),
        EnYes=Train(Positive.Where(t=>!Spanish(t)).ToArray()),
        EnNo=Train(Negative.Where(t=>!Spanish(t)).ToArray());
    internal static double Margin(string text)
    {
        var (conversion,other)=Spanish(text)?(EsYes,EsNo):(EnYes,EnNo);
        var features=Features(text);
        features.RemoveWhere(f=>!conversion.ContainsKey(f)&&!other.ContainsKey(f));
        if(features.Count<20)return 0;
        return features.Sum(f=>conversion.GetValueOrDefault(f)-other.GetValueOrDefault(f))/Math.Sqrt(features.Count);
    }
}

internal static partial class PublicResearch
{
    // Only use a complete, self-contained price transition corroborated by
    // an independent plan card. A different offer in the user's tab is possible.
    static Finding? TrialBrief(IDocument page,string[] lines,string[] terms,
        HashSet<(int first,int months,int next)> offers,string path)
    {
        const string trial=@"\b(?:trial|prueba)\b";
        const string conflict=@"\b(?:no (?:se |te )?(?:cobr\w*|ren\w*|convert\w*|carg\w*)|sin (?:cargos?|renovación)|not automatically|not be charged|not convert|does not|will not|won't|never|no (?:automatic |recurring )?(?:charge|payment|renewal)|trial ends automatically|prueba (?:termina|finaliza) automáticamente|billed annually|facturación anual|per seat|por usuario|excluding tax|más IVA)\b";
        if(terms.Length==0||terms.Any(t=>Has(t,conflict)||Has(t,Money))||lines.Any(t=>Has(t,conflict)))return null;
        var candidates=terms.Where(t=>Has(t,trial)&&
            !Has(t,@"\b(?:free account|free plan|cuenta gratuita|plan gratuito|delet\w*|eliminar\w*)\b")&&Has(t,@"\b(?:automatically|automáticamente)\b")&&
            Has(t,@"\b(?:cancel\w*|cancele\w*)\b")&&
            Has(t,@"\b(?:charg\w*|paid|paying|cobr\w*|carg\w*|pago)\b")&&
            Has(t,@"\b(?:end\w*|after|expir\w*|final\w*|tras|termin\w*)\b")).Take(33).ToArray();
        if(candidates.Length is 0 or >32)return null;
        var clause=candidates.MaxBy(TrialClassifier.Margin)!;
        if(TrialClassifier.Margin(clause)<0.075)return null;
        var heads=page.QuerySelectorAll("h2,h3");
        if(heads.Length>120)return null;
        var matched=new Dictionary<(string plan,string heading,int months,int next,bool eligibility),string>();
        foreach(var head in heads)
        {
            string heading=Clean(head.TextContent).ToLowerInvariant();
            string? plan=heading switch
            {
                "individual" or "premium individual"=>"solo",
                "duo" or "premium duo"=>"duo",
                _ when Has(heading,@"\A[\p{L}][\p{L} ]{2,26}\z")=>"monthly",
                _=>null
            };
            if(plan==null||head.ParentElement is not { } box||box.TextContent.Length>550||
               box.QuerySelectorAll("h2,h3").Length!=1)continue;
            var parts=Paragraphs(box).ToArray();
            if(!parts.Contains(Clean(head.TextContent)))continue;
            string text=string.Join(" ",parts);
            if(Regex.Matches(text,Money).Count!=2||Has(text,@"\b(?:annual\w*|anual|per user|por usuario|hasta|from|example|ejemplo|up to|desde)\b|[$£¥]"))continue;
            var card=Pattern.Match(text);
            if(!card.Success||Cents(card.Groups["n"].Captures[0].Value)!=0)continue;
            int months=card.Groups["months"].Success?int.Parse(card.Groups["months"].Value):1;
            int next=Cents(card.Groups["n"].Captures[1].Value);
            if(next<=0||!offers.Contains((0,months,next)))continue;
            // Generic plan names are matched locally and never become desktop text.
            string label=plan switch {
                "solo"=>@"\bPremium Individual\b","duo"=>@"\bPremium Duo\b",
                _=>@"\b"+Regex.Escape(heading)+@"\b"
            };
            // Do not choose the first of two incompatible rates for this plan.
            if(lines.Any(s=>Has(s,label)&&
                Regex.Matches(s,Money+@"\s*"+Period+@"\b",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100))
                    .Any(price=>Cents(price.Groups["n"].Value)!=next&&Cents(price.Groups["n"].Value)!=0)))
                return null;
            var named=lines.Where(s=>Has(s,label)&&
                (plan=="monthly"||!Has(s,plan=="solo"?@"\bDuo\b":@"\bIndividual\b"))&&Regex.Matches(s,Money).Count==2&&
                !Has(s,@"\b(?:example|ejemplo|expired|caducad\w*|not available|no disponible)\b")).ToArray();
            foreach(string line in named)
            {
                var m=Pattern.Match(line);
                if(!m.Success||Cents(m.Groups["n"].Captures[0].Value)!=0||
                    Cents(m.Groups["n"].Captures[1].Value)!=next||
                    (m.Groups["months"].Success?int.Parse(m.Groups["months"].Value):1)!=months)continue;
                matched.TryAdd((plan,heading,months,next,Has(line,@"\b(?:si no has probado|new subscribers only|new customers only)\b")),Snippet(line,m));
            }
        }
        if(matched.Count!=1||matched.Keys.Single().plan=="monthly"&&offers.Count!=1)return null;
        var found=matched.Keys.Single();
        // A policy applying exclusively to another plan cannot corroborate this offer.
        if(Has(clause,@"\b(duo|individual|family|familia|student|estudiante|basic|pro|starter|enterprise)\b")&&
            !Has(clause,@"\b"+Regex.Escape(found.heading)+@"\b"))return null;
        var excerpt=Snippet(clause,Regex.Match(clause,@"\b(?:automatically|automáticamente)\b",RegexOptions.IgnoreCase));
        return new(0,found.next,0,false,false,false,new("trial",found.months,path,found.plan,found.eligibility,Evidence:matched[found],RenewalEvidence:excerpt));
    }
}
