using AngleSharp.Html.Parser;
using System.Net;
using Trasto.Lens;
using Xunit;

public class BillingLanguageTests
{
    [Theory]
    [InlineData("<p>Per month with annual subscription discount (<span>$240</span> billed up front). $24 if billed monthly.</p>","annual")]
    [InlineData("<p>Our yearly plan is paid upfront.</p>","annual")]
    [InlineData("<p>Is your yearly plan paid upfront?</p>",null)]
    [InlineData("<div hidden>Per seat per month if billed annually.</div>",null)]
    [InlineData("<p>No annual subscription is billed up front.</p>",null)]
    [InlineData("<p>We also offer an annual subscription.</p>",null)]
    [InlineData("<p>Annual plan charges are not billed up front.</p>",null)]
    public void AnnualChoice(string markup,string? expected)
    {
        var result=PublicResearch.Analyze(new HtmlParser().ParseDocument(markup),null,null);
        Assert.Equal(expected,result.Advisory);
        Assert.Equal(0,result.Renewal);
    }

    sealed class Route(string location):HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
        {
            Calls++;
            if(Calls==1 || location=="/pricing/" && Calls==2)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)
                    {Headers={Location=new Uri(location,UriKind.RelativeOrAbsolute)}});
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {Content=new StringContent("<p>Sample</p>",System.Text.Encoding.UTF8,"text/html")});
        }
    }

    [Theory]
    [InlineData("https://store.example/pricing/",true,2)]
    [InlineData("/pricing/",false,2)]
    [InlineData("/pricing/?id=123",false,1)]
    [InlineData("/checkout",false,1)]
    [InlineData("https://else.example/pricing/",false,1)]
    public async Task OnlyOneSlashChange(string location,bool ok,int count)
    {
        var route=new Route(location);
        using var http=new HttpClient(route);
        int used=0;
        Task<string> Get()=>Orbtile.Get(http,"https://store.example/pricing",default,onSlash:()=>used++);
        if(ok)Assert.Equal("<p>Sample</p>",await Get());
        else await Assert.ThrowsAsync<InvalidDataException>(Get);
        Assert.Equal(count,route.Calls);
        Assert.Equal(count-1,used);
    }
}
