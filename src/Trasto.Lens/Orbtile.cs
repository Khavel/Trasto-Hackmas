using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Trasto.Lens;

internal sealed record Finding(int First,int Renewal,int Licensed,bool TrialEnds,bool NoRefund,bool PayNow,PublicEvidence? Public=null)
{
    internal string? Advisory=>Public?.Flags?.FirstOrDefault();
    internal byte[] DetailForPet(PublicIntent? site,bool note) => JsonSerializer.SerializeToUtf8Bytes(new {
        v=2,currency="EUR",first=note?0:First,renewal=note?0:Renewal,duration=note?0:Public?.Months??1,upTo=false,
        plan=note?"note":Public==null?"away":Public.Plan??"monthly",
        host=site?.Domain??"orbtile.com",route=site?.Route??"pricing",terms=Public==null?"/terms":Public.Terms,
        topic=note?Advisory:Public?.Reason??"away"
    });
    internal byte[] ForPet() => JsonSerializer.SerializeToUtf8Bytes(new {
        v=1,currency="EUR",first=First,renewal=Renewal,duration=Public?.Months??1,upTo=false,plan=Public==null?"away":Public is {Reason:"trial",Plan:"solo" or "duo"}?Public.Plan:"monthly"
    });
}

internal static class Orbtile
{
    internal const string Pricing="https://orbtile.com/pricing", Terms="https://orbtile.com/terms";
    const int Limit=1024*1024;
    const string Amount=@"(0|[1-9][0-9]{0,4})\.([0-9]{2})";

    internal static void RequireIntent(byte[] message)
    {
        using var doc=JsonDocument.Parse(message,new JsonDocumentOptions { MaxDepth=1 });
        var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object || root.EnumerateObject().Count()!=2 ||
            !root.TryGetProperty("domain",out var domain) || domain.GetString()!="orbtile.com" ||
            !root.TryGetProperty("intent",out var intent) || intent.GetString()!="pricing")
            throw new InvalidDataException();
    }

    internal static async Task<string> Get(HttpClient http,string target,CancellationToken cancel,int maxBytes=Limit,Action? onSlash=null)
    {
        using var reply=await http.GetAsync(target,HttpCompletionOption.ResponseHeadersRead,cancel);
        // Accept at most a single canonical slash, retaining the validated origin
        // and exact path. Cross-site, query and sign-in redirects stay blocked.
        if(onSlash!=null && (int)reply.StatusCode is 301 or 302 or 307 or 308 &&
            reply.Headers.Location is {} location)
        {
            string alternate=target.EndsWith('/')?target[..^1]:target+"/";
            if(location.OriginalString==alternate || location.OriginalString==new Uri(alternate).AbsolutePath)
            {
                onSlash();
                return await Get(http,alternate,cancel,maxBytes);
            }
        }
        if(reply.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException("HTTP "+(int)reply.StatusCode);
        if(maxBytes is <1 or >3*Limit || reply.Content.Headers.ContentLength>maxBytes)throw new InvalidDataException("Page too large");
        if(reply.Content.Headers.ContentType?.MediaType!="text/html")throw new InvalidDataException("Not HTML");
        await using var stream=await reply.Content.ReadAsStreamAsync(cancel);
        var data=new byte[maxBytes+1];
        var length=await stream.ReadAtLeastAsync(data,data.Length,false,cancel);
        if(length==0||length>maxBytes)throw new InvalidDataException("Empty or oversized page");
        return new UTF8Encoding(false,true).GetString(data,0,length);
    }

    internal static async Task<Finding> Research(CancellationToken cancel)
    {
        using var http=new HttpClient(new SocketsHttpHandler{
            UseCookies=false,AllowAutoRedirect=false,UseProxy=false,MaxResponseHeadersLength=32,
            MaxResponseDrainSize=0,ConnectTimeout=TimeSpan.FromSeconds(4)
        });
        // Only these two constants can be requested. HTML never supplies a network target.
        var pricing=await Get(http,Pricing,cancel);
        var terms=await Get(http,Terms,cancel);
        cancel.ThrowIfCancellationRequested();
        return Compare(pricing,terms);
    }

    static IElement One(IParentNode parent,string selector)
    {
        var items=parent.QuerySelectorAll(selector);
        if(items.Length!=1)throw new InvalidDataException();
        return items[0];
    }
    static string Text(IElement element)
    {
        if(element.TextContent.Length>2048 ||
            element.QuerySelector("s,del,strike,script,style,template,[hidden],[aria-hidden=true]")!=null)
            throw new InvalidDataException();
        return Regex.Replace(element.TextContent,@"\s+"," ").Trim();
    }
    static Match MatchOnce(string text,string pattern)
    {
        var hits=Regex.Matches(text,pattern,RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        if(hits.Count!=1)throw new InvalidDataException();
        return hits[0];
    }
    static int Cents(Match m,int index=1)=>100*int.Parse(m.Groups[index].Value)+int.Parse(m.Groups[index+1].Value);

    internal static Finding Compare(string pricing,string terms)
    {
        var parser=new HtmlParser();
        using var page=parser.ParseDocument(pricing);
        using var legal=parser.ParseDocument(terms);
        var card=One(page,"main article.away-card");
        if(Text(One(card,"span.kicker"))!="Orbtile Away" || Text(One(card,"div.amount > span"))!="/ month" ||
           page.QuerySelector("a[href='/terms']")==null)throw new InvalidDataException();
        var amount=Cents(MatchOnce(Text(One(card,"div.amount > b")),@"^€"+Amount+"$"));
        var note=Text(One(card,"p.away-price-note"));
        var promo=MatchOnce(note,@"^With an Orbtile licence: 50% off, forever\. *Without a licence: €"+Amount+
            @" for your first month, then €"+Amount+@"/month\.$");
        var renewal=Cents(promo,3);
        if(amount!=Cents(promo)||!page.QuerySelectorAll("main p.fine").Any(p=>
            p.TextContent.Contains("The first-month price applies to your first Orbtile Away subscription.")))
            throw new InvalidDataException();
        if(Text(One(legal,"h2#orbtile-away"))!="Orbtile Away")throw new InvalidDataException();
        var clauses=legal.QuerySelectorAll("h2#orbtile-away + ul > li").Select(Text).ToArray();
        string Clause(string label)
        {
            var rows=clauses.Where(c=>c.StartsWith(label,StringComparison.Ordinal)).ToArray();
            if(rows.Length!=1)throw new InvalidDataException();
            return rows[0];
        }
        var monthly=Clause("Monthly subscription.");
        var normal=Cents(MatchOnce(monthly,"It costs €"+Amount+@" a month, VAT included, and renews each month until you cancel\."));
        var later=Cents(MatchOnce(monthly,"after that, it costs €"+Amount+@" a month\."));
        var licensed=Cents(MatchOnce(monthly,@"If your account has an Orbtile 1\.x or Founder licence and you subscribe in that account, it costs €"+Amount+@" a month\."));
        if(normal!=renewal||later!=renewal||monthly.Count(c=>c=='€')!=3||
            Math.Abs(2*licensed-renewal)>1)throw new InvalidDataException();
        var trial=Clause("In the trial.");
        return new(amount,renewal,licensed,
            trial.Contains("It ends by itself and does not turn into a subscription."),
            Clause("Refunds.").Contains("We don’t refund a month that has started."),
            trial.Contains("If you subscribe earlier, you pay at once and your paid month starts that day."));
    }
}
