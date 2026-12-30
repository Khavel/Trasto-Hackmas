using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Trasto.Lens;

internal static partial class PublicResearch
{
    // IPv4 only in this pilot. Reject the entire answer set on any special
    // address. The socket connects to the validated IP, TLS still uses the host.
    internal static bool PublicV4(IPAddress ip)
    {
        var b=ip.GetAddressBytes();
        if(b.Length!=4)return false;
        return b[0] switch {
            0 or 10 or 127 or >=224=>false,
            100=>b[1] is <64 or >127,
            169=>b[1]!=254,
            172=>b[1] is <16 or >31,
            192=>b[1] is not (0 or 168) && !(b[1]==88&&b[2]==99),
            198=>b[1] is not (18 or 19) && !(b[1]==51&&b[2]==100),
            203=>b[1]!=0||b[2]!=113,
            _=>true
        };
    }

    internal static async Task<Finding> Run(PublicIntent request,CancellationToken cancel)
    {
        PublicIntent.Create(request.Domain,request.Route);
        using var http=new HttpClient(new SocketsHttpHandler{
            UseCookies=false,AllowAutoRedirect=false,UseProxy=false,MaxResponseHeadersLength=32,
            MaxResponseDrainSize=0,ConnectTimeout=TimeSpan.FromSeconds(4),
            ConnectCallback=async (ctx,ct)=>{
                if(ctx.DnsEndPoint.Port!=443||ctx.DnsEndPoint.Host!=request.Domain)throw new InvalidDataException();
                var ips=await Dns.GetHostAddressesAsync(request.Domain+".",AddressFamily.InterNetwork,ct);
                if(ips.Length==0||!ips.All(PublicV4))throw new InvalidDataException();
                var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                try{
                    await socket.ConnectAsync(ips,443,ct);
                    return new NetworkStream(socket,ownsSocket:true);
                }catch{socket.Dispose();throw;}
            }
        });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Trasto/0.7");
        // Some public pricing pages embed a large hydration payload. Keep terms at 1 MiB.
        bool usedSecondRequest=false;
        var html=await Orbtile.Get(http,request.Address,cancel,3*1024*1024,()=>usedSecondRequest=true);
        var page=new HtmlParser().ParseDocument(html);
        var legal=usedSecondRequest?null:TermsPath(request,page);
        cancel.ThrowIfCancellationRequested();
        IDocument? terms=null;
        if(legal!=null)
        {
            try{terms=new HtmlParser().ParseDocument(await Orbtile.Get(http,request.Origin+legal,cancel));}
            catch(Exception e) when (e is InvalidDataException or HttpRequestException){legal=null;}
        }
        cancel.ThrowIfCancellationRequested();
        return Analyze(page,terms,legal);
    }

    internal static string? TermsPath(PublicIntent request,IDocument doc)
    {
        var choices=new HashSet<string>();
        var links=doc.QuerySelectorAll("a[href]");
        if(links.Length>1200)return null;
        foreach(var a in links)
        {
            var raw=a.GetAttribute("href")!;
            if(raw.StartsWith(request.Origin+"/",StringComparison.Ordinal))raw=raw[request.Origin.Length..];
            if(!PublicIntent.ValidTerms(raw)||!SameLocale(request.Route,raw))continue;
            if(Regex.IsMatch(Clean(a.TextContent),@"\b(terms|renewal|condiciones|renovación|términos|cancellation|refund|cancelación)\b",RegexOptions.IgnoreCase))
                choices.Add(raw);
        }
        // Never pick an arbitrary document when links disagree.
        if(choices.Count>1)return null;
        return choices.SingleOrDefault();
    }

    static string Clean(string s)=>Regex.Replace(s,@"\s+"," ").Trim();
    static IEnumerable<string> Paragraphs(IParentNode doc)=>Rows(doc).Select(r=>r.Text);
    readonly record struct SourceLine(string Text,string? Heading);
    static IEnumerable<SourceLine> Rows(IParentNode doc)
    {
        string? heading=null;
        // Don't read an inline fragment separately from its enclosing sentence.
        // "No <strong>annual commitment</strong>" must stay together.
        var emitted=new HashSet<IElement>();
        var items=doc.QuerySelectorAll("p,li,small,h1,h2,h3,h4,aside,td,summary,div,span,strong,label,em");
        if(items.Length>12000)throw new InvalidDataException("Page too complex");
        foreach(var item in items)
        {
            bool hidden=false;
            int depth=0;
            for(var parent=item;parent!=null;parent=parent.ParentElement)
            {
                if(++depth>100)throw new InvalidDataException("Page depth exceeded");
                if(emitted.Contains(parent)||parent.HasAttribute("hidden")||parent.HasAttribute("inert")||
                   parent.GetAttribute("style") is { } style&&Has(style, @"display\s*:\s*none|visibility\s*:\s*hidden")||parent.GetAttribute("aria-hidden")=="true"||
                   parent.LocalName is "form" or "del" or "s" or "template" or "nav" or "strike" or "script" or "style" or "noscript")
                {hidden=true;break;}
            }
            if(!hidden && item.LocalName is ("h1" or "h2" or "h3" or "h4"))heading=Clean(item.TextContent);
            if(item.ChildElementCount>15 || item.QuerySelector("div,p,li,aside,td,summary,h1,h2,h3,h4")!=null)continue;
            if(hidden||item.QuerySelector("s,del,strike,script,style,template,[hidden],[inert],form,input,[aria-hidden=true]")!=null||
                item.QuerySelectorAll("[style]").Any(e=>Has(e.GetAttribute("style")!,@"display\s*:\s*none|visibility\s*:\s*hidden")))continue;
            // Keep sibling labels legible ("USD" + "per user") while preserving
            // the negation on the enclosing line. Never concatenate price digits.
            var text=Clean(string.Join(" ",item.GetDescendants().OfType<IText>().Select(t=>t.TextContent)));
            if(text.Length is >0 and <=1200)
            {
                emitted.Add(item);
                yield return new(text,heading);
            }
        }
    }

    const string Money=@"(?:€\s?(?<n>[0-9]{1,4}(?:[.,][0-9]{2})?)|(?<n>[0-9]{1,4}(?:[.,][0-9]{2})?)\s?€)";
    const string Period=@"(?:/\s*(?:month|mo|mes)|a month|per month|al mes)";
    const string Tail=@"\s*[,.;]?\s*(?:then|afterwards|luego|después|a continuación)\s*,?\s*"+Money+@"\s*"+Period+@"\b";
    const string Intro=@"(?<![\d.,\-])"+Money+@"\s*(?:"+Period+@"\s+)?(?:for (?:your |the )?first month|(?:for |por |durante )(?<months>1[0-2]|[1-9]) (?:months?|mes(?:es)?)|el primer mes)";
    static readonly Regex Pattern=new(Intro+Tail,
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    static readonly Regex Single=new(@"\A"+Intro+@"[.!]?\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    static readonly Regex Recurring=new(@"\b(?:renews automatically (?:at|for)|automatically renews (?:at|for)|se renueva automáticamente (?:a|por))\s*"+Money+@"\s*"+Period+@"(?=[.,; ]|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    static int Cents(string s)=>int.Parse(s.Split('.',',')[0])*100+(s.Contains('.')||s.Contains(',')?int.Parse(s[^2..]):0);
    static bool Has(string text,string re)=>Regex.IsMatch(text,re,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));

    internal static Finding Analyze(IDocument page,IDocument? terms,string? path)
    {
        var pricing=Rows(page).Take(2501).ToArray();
        var legal=terms==null?[]:Rows(terms).Take(2501).ToArray();
        if(pricing.Length>2500||legal.Length>2500)throw new InvalidDataException("Too many clauses");
        var lines=pricing.Select(r=>r.Text).Distinct().ToArray();
        var clauses=legal.Select(r=>r.Text).Distinct().ToArray();
        var original=Evaluate(page,terms,path,lines,clauses);
        if(original.Public?.Reason=="verified")original=BindSources(original,pricing,legal);
        var enriched=Enrich(original,lines,clauses);
        // No candidate figures in a review or advisory packet, even for an older UI.
        if(enriched.Advisory!=null || enriched.Public?.Reason is not ("verified" or "trial"))
            return enriched with { First=0,Renewal=0,Public=enriched.Public! with {
                Reason=enriched.Public!.Reason is "verified" or "trial"?"ambiguous":enriched.Public.Reason,
                Months=0,Plan=null,RenewalEvidence=null,
                Evidence=enriched.Advisory==null?null:enriched.Public!.Evidence } };
        return enriched;
    }

    static Finding Evaluate(IDocument page,IDocument? terms,string? path,string[] lines,string[] clauses)
    {
        var all=string.Join("\n",lines);
        var legal=string.Join("\n",clauses);
        Finding Note(string reason)=>new(0,0,0,false,false,false,new(reason,0,path));
        if(Has(all,@"(?:renewal (?:price|amount)|precio de renovación).{0,55}(?:checkout|al pagar)"))
            return Note("checkout");
        var offers=new HashSet<(int first,int months,int next)>();
        bool restricted=false;
        foreach(var line in lines)
        {
            foreach(Match m in Pattern.Matches(line))
            {
                var values=m.Groups["n"].Captures;
                if(values.Count!=2)continue;
                int first=Cents(values[0].Value),next=Cents(values[1].Value);
                int months=m.Groups["months"].Success?int.Parse(m.Groups["months"].Value):1;
                if(first!=0&&months>1&&!Has(m.Value[..(m.Groups["months"].Index-m.Index)],Period))return Note("ambiguous");
                if(Has(line,@"\b(?:up to|hasta|per (?:user|seat)|por usuario|annual|anual|except|unless|from|desde|additional|extra|fees?|taxes|más IVA|weeks?|semanas?)\b"))return Note("ambiguous");
                offers.Add((first,months,next));
                restricted|=Has(line,@"\b(?:only|solo|exclusiv\w*|si no|eligible|new customers|nuevos|without|sin licencia)\b");
            }
        }
        var renewals=clauses.SelectMany(s=>Recurring.Matches(s)).Select(m=>Cents(m.Groups["n"].Value)).Distinct().ToArray();
        Finding Multiple()
        {
            if(offers.Count==0)return Note("multiple");
            // The terms may describe billing without quoting a price. Keep
            // this finding distinct from a two-source numeric verification.
            if(path!=null&&terms!=null&&renewals.Length==0&&offers.Count<=8)
            {
                var insight=TrialBrief(page,lines,clauses,offers,path);
                if(insight!=null)return insight;
            }
            return Note("multiple");
        }
        if(offers.Count>1||renewals.Length>1)return Multiple();
        if(offers.Count==0&&renewals.Length==1)
        {
            var intro=lines.Select(s=>Single.Match(StripNamedIntro(s))).Where(m=>m.Success).ToArray();
            if(intro.Length!=1)return Note("ambiguous");
            var m=intro[0];
            int first=Cents(m.Groups["n"].Value);
            int months=m.Groups["months"].Success?int.Parse(m.Groups["months"].Value):1;
            if(first!=0&&months>1&&!Has(m.Value,Period))return Note("ambiguous");
            offers.Add((first,months,renewals[0]));
        }
        if(offers.Count==0)
        {
            if(Has(all,@"\b(?:(?:paid|paying|billed|pay|bill) (?:annually|yearly)|facturaci[oó]n anual|pago anual)\b"))return Note("annual");
            if(Has(all,@"\b(?:per\s+(?:member|seat|user|person)|por usuario|por persona)\b|/\s*(?:user|usuario|seat|member)\b"))return Note("seat");
            return Note("unknown");
        }
        var offer=offers.Single();
        if(offer.next<=offer.first)return Note("flat");
        var otherRates=Regex.Matches(all+"\n"+legal,Money+@"\s*"+Period+@"\b",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(150));
        if(otherRates.Any(m=>Cents(m.Groups["n"].Value)!=offer.next&&Cents(m.Groups["n"].Value)!=offer.first))
            return Multiple();
        var combined=all+"\n"+legal;
        if(Has(combined,@"\b(?:does not renew|not renew|no se renueva|annual|annually|yearly|anual|permanencia|per seat|per user|por usuario|additional fee|up to|hasta|example|ejemplo|except|unless(?! (?:you )?cancel))\b")||
           (renewals.Length>0||offer.first>0)&&Has(combined,@"\bunless\b")||
           Has(combined,@"[$£¥]")||renewals.Length==1&&renewals[0]!=offer.next)return Note("ambiguous");
        restricted|=Has(combined,@"\b(?:eligibility|for new|only for|solo para|subject to|new subscribers|nuevos clientes|si no has|valid until|expires|termina el)\b");
        // A rate must be syntactically bound to a recurring clause. Refuse
        // unrelated amounts even if they appear in a different pricing block.
        var amounts=Regex.Matches(combined,Money,RegexOptions.None,TimeSpan.FromMilliseconds(150));
        if(amounts.Any(m=>Cents(m.Groups["n"].Value)!=offer.next&&Cents(m.Groups["n"].Value)!=offer.first))return Multiple();
        if(offer.first==0&&path!=null&&terms!=null&&renewals.Length==0)
        {
            var trial=TrialBrief(page,lines,clauses,offers,path);
            if(trial!=null)return trial;
        }
        var reason=restricted?"restricted":path!=null&&renewals.Length==1?"verified":"advertised";
        return new(offer.first,offer.next,0,false,false,false,new(reason,offer.months,path));
    }
}

internal sealed record PublicEvidence(string Reason,int Months,string? Terms,string? Plan=null,bool NewOnly=false,string[]? Flags=null,string? Evidence=null,bool FromTerms=false,string? RenewalEvidence=null);
