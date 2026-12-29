using System.Globalization;
using Trasto.Decisions;
using Trasto.Engine;
using Trasto.Local;
using Xunit;

namespace Trasto.Pet.Tests;

[CollectionDefinition("Desktop copy",DisableParallelization=true)]
public sealed class DesktopCopyCollection { }

[Collection("Desktop copy")]
public sealed class LanguageTests : IDisposable
{
    public LanguageTests() => Ui.Spanish=false;
    public void Dispose() => Ui.Spanish=false;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PublicExamplesStayQualifiedAndFitThePet(bool spanish)
    {
        Ui.Spanish=spanish;
        using var bitmap=new Bitmap(300,100);
        using var g=Graphics.FromImage(bitmap);
        using var title=new Font("Segoe UI",17.5f,FontStyle.Bold,GraphicsUnit.Pixel);
        using var body=new Font("Segoe UI",16f,FontStyle.Regular,GraphicsUnit.Pixel);
        Trasto.Lens.Quote[] examples=[
            new(0,1199,3,false,"solo","demo.org","pricing","/terms","trial"),
            new(0,1499,1,false,"duo","demo.org","pricing","/terms","trial"),
            new(499,999,1,false,"away","orbtile.com","pricing","/terms","away"),
            new(500,2000,1,false,"monthly","demo.org","pricing","/terms","verified"),
            new(0,99999999,12,false,"monthly","demo.org","pricing","/terms","trial")];
        foreach(var q in examples)
        {
            var c=Offers.Caption(q);
            Assert.Contains(spanish?"puede variar":"may differ",c.Last);
            Assert.Contains(spanish?"Tu oferta":"Your offer",Offers.Breakdown(q));
            Assert.True(g.MeasureString(c.First,title).Width<=258,c.First);
            Assert.True(g.MeasureString(c.Last,body).Width<=259,c.Last);
            if(q.Plan=="monthly")Assert.DoesNotContain("€",c.First);
            else Assert.Contains(Ui.Money(q.Renewal),c.First);
        }
    }

    [Fact]
    public void OlderPreferencesStartInEnglishWithoutLosingPositionOrAlertChoices()
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
        try
        {
            Assert.False(PetPlace.Read(path).Spanish);
            File.WriteAllText(path,"""{"X":170,"Y":230,"AlwaysAbove":false,"Fixed":true,"PinIndex":3,"Alerts":false}""");
            var before=PetPlace.Read(path);
            Assert.Equal(new PetPlace(170,230,AlwaysAbove:false,Fixed:true,PinIndex:3,Alerts:false),before);
            var after=before with { Spanish=true };
            Assert.True(after.Save(path));
            Assert.Equal(after,PetPlace.Read(path));
            Assert.True(before.Save(path));
            Assert.Equal(before,PetPlace.Read(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RebuildBothReplaysWhenTheLanguageChanges()
    {
        var box=DeskTour.Cues;
        var puzzle=DeskTour.SwitchCues;
        Assert.Contains("€225",DeskTour.At(20900,true).Card.Last);
        Assert.Contains("€60",DeskTour.At(24800,false).Card.Last);
        Assert.Contains("cookie",string.Join(" ",box.Select(c=>c.Card.First+" "+c.Card.Last)));
        Assert.Contains("2 of 3",puzzle[0].Card.First);
        Assert.Equal("A different test failed.",DeskTour.At(6000,false,true).Card.First);
        Assert.Same(box,DeskTour.Cues);
        Ui.Spanish=true;
        Assert.Contains("225 €",DeskTour.At(20900,false).Card.Last);
        Assert.Contains("otra prueba",DeskTour.At(6000,true,true).Card.First);
        Assert.Equal(box.Select(c=>(c.Until,c.Pose)),DeskTour.Cues.Select(c=>(c.Until,c.Pose)));
        Ui.Spanish=false;
        Assert.Equal(box,DeskTour.Cues);
        Assert.Equal(puzzle,DeskTour.SwitchCues);
    }

    [Fact]
    public void EnglishReceiptsUseExactCentsEvenOnASpanishMachine()
    {
        var saved=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("es-ES");
            Assert.Equal("€0",Ui.Money(0));
            Assert.Equal("€0.01",Ui.Money(1));
            Assert.Equal("€5.10",Ui.Money(510));
            string time=Wire.Stamp(DateTimeOffset.UtcNow);
            var deal=new DeskRecord(1,"box","checkout",time,null,new(time,499,2099,"p-"+Guid.NewGuid().ToString("N"),false),false);
            var card=DeskText.Note(deal);
            Assert.Equal("€4.99 now, then €20.99/mo.",card.First);
            Assert.Equal("One year costs €235.88.",card.Last);
            Ui.Spanish=true;
            Assert.Contains("20,99 €",DeskText.Note(deal).First);
            Ui.Spanish=false;
            Assert.Equal(card,DeskText.Note(deal));
            Assert.DoesNotContain("€",DeskText.Note(deal,true).ToString());
        }
        finally { CultureInfo.CurrentCulture=saved; }
    }

    [Fact]
    public void LabelsAreTranslatedButAnActualThreadNamedLikeAMenuRemainsVerbatim()
    {
        var now=DateTimeOffset.UtcNow;
        var high=new Note(Agent.Codex,Guid.NewGuid(),now.AddMinutes(-2),Activity.Finished,Hint.Decision);
        var other=high with { Agent=Agent.Claude,Session=Guid.NewGuid(),Hint=Hint.Tests,At=now };
        var signal=new AgentSignal(high.Agent,high.State,high.At,high.Session,Group:"Proyecto Álamo");
        var name=new SessionLabel("Mi guardia","Proyecto Álamo");
        var rows=Digest.Build([other,high],[],now);
        var card=GuardText.Focus(rows,signal,name,true,false);
        Assert.Contains("2 THREADS",card.Title);
        Assert.Equal("Mi guardia",card.First);
        Assert.Equal("May need a decision.",card.Last);
        Assert.Contains("Reports passing tests",GuardText.Detail(rows[1]));
        Assert.False(card.Link);
        var redacted=GuardText.Focus(rows,signal,name,true,true);
        Assert.DoesNotContain("Mi guardia",redacted.ToString());
        Assert.DoesNotContain("ÁLAMO",redacted.ToString());
        Assert.Contains("1 unconfirmed Codex thread",GuardText.Heading(rows,x=>x==high).Last);
        Assert.Equal($"codex://threads/{high.Session:D}",Story.OpenTarget(signal,GuardText.Focus([rows[0]],signal,name,true,false),false));
        Ui.Spanish=true;
        Assert.Equal("Mi guardia",GuardText.Focus(rows,signal,name,true,false).First);
        Assert.Equal(high.Description,Ui.Summary(high));
    }

    [Fact]
    public void ReadAndWatchStateAreIndependentOfDisplayLanguage()
    {
        var now=DateTimeOffset.UtcNow;
        var pair=TrxExample.Compare(now);
        var notice=new FollowReading(ReportStatus.Valid,new(pair.Retry,pair,2,1,true),now.AddMinutes(40));
        var pending=notice.Waiting(now);
        Assert.True(pending);
        Assert.Equal("Watch · Unread",FollowText.Title(notice,false));
        Assert.Equal("A different test failed.",FollowText.Note(notice,false).First);
        Assert.DoesNotContain("2 of 3",FollowText.Note(notice,true).Last);
        Assert.Equal("Latest report · No file",Companion.ReportCaption(new(ReportStatus.Missing,null),true));
        Ui.Spanish=true;
        Assert.Contains("Pendiente",FollowText.Title(notice,false));
        Assert.Equal(pending,notice.Waiting(now));
        Ui.Spanish=false;
        Assert.Equal("Watch · Unread",FollowText.Title(notice,false));
        Assert.Equal(pending,notice.Waiting(now));
    }
}
