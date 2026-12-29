using System.Text.Json;
using System.Text.RegularExpressions;

namespace Trasto.Lens;

// Only a canonical public route, never an arbitrary URL or a page body.
internal sealed record PublicIntent(string Domain,string Route,bool Brief=false,bool Detail=false)
{
    internal string Origin=>"https://"+Domain;
    internal string Address=>Origin+"/"+Route;
    internal static PublicIntent? Read(byte[] data)
    {
        using var doc=JsonDocument.Parse(data,new JsonDocumentOptions { MaxDepth=1 });
        var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("route",out var path))return null;
        bool brief=root.TryGetProperty("brief",out var opt);
        bool detail=root.TryGetProperty("detail",out var flag);
        if(detail&&(!brief||flag.ValueKind!=JsonValueKind.True))throw new InvalidDataException();
        if(brief&&opt.ValueKind!=JsonValueKind.True)throw new InvalidDataException();
        if(root.EnumerateObject().Count()!=(detail?5:brief?4:3)||!root.TryGetProperty("domain",out var host)||
            !root.TryGetProperty("intent",out var type)||type.GetString()!="pricing")
            throw new InvalidDataException();
        return Create(host.GetString()??"",path.GetString()??"") with {Brief=brief,Detail=detail};
    }

    internal static PublicIntent Create(string name,string route)
    {
        var bare=name.StartsWith("www.",StringComparison.Ordinal)?name[4..]:name;
        if(name.Length>100||route.Length>48||name.Contains("xn--",StringComparison.Ordinal)||
           !Regex.IsMatch(bare,@"\A[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.(?:[a-z]{2,24}|co\.uk|com\.au|com\.es)\z")||
           Regex.IsMatch(bare,@"(?:^|\.)((?:local|localhost|test|invalid|example|internal|onion|home|lan|corp|arpa|alt|private|intranet|linklocal|localdomain))\z")||
           Regex.IsMatch(bare,@"\A(?:app|admin|accounts?|mail|checkout|pay|secure|billing|dashboard|private|portal|auth|login|bank|banking)\.")||
           !Regex.IsMatch(route,@"\A(?:(?:en|es)(?:-(?:us|gb|es|mx))?/)?(?:pricing|plans|premium|precios|tarifas|offers|subscriptions|suscripciones|ofertas)/?\z"))
            throw new InvalidDataException();
        return new(name,route);
    }
    internal static bool ValidTerms(string path)=>path.Length<=90&&Regex.IsMatch(path,@"\A/(?:(?:es|en)(?:-(?:es|gb|mx|us))?/)?(?:legal/)?(?:terms|renewal-terms|terms/renewal|subscription-terms|paid-subscription-terms|terms-of-service|terms-of-use|terms-and-conditions|billing-terms|cancellation-policy|refund-policy|condiciones-generales|terminos-y-condiciones|condiciones|condiciones-de-renovacion|condiciones/renovacion)(?:\.html|/)?\z");
}
