using Xunit;

namespace Trasto.Pet.Tests;

[Collection("Desktop copy")]
public sealed class FirstLookTests
{
    [Fact]
    public void InviteOnceUnlessBusyQuietOrUnwritable()
    {
        var folder=Directory.CreateTempSubdirectory("trasto-hello-");
        try
        {
            Assert.False(FirstLook.Invite(folder.FullName,true,false));
            Assert.False(FirstLook.Invite(folder.FullName,false,true));
            Assert.Empty(folder.GetFiles());
            Assert.True(FirstLook.Invite(folder.FullName,false,false));
            Assert.False(FirstLook.Invite(folder.FullName,false,false));
            var marker=Assert.Single(folder.GetFiles());
            Assert.Equal(0,marker.Length);
            Assert.False(FirstLook.Invite(marker.FullName,false,false));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClearSampleAndActionsInBothLanguages(bool spanish)
    {
        var original=Ui.Spanish;
        try
        {
            Ui.Spanish=spanish;
            var (frame,invite)=FirstLook.At(Scene.Intro,160,false);
            Assert.True(invite.Link && invite.Play && frame.Alpha==1);
            Assert.Contains("10",invite.Last);
            var (question,start)=FirstLook.At(Scene.Sample,0,false);
            Assert.Contains(spanish?"DEMO":"SAMPLE",start.Title);
            Assert.Equal("2/3   →   2/3",start.First);
            Assert.False(start.Link);
            Assert.Equal(2,question.Pose);
            var result=FirstLook.At(Scene.Sample,FirstLook.Reveal,false).Card;
            Assert.Equal(Ui.Different,result.First);
            Assert.False(result.Link);
            Assert.Equal(Accent.Toss,FirstLook.At(Scene.Sample,FirstLook.Fixed,false).Frame.Accent);
            var (happy,end)=FirstLook.At(Scene.Sample,FirstLook.Finish,false);
            Assert.Equal(6,happy.Pose);
            Assert.True(end.Link && !end.Play);
            Assert.Contains("3/3",end.Title);
            Assert.Equal(Story.Sleep,FirstLook.At(Scene.Sample,FirstLook.End,false).Frame);
        }
        finally { Ui.Spanish=original; }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HoldsHaveNoPollingAndReducedMotionUsesStaticCards(bool reduced)
    {
        foreach(var scene in new[]{Scene.Intro,Scene.Sample})
        {
            int ms=0,steps=0;
            while(ms<FirstLook.End)
            {
                var frame=Story.At(scene,ms,reduced);
                Assert.InRange(frame.Delay,1,FirstLook.End-ms);
                if(reduced)
                {
                    Assert.Equal(1,frame.Alpha);
                    Assert.Equal(Accent.None,frame.Accent);
                    Assert.Equal(0,frame.Y);
                }
                ms+=frame.Delay;
                steps++;
            }
            Assert.InRange(steps,1,reduced?3:170);
            Assert.Equal(Story.Sleep,Story.At(scene,ms,reduced));
        }
    }
}
