using AngleSharp.Html.Parser;
using System.Net;
using System.Text;
using System.Text.Json;
using Trasto.Lens;
using Xunit;

public class PublicPricingTests
{
    static Finding Read(string ad,string? clause=null)
    {
        var parser=new HtmlParser();
        return PublicResearch.Analyze(parser.ParseDocument("<main><p>"+ad+"</p></main>"),
            clause==null?null:parser.ParseDocument("<p>"+clause+"</p>"),clause==null?null:"/terms");
    }

    [Theory]
    [InlineData("€5 for the first month","Renews automatically at €20/month.",500,1,2000)]
    [InlineData("0 € por 3 meses. Luego, 11,99 € al mes.","Se renueva automáticamente por 11,99 €/mes.",0,3,1199)]
    [InlineData("€2/month for 3 months, then €10/month.","It automatically renews at €10/month.",200,3,1000)]
    public void TwoSources(string ad,string clause,int first,int months,int renewal)
    {
        var result=Read(ad,clause);
        Assert.Equal("verified",result.Public?.Reason);
        var quote=LensPipe.Parse(result.ForPet());
        Assert.Equal(new Quote(first,renewal,months,false,"monthly"),quote);
    }

    [Theory]
    [InlineData("€5 for the first month, then €20/month.",null,"advertised")]
    [InlineData("€5 for the first month, then €20/month.","Renews automatically at €25/month.","multiple")]
    [InlineData("€5 for 3 months, then €20/month.","Renews automatically at €20/month.","ambiguous")]
    [InlineData("€5 for the first month","Renews automatically at €20/month. Annual commitment.","ambiguous")]
    [InlineData("€5 for the first month","Renews automatically at €20/month. For new subscribers only.","restricted")]
    [InlineData("€5 for the first month","Renews automatically at €20/month. Other plan €90.","multiple")]
    [InlineData("€5 for the first month","Renews automatically at €20/month. Renews automatically at €22/month.","multiple")]
    [InlineData("€20 for the first month, then €20/month.",null,"flat")]
    [InlineData("Billed annually",null,"annual")]
    [InlineData("Renewal price shown at checkout.",null,"checkout")]
    [InlineData("Price per seat",null,"seat")]
    [InlineData("<s>€5 for the first month, then €20/month.</s>",null,"unknown")]
    [InlineData("€5 for the first month","<script>Renews automatically at €20/month.</script>","unknown")]
    public void NoDesktop(string ad,string? terms,string reason)=>Assert.Equal(reason,Read(ad,terms).Public?.Reason);

    [Theory]
    [InlineData("127.0.0.1","pricing")]
    [InlineData("app.merchant.com","plans")]
    [InlineData("localhost","plans")]
    [InlineData("merchant.internal","pricing")]
    [InlineData("account.merchant.com","pricing")]
    [InlineData("demo.com","pricing?query=private")]
    [InlineData("demo.com","checkout")]
    [InlineData("demo.com","plans/../login")]
    public void InvalidSignal(string host,string route)=>Assert.Throws<InvalidDataException>(()=>PublicIntent.Create(host,route));

    [Fact]
    public void NoPrivateDestinationOrSecrets()
    {
        foreach(string value in new[]{"127.0.0.1","169.254.1.1","10.0.0.1","100.65.0.1","172.16.0.1","::1","fc00::1","192.0.2.1","224.1.1.1","0.0.0.0","198.18.1.1"})
            Assert.False(PublicResearch.PublicV4(IPAddress.Parse(value)));
        // Cover both edges of the private /16 and a host in each subnet.
        foreach (byte subnet in Enumerable.Range(0,256).Select(i=>(byte)i))
            Assert.False(PublicResearch.PublicV4(new IPAddress(new byte[]{192,168,subnet,1})));
        Assert.False(PublicResearch.PublicV4(new IPAddress(new byte[]{192,168,0,0})));
        Assert.False(PublicResearch.PublicV4(new IPAddress(new byte[]{192,168,255,255})));
        Assert.True(PublicResearch.PublicV4(IPAddress.Parse("8.8.8.8")));
        var signal=new { domain="demo.com",route="es/precios/",intent="pricing" };
        Assert.Equal("https://demo.com/es/precios/",PublicIntent.Read(JsonSerializer.SerializeToUtf8Bytes(signal))?.Address);
        Assert.Throws<InvalidDataException>(()=>PublicIntent.Read("""{"domain":"demo.com","intent":"pricing","route":"plans","token":"x"}"""u8.ToArray()));
        var parser=new HtmlParser();
        var request=PublicIntent.Create("demo.com","pricing");
        foreach(string raw in new[]{"//demo.com/terms","https://other.com/terms","https://demo.com.evil.net/terms","/terms?session=x","/logout","/terms/../private"})
            Assert.Null(PublicResearch.TermsPath(request,parser.ParseDocument($"<a href='{raw}'>Terms</a>")));
        Assert.Equal("/es/legal/paid-subscription-terms/",PublicResearch.TermsPath(PublicIntent.Create("demo.com","es/precios"),
            parser.ParseDocument("<base href='https://other.com'><a href='/es/legal/paid-subscription-terms/'>Consulta las condiciones</a>")));
    }
}
