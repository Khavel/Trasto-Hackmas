using System.Globalization;
using Trasto.Engine;
using Trasto.Local;
using Trasto.Decisions;
using Xunit;

namespace Trasto.Pet.Tests;

// No windows, user profiles, hook files, accounts or real inboxes are needed.
[Collection("Desktop copy")]
public sealed class DesktopTests : IDisposable
{
    public DesktopTests() => Ui.Spanish=true;

    readonly string folder = Directory.CreateTempSubdirectory("trasto-desk-test-").FullName;

    [Fact]
    public void ReturnShowsTheMostUrgentThreadAndOnlyLinksOneKnownTitle()
    {
        var now=DateTimeOffset.UtcNow;
        var first=new Note(Agent.Codex,Guid.NewGuid(),now.AddMinutes(-38),Activity.Finished,Hint.Decision);
        var second=first with { Session=Guid.NewGuid(),Agent=Agent.Claude,At=now,Hint=Hint.Tests };
        var signal=new AgentSignal(first.Agent,first.State,first.At,first.Session,Group:"Workspace");
        var label=new SessionLabel("Private work","Private group");
        var rows=Digest.Build([second,first],[],now);
        Assert.Equal(first,rows[0].Last);
        var multiple=GuardText.Focus(rows,signal,label,true,false);
        Assert.Contains("2 HILOS",multiple.Title);
        Assert.Contains("PRIVATE GROUP",multiple.Title);
        Assert.Equal(label.Title,multiple.First);
        Assert.Contains("decisión",multiple.Last);
        Assert.False(multiple.Link);
        var one=GuardText.Focus([rows[0]],signal,label,true,false);
        Assert.True(one.Link);
        Assert.Equal(label.Title,one.First);
        Assert.Contains("PRIVATE GROUP",one.Title);
        Assert.Equal($"codex://threads/{first.Session:D}",Story.OpenTarget(signal,one,false));
        foreach (var fallback in new[]{
            GuardText.Focus(rows,signal,label,true,true),
            GuardText.Focus([rows[0]],signal,null,true,false),
            GuardText.Focus([rows[0]],signal with {At=now},label,false,false),
            GuardText.Focus([rows[0]],signal with {Session=Guid.NewGuid()},label,false,false),
            GuardText.Focus([rows[0]],signal with {Agent=Agent.Claude},label,false,false)
        })
        {
            Assert.False(fallback.Link);
            Assert.DoesNotContain("private",fallback.ToString().ToLowerInvariant());
        }
        var claude=new AgentSignal(second.Agent,second.State,second.At,second.Session,"Claude task","Trasto");
        var alone=GuardText.Focus([rows[1]],claude,null,true,false);
        Assert.Equal("Claude task",alone.First);
        Assert.False(alone.Link);
    }

    [Fact]
    public void SilentCleanupHasNoSpeechOrActiveFramesAfterOneSecondAndRespectsReducedMotion()
    {
        int now=0;
        var poses=new HashSet<int>();
        while (now<=1060)
        {
            Assert.Equal(Story.Sleep,Story.At(Scene.Tidy,now,true));
            var frame=Story.At(Scene.Tidy,now,false);
            Assert.Equal(0,frame.Alpha);
            if (frame.Delay==0) break;
            Assert.InRange(frame.Delay,1,420);
            poses.Add(frame.Pose);
            now+=frame.Delay;
        }
        Assert.Equal(1060,now);
        Assert.Equal([1,3,4],poses.Order());
        Assert.Equal(Story.Sleep,Story.At(Scene.Tidy,now,false));
    }

    [Fact]
    public void SilentCleanupNeedsAnActualSupersedingReportOrPrice()
    {
        var now=DateTimeOffset.UtcNow;
        var earlier=now.AddMinutes(-14);
        var later=now.AddMinutes(-3);
        var shown=new TrxCounts(earlier,3,2);
        var latest=new TrxCounts(later,3,3);
        var read=new FollowReading(ReportStatus.Valid,new(latest,null,2,0,false),now.AddMinutes(40));
        Assert.True(FollowText.Resolved(shown,read,now));
        Assert.False(FollowText.Resolved(latest,read,now));
        Assert.False(FollowText.Resolved(shown with { Total=4 },read,now));
        Assert.False(FollowText.Resolved(shown with { Finished=now },read,now));
        Assert.False(FollowText.Resolved(shown,read,now.AddMinutes(50)));
        foreach(var status in Enum.GetValues<ReportStatus>().Where(x=>x!=ReportStatus.Valid))
            Assert.False(FollowText.Resolved(shown,read with { Status=status },now));

        var t=Wire.Stamp(earlier);
        var fixedAt=Wire.Stamp(later);
        var price=new DeskRecord(1,"box","checkout",t,null,new(t,500,2000,"p-"+Guid.NewGuid().ToString("N"),false),true);
        var fixedPrice=new DeskRecord(1,"box","checkout",fixedAt,null,new(fixedAt,500,500,null,false),true);
        Assert.True(Companion.Resolved(price,[fixedPrice],now));
        Assert.False(Companion.Resolved(price,[],now));
        Assert.False(Companion.Resolved(price,[price.MarkSeen()],now));
        Assert.False(Companion.Resolved(price,[fixedPrice with { Source="replay" }],now));
        Assert.False(Companion.Resolved(price,[fixedPrice with { ObservedUtc=t }],now));
        Assert.False(Companion.Resolved(price,[fixedPrice],now.AddDays(1)));
    }

    [Fact]
    public void TheOptionalHintIsAPrivateNonInteractiveCaption()
    {
        var sample=FollowText.Hint("FirstMonth",2);
        Assert.False(sample.Link);
        Assert.Equal("FirstMonth",sample.First);
        Assert.Contains("UNA DE",sample.Title);
        Assert.Contains("Sin argumentos",sample.Last);
        Assert.DoesNotContain("FirstMonth",FollowText.Hint(null,1).First);
    }

    [Fact]
    public void TheCurrentPetUnderstandsPositionsSavedByThePreviousVersion()
    {
        var path = Path.Combine(folder,"place.json");
        File.WriteAllText(path, """{"X":-419,"Y":75,"Left":true,"Fixed":true,"AlwaysAbove":false}""");
        var old = PetPlace.Read(path);
        Assert.Equal(new Point(-419,75), old.Centre);
        Assert.False(old.AlwaysAbove);
        Assert.True(old.Fixed);
        Assert.True(old.Alerts);
        Assert.Equal(1, old.SizeIndex);
        Assert.Equal(Pin.None, old.Badge);
        Assert.Equal(1f, old.Scale);
        Assert.Null(old.ReducedMotion);
        var prefs = old with { PinIndex=3, SizeIndex=0, ReducedMotion=true, Alerts=false };
        Assert.True(prefs.Save(path));
        var reloaded = PetPlace.Read(path);
        Assert.Equal(prefs,reloaded);
        Assert.Equal(.75f,reloaded.Scale);
        Assert.Equal(Pin.Spiral,reloaded.Badge);
        Assert.True(reloaded.ReducedMotion);
        Assert.False(reloaded.Alerts);
        Assert.DoesNotContain("Centre", File.ReadAllText(path));
    }

    [Fact]
    public void InvalidChoicesUseDefaultsButDoNotResetThePositionOrEnableAlerts()
    {
        var path=Path.Combine(folder,"place.json");
        File.WriteAllText(path,"""{"X":63,"Y":42,"Alerts":false,"SizeIndex":99,"PinIndex":-1}""");
        var place=PetPlace.Read(path);
        Assert.Equal(1,place.SizeIndex);
        Assert.False(place.Alerts);
        Assert.Equal(0,place.PinIndex);
        Assert.Equal(new Point(63,42),place.Centre);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheOfflineStoryEndsWithoutAnotherFrame(bool reduced)
    {
        int now=0;
        var cues=new List<string>();
        var poses=new HashSet<int>();
        while (now<32000)
        {
            var next=DeskTour.At(now,reduced);
            Assert.Equal(Story.At(Scene.Tour,now,reduced),next.Frame);
            if (next.Frame==Story.Sleep) break;
            Assert.InRange(next.Frame.Delay,1,7000);
            if (reduced) { Assert.Equal(0f,next.Frame.Spark); Assert.Equal(0f,next.Frame.Y); }
            poses.Add(next.Frame.Pose);
            cues.Add(next.Card.First+" "+next.Card.Last);
            now+=next.Frame.Delay;
        }
        Assert.Equal(30400,now);
        Assert.Equal(Story.Sleep,DeskTour.At(now,reduced).Frame);
        Assert.Contains(4,poses);
        Assert.Contains(6,poses);
        Assert.Contains(8,poses);
        Assert.Contains(cues,c=>c.Contains("17 de 18"));
        Assert.Contains(cues,c=>c.Contains("polvorón"));
        Assert.Contains(cues,c=>c.Contains("225 €"));
        Assert.Contains(cues,c=>c.Contains("60 €"));
        Assert.DoesNotContain(cues,c=>c.Contains("http") || c.Contains("notice-"));
    }

    [Fact]
    public void PriceDisplayUsesSpanishCentsAndTwelvePayments()
    {
        var time=Wire.Stamp(DateTimeOffset.UtcNow);
        var deal=new DeskRecord(1,"box","checkout",time,null,new(time,499,2099,"p-"+Guid.NewGuid().ToString("N"),false),false);
        var card=DeskText.Note(deal);
        Assert.Contains("BOX",card.Title);
        Assert.Contains("4,99 €",card.First);
        Assert.Contains("20,99 €",card.First);
        Assert.Equal("Un año sale por 235,88 €.",card.Last);
        var discreet=DeskText.Note(deal,true);
        Assert.DoesNotContain("€",discreet.First+discreet.Last);
        Assert.False(card.Link);
    }

    [Fact]
    public void PanelShowsOnlyTheLatestCounts()
    {
        var time=Wire.Stamp(DateTimeOffset.UtcNow);
        var earlier=Wire.Stamp(DateTimeOffset.UtcNow.AddMinutes(-42));
        var a=new Comparison(new("cart",10,8,2,earlier),new("cart",11,8,7,time));
        var b=new Comparison(new("docs",5,15,15,earlier),null);
        var proof=new DeskRecord(1,"replay","guard",time,new(1,[a,b],"g-"+Guid.NewGuid().ToString("N"),false),null,false);
        Assert.True(proof.Valid());
        var summary=DeskText.Note(proof);
        Assert.Contains("una prueba",summary.First);
        Assert.Contains("carrito",summary.Last);
        Assert.Contains("22/23",summary.Last);
        Assert.DoesNotContain("carrito",DeskText.Note(proof,true).Last);
    }

    static string Report(string target,DateTimeOffset time,bool passed)
    {
        var at=time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",CultureInfo.InvariantCulture);
        File.WriteAllText(target,$"""
          <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
            <Times start="{at}" finish="{at}" />
            <Results><UnitTestResult testName="PrivateName" testId="d0c0cafe-cc11-4024-8ffe-47ec00000000" outcome="{(passed ? "Passed":"Failed")}" /></Results>
            <ResultSummary outcome="{(passed ? "Passed":"Failed")}">
              <Counters total="1" executed="1" passed="{(passed?1:0)}" failed="{(passed?0:1)}"/>
            </ResultSummary>
          </TestRun>
          """);
        return target;
    }

    [Fact]
    public void ExplicitComparisonSortsSelectionAndDoesNotSaveAnything()
    {
        var now=DateTimeOffset.UtcNow;
        var late=Report(Path.Combine(folder,"late.trx"),now.AddMinutes(-10),true);
        var first=Report(Path.Combine(folder,"early.trx"),now.AddMinutes(-25),false);
        var verdict=Companion.CompareFiles([late,first]);
        Assert.Equal(Companion.CompareFiles([first,late]),verdict);
        Assert.True(verdict.Fine);
        Assert.Equal("Antes 0/1. Ahora 1/1.",verdict.Note.Last);
        Assert.DoesNotContain("PrivateName",verdict.Note.ToString());
        Assert.Equal(2,Directory.GetFiles(folder).Length);
        Assert.Throws<InvalidDataException>(()=>Companion.CompareFiles([late,late]));
        Assert.Throws<InvalidDataException>(()=>Companion.CompareFiles([late]));
        Report(late,now.AddDays(-2),true);
        Assert.Throws<InvalidDataException>(()=>Companion.CompareFiles([late,first]));
    }

    [Fact]
    public void SameCountExampleUsesTheSameComparisonAsTheFilePickerAndDesk()
    {
        var now=DateTimeOffset.UtcNow;
        var (a,b)=TrxExample.Make(now);
        var left=Path.Combine(folder,"left.trx");
        var right=Path.Combine(folder,"right.trx");
        File.WriteAllBytes(left,a);
        File.WriteAllBytes(right,b);
        var (card,fine)=Companion.CompareFiles([right,left]);
        Assert.False(fine);
        Assert.Equal("Ahora falla otra prueba.",card.First);
        Assert.Contains("2 de 3",card.Last);
        Assert.Equal(2,Directory.GetFiles(folder).Length);
        var time=Wire.Stamp(now);
        var lane=new Comparison(new("cart",10,3,2,Wire.Stamp(now.AddMinutes(-11))),new("cart",11,3,2,time,0));
        var entry=new DeskRecord(1,"replay","guard",time,new(1,[lane],"g-"+Guid.NewGuid().ToString("N"),false),null,false);
        Assert.True(entry.Valid());
        Assert.Equal(card.First,DeskText.Note(entry).First);
        Assert.Equal(card.Last,DeskText.Note(entry).Last);
        Assert.DoesNotContain("falla",DeskText.Note(entry,true).First);
        Assert.DoesNotContain("2 de 3",DeskText.Note(entry,true).Last);
        foreach (bool reduced in new[]{true,false})
        {
            var cue=DeskTour.At(6500,reduced,true);
            Assert.Equal(card.First,cue.Card.First);
            Assert.Equal(card.Last,cue.Card.Last);
            Assert.Equal(Story.At(Scene.Switch,6500,reduced),cue.Frame);
            Assert.Equal(Story.Sleep,DeskTour.At(11750,reduced,true).Frame);
        }
    }

    [Fact]
    public void MixedFailuresIncludeNewResolvedAndPersistentCounts()
    {
        var card=DeskText.Regression("LOCAL",8,new(1,2,3));
        Assert.Equal("3 fallos nuevos.",card.First);
        Assert.Equal("1 resuelto · 2 persisten",card.Last);
        var worse=DeskText.Regression("LOCAL",5,new(0,1,1));
        Assert.Equal("Un fallo nuevo.",worse.First);
        Assert.Equal("0 resueltos · 1 persiste",worse.Last);
    }

    [Fact]
    public void ExplicitComparisonRejectsOversizeOrUnrelatedFiles()
    {
        var now=DateTimeOffset.UtcNow;
        var path=Report(Path.Combine(folder,"sample.trx"),now.AddMinutes(-6),true);
        var second=Report(Path.Combine(folder,"later.trx"),now.AddMinutes(-1),false);
        var fake=Report(Path.Combine(folder,"other.xml"),now,true);
        Assert.Throws<InvalidDataException>(()=>Companion.CompareFiles([fake,path]));
        Assert.Throws<InvalidDataException>(()=>Companion.CompareFiles(["../local.trx",second]));
        Assert.Throws<InvalidDataException>(()=>Companion.CompareFiles(["//example.invalid/share/test.trx",second]));
        using(var large=File.OpenWrite(second)) large.SetLength(16*1024*1024+1);
        Assert.Throws<InvalidDataException>(()=>Companion.CompareFiles([path,second]));
    }

    [Fact]
    public void StableFramesDoNotNeedAClock()
    {
        foreach (var scene in Enum.GetValues<Scene>())
        foreach (bool reduced in new[]{true,false})
        {
            var last=Story.At(scene,int.MaxValue,reduced);
            Assert.Equal(0,last.Delay);
            if (scene!=Scene.Wake) Assert.Equal(Story.Sleep,last);
        }
        Assert.Equal(5,Story.At(Scene.AgentEvent,1000,true).Pose);
        Assert.Equal(6,Story.At(Scene.GoodNews,1000,false).Pose);
    }

    [Fact]
    public void SeparateMainReportIsNotOfferedTwice()
    {
        Assert.True(Companion.IsPartOfInbox(Path.Combine(folder,"Partes","ultimo.trx"),folder));
        Assert.True(Companion.IsPartOfInbox(Path.Combine(folder,"Partes","INICIAL.TRX"),folder));
        Assert.False(Companion.IsPartOfInbox(Path.Combine(folder,"Partes","suite.trx"),folder));
        Assert.False(Companion.IsPartOfInbox(Path.Combine(folder,"test","ultimo.trx"),folder));
    }

    [Fact]
    public void AnUnreadChangeIsHiddenInDiscreetModeAndNeverDisplayedAsClearedOnError()
    {
        var now=DateTimeOffset.UtcNow;
        var pair=TrxExample.Compare(now);
        var notice=new FollowReading(ReportStatus.Valid,new(pair.Retry,pair,2,1,true),now.AddHours(5));
        Assert.True(notice.Waiting(now));
        Assert.False(notice.Waiting(notice.Until));
        Assert.Contains("otra prueba",FollowText.Note(notice,false).First);
        Assert.Contains("Pendiente",FollowText.Title(notice,false));
        Assert.DoesNotContain("prueba",FollowText.Note(notice,true).First);
        Assert.DoesNotContain("Pendiente",FollowText.Title(notice,true));
        foreach (var status in Enum.GetValues<ReportStatus>().Where(s=>s!=ReportStatus.Valid))
        {
            var uncertain=notice with { Status=status };
            Assert.False(uncertain.Waiting(now));
            Assert.DoesNotContain("verde",FollowText.Title(uncertain,false));
            Assert.DoesNotContain("verde",FollowText.Note(uncertain,false).First);
        }
        var clear=notice with { Last=new(pair.Retry with { Passed=3 },null,3,0,false) };
        Assert.Contains("verde",FollowText.Note(clear,false).First);
        Assert.False(clear.Waiting(now));
    }

    public void Dispose()
    {
        Ui.Spanish=false;
        foreach (var file in Directory.EnumerateFiles(folder)) File.Delete(file);
        Directory.Delete(folder);
    }
}
