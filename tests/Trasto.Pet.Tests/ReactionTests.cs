using Trasto.Pet;
using Trasto.Lens;
using Xunit;

public class ReactionTests
{
    [Fact]
    public void MenuIdentifiesRunningVersion() =>
        Assert.EndsWith(typeof(Story).Assembly.GetName().Version!.ToString(3),Ui.Exit);

    [Theory]
    [InlineData("Tidy","Toss",25)]
    [InlineData("GoodNews","Hearts",58)]
    [InlineData("AgentEvent","Letter",48)]
    [InlineData("Pounce","Receipt",65)]
    [InlineData("Nudge","Ring",55)]
    [InlineData("Sniff","Curious",55)]
    [InlineData("Hello","Toss",160)]
    public void GesturesAreBoundedAndOptional(string name,string effect,int maxFrames)
    {
        var scene=Enum.Parse<Scene>(name);
        var expected=Enum.Parse<Accent>(effect);
        foreach (bool reduced in new[]{false,true})
        {
            int elapsed=0,frames=0;
            bool seen=false;
            while(true)
            {
                var f=Story.At(scene,elapsed,reduced);
                if(f==Story.Sleep)break;
                Assert.InRange(f.Delay,1,11000);
                Assert.InRange(f.Phase,0f,1f);
                Assert.InRange(f.Alpha,0f,1f);
                Assert.InRange(f.Pose,0,8);
                if(f.Accent==expected)seen=true;
                if(reduced)
                {
                    Assert.Equal(Accent.None,f.Accent);
                    Assert.Equal((0f,0f,0f,0f),(f.X,f.Y,f.Z,f.Spark));
                }
                elapsed+=f.Delay;
                Assert.True(++frames<=maxFrames);
            }
            Assert.Equal(!reduced,seen);
            Assert.InRange(elapsed,0,11700);
        }
    }

    [Fact]
    public void AlertIsReadableWhilePaperMovesAndEventuallyParks()
    {
        var pop=Story.At(Scene.Pounce,940,false);
        Assert.Equal(Accent.Receipt,pop.Accent);
        Assert.Equal(1,pop.Alpha);
        var hold=Story.At(Scene.Pounce,2000,false);
        Assert.Equal(Accent.None,hold.Accent);
        Assert.True(hold.Delay>=8000);
        Assert.Equal(1,hold.Alpha);
        Assert.Equal(0,Story.At(Scene.Tidy,280,false).Alpha);
    }

    [Fact]
    public void PublicTrialStillShowsPlanAndKeepsEstimateInDetails()
    {
        var quote=new Quote(0,1199,3,false,"solo","demo.org","pricing","/terms","trial");
        var card=Offers.Caption(quote);
        Assert.True(card.Link);
        Assert.Contains("Individual",card.Title);
        Assert.DoesNotContain("107",card.Last);
        Assert.Equal(10791L,quote.Year);
    }
}
