using AngleSharp.Html.Parser;
using Trasto.Lens;
using Xunit;

public class OfferBindingTests
{
    static Finding Match(string ad, string terms)
    {
        var parser=new HtmlParser();
        return PublicResearch.Analyze(parser.ParseDocument(ad),parser.ParseDocument(terms),"/terms");
    }

    [Theory]
    [InlineData("<h2>Mini</h2><p>€2 for the first month</p>","<h2>Mini Plus</h2><p>Renews automatically at €9/month.</p>")]
    [InlineData("<h2>Mini</h2><p>€2 for the first month</p>","<p>Renews automatically at €9/month.</p>")]
    [InlineData("<p>Mini costs €2 for the first month.</p>","<p>Mini renews automatically at €9/month for Pro.</p>")]
    [InlineData("<p>Mini costs €2 for the first month.</p>","<p>Mini renews automatically at €9/month.</p><p>Family renews automatically at €9/month.</p>")]
    [InlineData("<p>Mini costs €2 for the first month.</p>","<h2>Family</h2><p>Mini renews automatically at €9/month.</p>")]
    [InlineData("<h2>Mini</h2><p>€2 for the first month</p><h2>Pro</h2><p>€2 for the first month</p>","<p>Mini renews automatically at €9/month.</p>")]
    [InlineData("<p>Mini costs €2 for the first month.</p>","<p>Mini renews automatically at €9/year.</p>")]
    [InlineData("<p>Mini costs €2 for the first month.</p>","<p>Mini renews automatically at $9/month.</p>")]
    [InlineData("<p>€2 for the first month, then €9/month.</p>","<p>Renews automatically at €19/month.</p>")]
    [InlineData("<p>Mini: Pro €2 for the first month, then €9/month.</p>","<p>Mini renews automatically at €9/month.</p>")]
    [InlineData("<p>Mini costs €2 for the first month.</p>","<p>Mini renews automatically at €9/month.</p><p>Available for new subscribers only.</p>")]
    public void InconclusiveFindingsNeverExportAmounts(string ad,string terms)
    {
        var finding=Match(ad,terms);
        Assert.NotEqual("verified",finding.Public!.Reason);
        Assert.Null(finding.Advisory);
        Assert.Null(finding.Public.RenewalEvidence);
        Assert.Equal((0,0,0),(finding.First,finding.Renewal,finding.Public.Months));
    }

    [Fact]
    public void SourceExcerptsStayInChrome()
    {
        var finding=Match("<h2>Mini</h2><p>€2 for the first month</p>","<p>Mini renews automatically at €9/month.</p>");
        Assert.Equal("verified",finding.Public!.Reason);
        Assert.Contains("Mini",finding.Public.Evidence);
        Assert.Contains("Mini",finding.Public.RenewalEvidence);
        var bytes=finding.DetailForPet(PublicIntent.Create("demo.org","pricing"),false);
        Assert.DoesNotContain("Mini",System.Text.Encoding.UTF8.GetString(bytes));
        Assert.Equal(10100,LensPipe.Parse(bytes).Year);
    }

    [Theory]
    [InlineData("es-mx/precios","/es-es/terms",false)]
    [InlineData("es/precios","/en/terms",false)]
    [InlineData("pricing","/es/terms",false)]
    [InlineData("es/precios","/es/terms",true)]
    [InlineData("es/precios","/terms",true)]
    public void NoCrossLocaleTerms(string route,string link,bool allowed)
    {
        var page=new HtmlParser().ParseDocument($"<a href='{link}'>Terms</a>");
        Assert.Equal(allowed?link:null,PublicResearch.TermsPath(PublicIntent.Create("demo.org",route),page));
    }

    [Theory]
    [InlineData("<span>USD</span><span>per user / month</span>","seat")]
    [InlineData("No <span>annual billing</span> is offered.",null)]
    [InlineData("Annual billing <strong>isn’t</strong> available.",null)]
    [InlineData("Renewal price is not available at checkout.",null)]
    [InlineData("Cancellation fee: € 0.50.","cancel")]
    [InlineData("Cancellation fee: 0,00 €.",null)]
    [InlineData("No cancellation fee, but an annual commitment is required.","commit")]
    [InlineData("No cancellation fee. Pro has an activation fee of €5.","extra")]
    [InlineData("No hay cuota de alta. IVA no incluido.","extra")]
    [InlineData("Your subscription <em style='visibility:hidden'>requires an annual commitment</em> expires.",null)]
    public void LocalContext(string line,string? expected)
    {
        Assert.Equal(expected,Match($"<p>{line}</p>","").Advisory);
    }
}
