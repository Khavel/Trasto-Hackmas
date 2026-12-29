using AngleSharp.Html.Parser;
using Trasto.Lens;
using Trasto.Pet;
using Xunit;

public class TrialResearchTests
{
    const string Promo="Premium Individual. €0 for 2 months, then €14/month. New subscribers only.";
    const string Panel="<div><h3>Individual</h3><p>€0 for 2 months</p><p>Then €14/month</p></div>";
    const string Terms="When your free trial ends your paid subscription starts automatically unless you cancel before the end.";
    static Finding Research(string intro=Promo,string card=Panel,string? terms=Terms)
    {
        var parser=new HtmlParser();
        return PublicResearch.Analyze(parser.ParseDocument($"<p>{intro}</p>{card}<p>Family €18/month</p>"),
            terms==null?null:parser.ParseDocument($"<p>{terms}</p>"),terms==null?null:"/terms");
    }

    [Fact]
    public void CrossChecksPlanAndDisplaysOnlyNamedOffer()
    {
        var result=Research();
        Assert.Equal("trial",result.Public?.Reason);
        Assert.True(result.Public?.NewOnly);
        var quote=LensPipe.Parse(result.ForPet());
        Assert.Equal(new Quote(0,1400,2,false,"solo"),quote);
        Assert.Contains("Individual",Companion.LensCard(quote).Title);
        Assert.True(PublicIntent.Read("""{"domain":"example.org","route":"plans","intent":"pricing","brief":true}"""u8.ToArray())?.Brief);
        Assert.Throws<InvalidDataException>(()=>PublicIntent.Read("""{"domain":"example.org","route":"plans","intent":"pricing","brief":"yes"}"""u8.ToArray()));
    }

    // Explicit, local opt-in. The normal suite never sends a real notification.
    // The test uses the project API, independently of Chrome and its logs.
    [Fact]
    public async Task SpotifyDesktopPreviewWhenRequested()
    {
        if(Environment.GetEnvironmentVariable("TRASTO_LIVE_SPOTIFY_PREVIEW")!="send-once")return;
        using var stop=new CancellationTokenSource(12000);
        var report=await PublicResearch.Run(PublicIntent.Create("www.spotify.com","es/premium/"),stop.Token);
        Assert.Equal("trial",report.Public?.Reason);
        var quote=LensPipe.Parse(report.ForPet());
        var card=Companion.LensCard(quote);
        string receipt=await LensPipe.Send(LensPipe.Name,report.ForPet(),stop.Token);
        Console.WriteLine($"Spotify public preview | {card.Title} | {card.First} | {receipt}");
        Assert.Equal("shown",receipt);
    }

    [Fact]
    public void SpanishDuo()
    {
        var result=Research("Premium Duo. 0 € por 1 mes. Luego, 15,99 € al mes.",
          "<div><h3>Duo</h3><p>0 € durante 1 mes</p><p>Después, 15,99 €/mes</p></div>",
          "Al terminar la prueba, la suscripción de pago se cobrará automáticamente salvo que canceles antes.");
        Assert.Equal("trial",result.Public?.Reason);
        Assert.Equal(new Quote(0,1599,1,false,"duo"),LensPipe.Parse(result.ForPet()));
    }

    [Fact]
    public void NoGuessOnInsufficientOrConflictingEvidence()
    {
        foreach(var result in new[]{
            Research(intro:Promo+"</p><p>Premium Individual €19/month"),
            Research(terms:Terms+" Standard renewal €27/month."),
            Research(terms:null),Research(terms:"Your trial expires."),
            Research(terms:"Premium Duo. "+Terms),
            Research(terms:Terms+" No automatic renewal."),
            Research(terms:"If you cancel your trial you automatically switch to a free account after your paid plan ends."),
            Research(terms:Terms+" Renews automatically at €17/month."),
            Research(terms:"<s>"+Terms+"</s>"),
            Research(card:Panel.Replace("Individual","Duo")),
            Research(card:Panel.Replace("€14","€24")),
            Research(card:Panel.Replace("2 months","3 months")),
            Research(card:"<aside hidden>"+Panel+"</aside>"),
            Research(card:"<div style='display:none'>"+Panel+"</div>"),
            Research(intro:Promo.Replace("Premium Individual","Premium Duo")),
            Research(intro:Promo.Replace("€0","€5/month")),
            Research(intro:Promo+"</p><p>"+Promo.Replace("Individual","Duo"),card:Panel+Panel.Replace("Individual","Duo"))
        })Assert.Equal("multiple",result.Public?.Reason);
    }

    [Theory]
    [InlineData("When the trial ends, we charge your subscription automatically unless you cancel it first.",true)]
    [InlineData("Si cancelas la prueba la cuenta pasa automáticamente al servicio gratuito.",false)]
    [InlineData("Al finalizar la prueba se cargará automáticamente el precio mensual del servicio de pago salvo cancelación previa.",true)]
    [InlineData("Once you cancel your trial you automatically return to a free account after your paid plan ends.",false)]
    [InlineData("Buy a yearly membership now!",false)]
    public void ClassifierAbstainsWhenUncertain(string clause,bool expected)=>
        Assert.Equal(expected,TrialClassifier.Margin(clause)>=0.075);
}
