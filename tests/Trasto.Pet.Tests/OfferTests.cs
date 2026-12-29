using AngleSharp.Html.Parser;
using System.Text;
using Trasto.Lens;
using Trasto.Pet;
using Xunit;

public class OfferTests
{
    static readonly PublicIntent Site=PublicIntent.Create("demo.org","pricing");
    static Finding Read(string ad,string? terms=null)
    {
        var parser=new HtmlParser();
        return PublicResearch.Analyze(parser.ParseDocument($"<p>{ad}</p>"),
            terms==null?null:parser.ParseDocument($"<p>{terms}</p>"),terms==null?null:"/terms");
    }

    [Theory]
    [InlineData("One-time setup fee of €40.","extra")]
    [InlineData("Hay una cuota de alta de 10 €.","extra")]
    [InlineData("An early termination fee applies.","cancel")]
    [InlineData("Penalización por cancelación anticipada.","cancel")]
    [InlineData("Requires an annual commitment.","commit")]
    [InlineData("Permanencia de 12 meses.","commit")]
    [InlineData("Annual billing available","annual")]
    [InlineData("£10 per user per month","seat")]
    [InlineData("Renewal amount appears at checkout.","checkout")]
    public void AdvisoryNeverInventsAnAmount(string message,string key)
    {
        var result=Read(message);
        Assert.Equal(key,result.Advisory);
        Assert.Equal(message,result.Public?.Evidence);
        var q=LensPipe.Parse(result.DetailForPet(Site,true));
        Assert.Null(q.Year);
        Assert.Equal(key,q.Topic);
        Assert.True(Offers.Caption(q).Link);
        Assert.True(Story.At(Offers.Animation(q),1500,false).Alpha==1);
    }

    [Theory]
    [InlineData("No cancellation fee.")]
    [InlineData("Sin compromiso anual.")]
    [InlineData("Zero extra fees!")]
    [InlineData("2,000 prompts / member / month")]
    [InlineData("Optional service fees apply for porting fax numbers.")]
    [InlineData("<s>Early termination fee.</s>")]
    [InlineData("Are there any extra fees?")]
    public void SkipUnrelatedCharges(string message)=>Assert.Null(Read(message).Advisory);

    [Fact]
    public void PriceAndSource()
    {
        var ad="Starter. €0 for 3 months, then €11.99/month.";
        var finding=Read(ad+"</p><div><h3>Starter</h3><p>€0 for 3 months</p><p>Then €11.99/month</p></div><p>",
            "When your free trial ends your paid subscription starts automatically unless you cancel before the end.");
        Assert.Equal("trial",finding.Public?.Reason);
        Assert.Equal("monthly",finding.Public?.Plan);
        var bytes=finding.DetailForPet(Site,false);
        var q=LensPipe.Parse(bytes);
        Assert.Equal(10791L,q.Year);
        Assert.True(q.Details);
        Assert.Equal(22500L,new Quote(500,2000,1,false,"monthly").Year);
        foreach(var bad in new[]{Encoding.UTF8.GetString(bytes).Replace("demo.org","localhost"),
            Encoding.UTF8.GetString(bytes).Replace("/terms","//outside.com"),
            Encoding.UTF8.GetString(bytes).Replace("pricing","checkout?private"),
            Encoding.UTF8.GetString(bytes).Replace("trial","arbitrary")})
            Assert.Throws<InvalidDataException>(()=>LensPipe.Parse(Encoding.UTF8.GetBytes(bad)));
        var penalty=Read("Pay monthly.","An early cancellation fee applies.");
        Assert.True(penalty.Public?.FromTerms);
        Assert.Equal("cancel",penalty.Advisory);
    }

    [Fact]
    public void RenewalsAreOptInAndLocal()
    {
        string path=Path.Combine(AppContext.BaseDirectory,Guid.NewGuid().ToString("N")+".test.json");
        try
        {
            var book=new RenewalBook(path);
            book.Load();
            Assert.False(File.Exists(path));
            var item=new Renewal("demo.org",new DateTime(2028,3,1));
            Assert.Equal(new DateTime(2028,2,29,9,0,0),item.Due);
            Assert.False(book.Save(item with {Host="localhost"}));
            Assert.True(book.Save(item));Assert.True(book.Save(item));
            var another=new RenewalBook(path);another.Load();
            Assert.Equal(item,Assert.Single(another.Items));
            Assert.True(another.Save(item,true));
            Assert.Empty(another.Items);
            File.WriteAllText(path,"invalid");
            var broken=new RenewalBook(path);broken.Load();
            Assert.True(broken.Unavailable);
            Assert.False(broken.Save(item));
            Assert.Equal("invalid",File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void NewAnimationsSleepAndRespectReducedMotion()
    {
        foreach(var scene in new[]{Scene.Dig,Scene.Pounce,Scene.Nudge,Scene.Sniff})
        {
            Assert.Equal(Story.Sleep,Story.At(scene,11000,false));
            Assert.Equal(Story.Sleep,Story.At(scene,11000,true));
            Assert.Equal(Story.At(scene,0,true).Pose,Story.At(scene,9200,true).Pose);
            Assert.Equal(0,Story.At(scene,0,true).Y);
        }
    }
}
