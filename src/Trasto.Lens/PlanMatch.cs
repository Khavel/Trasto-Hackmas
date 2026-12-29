using System.Text.RegularExpressions;

namespace Trasto.Lens;

internal static partial class PublicResearch
{
    static bool SameLocale(string route,string legal)
    {
        static string Locale(string value)
        {
            var first=value.TrimStart('/').Split('/')[0];
            return first is "es" or "en" || first.StartsWith("es-") || first.StartsWith("en-") ? first : "";
        }
        var a=Locale(route);
        var b=Locale(legal);
        return b==""||a==b;
    }

    static readonly Regex NamedIntro=new(
        @"\A(?<name>[\p{L}][\p{L}\d +\-]{0,40}?)(?: costs?| cuesta|:| \u2014) (?<amount>.+)\z",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(80));
    static string StripNamedIntro(string line)
    {
        var named=NamedIntro.Match(line);
        return named.Success?named.Groups["amount"].Value:line;
    }

    // Only the offer and the renewal lines take part. Equal numbers alone
    // cannot identify a plan. Never pass an arbitrary plan name to desktop.
    static string? Subject(SourceLine row,string prefix)
    {
        static string? Normalize(string value)
        {
            var name=value.Trim().TrimEnd(':','.',',','–','—').TrimEnd().ToLowerInvariant();
            if(name is "" or "it" or "the subscription" or "la suscripción")return "";
            if(!Has(name,@"\A[\p{L}][\p{L}\d +\-]{0,40}\z")||
                Has(name,@"\b(no|not|never|sin|without|only|except|unless|desde|from|or|and|y|o)\b"))return null;
            return name;
        }
        var label=Normalize(prefix);
        var heading=Normalize(row.Heading??"");
        if(label==null||heading==null)return null;
        if(heading is "prices" or "pricing" or "plans" or "precios" or "planes" or
            "terms" or "billing" or "renewal" or "condiciones" or "subscription terms")heading="";
        if(label!=""&&heading!=""&&label!=heading)return null;
        return label!=""?label:heading;
    }

    static Finding BindSources(Finding result,SourceLine[] prices,SourceLine[] terms)
    {
        Finding Unclear()=>new(0,0,0,false,false,false,new("ambiguous",0,result.Public!.Terms));
        var offers=prices.Where(row=>Pattern.IsMatch(row.Text)||Single.IsMatch(StripNamedIntro(row.Text))).ToArray();
        var renewals=terms.Where(row=>Recurring.IsMatch(row.Text)).ToArray();
        if(offers.Length!=1||renewals.Length!=1)return Unclear();
        var ad=offers[0];
        var legal=renewals[0];
        var transition=Pattern.Match(ad.Text);
        var named=NamedIntro.Match(ad.Text);
        var renewal=Recurring.Match(legal.Text);
        var intro=transition.Success?transition:Single.Match(StripNamedIntro(ad.Text));
        if(!intro.Success||intro.NextMatch().Success||renewal.NextMatch().Success)return Unclear();
        var prefix=named.Success?named.Groups["name"].Value:ad.Text[..intro.Index];
        var left=Subject(ad,prefix);
        var right=Subject(legal,legal.Text[..renewal.Index]);
        if(left==null||right==null||left!=right)return Unclear();
        // Bare rates are comparable only on two single-statement documents.
        if(left==""&&(prices.Length!=1||terms.Length!=1))return Unclear();
        if(!Has(legal.Text[(renewal.Index+renewal.Length)..],@"\A[.!,; ]*\z")||
            transition.Success&&!Has(ad.Text[(transition.Index+transition.Length)..],@"\A[.!,; ]*\z"))
            return Unclear();
        if(named.Success&&transition.Success&&transition.Index!=named.Groups["amount"].Index)return Unclear();
        // Keep both pieces of evidence with the plan label, including when
        // the name only appears in a section heading.
        string Quote(SourceLine line)=>line.Heading==null?line.Text:line.Heading+" · "+line.Text;
        if(Quote(ad).Length>165||Quote(legal).Length>165)return Unclear();
        return result with {Public=result.Public! with {
            Evidence=Snippet(Quote(ad),Match.Empty),RenewalEvidence=Snippet(Quote(legal),Match.Empty)
        }};
    }
}
