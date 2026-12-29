using Trasto.Local;
using Xunit;

namespace Trasto.Pet.Tests;

[Collection("Desktop copy")]
public sealed class PermissionTests
{
    static readonly Guid Id=Guid.NewGuid();
    static readonly DateTimeOffset Asked=DateTimeOffset.UtcNow.AddSeconds(-20);
    static readonly DateTimeOffset Now=Asked.AddSeconds(20);
    static readonly AgentSignal Request=new(Agent.Codex,Activity.Waiting,Asked,Id);

    [Fact]
    public void BubbleHoldsLongerThanOrdinaryNoticesAndSleepsWithoutLooping()
    {
        Assert.Equal(Story.Sleep,Story.At(Scene.AgentEvent,8000,false));
        foreach(bool reduced in new[]{true,false})
        {
            var hold=Story.PermissionFrame(8000,reduced);
            Assert.Equal(1f,hold.Alpha);
            Assert.Equal(10000,hold.Delay);
            Assert.Equal(Story.Sleep,Story.PermissionFrame(18000,reduced));
        }
        Assert.Equal(18000,Story.PermissionFrame(0,true).Delay);
        Assert.Equal(Accent.Ring,Story.PermissionFrame(150,false).Accent);
        Assert.True(Story.PermissionFrame(150,false).Y<0);
    }

    [Fact]
    public void ApprovalAndDenialAreNeitherSuccessNorEndOfTurn()
    {
        foreach(var result in new[]{Activity.Approved,Activity.Declined})
        {
            var d=PermissionDecision.Match(Id,[Asked],[(Asked.AddMilliseconds(10),result)],Now);
            Assert.True(d.HasValue);
            Assert.True(d.Value.Matches(Request));
            Assert.False(d.Value.Matches(Request with {At=Asked.AddTicks(1)}));
            Assert.False(d.Value.Matches(Request with {Agent=Agent.Claude}));
            Assert.False(d.Value.Matches(Request with {Session=Guid.NewGuid()}));
            Assert.False(d.Value.Matches(Request with {State=Activity.Finished}));
            var resolved=Request with {State=result};
            var row=Assert.Single(Shift.Group(Now,[Note.From(resolved)],[resolved],_=>true));
            Assert.False(row.Attention);
            Assert.True(row.OpenEnded);
            Assert.DoesNotContain("passing tests",row.Handoff());
        }
    }

    [Fact]
    public void UnrelatedAndOutOfWindowDecisionsDoNothing()
    {
        foreach(var t in new[]{Asked.AddTicks(-1),Asked,Now.AddTicks(1)})
            Assert.Null(PermissionDecision.Match(Id,[Asked],[(t,Activity.Approved)],Now));
        Assert.Null(PermissionDecision.Match(Id,[Asked],[],Now));
        Assert.Null(PermissionDecision.Match(Id,[Asked],[(Now,Activity.Finished)],Now));
        Assert.Null(PermissionDecision.Match(Id,[Asked],[(Now,Activity.Approved),(Now,Activity.Approved)],Now));
        Assert.Null(PermissionDecision.Read(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()),Id,[Asked],Now));
    }

    [Fact]
    public void MultiplePromptsRequireEnoughDecisionsAndUnambiguousOutcomes()
    {
        var later=Asked.AddSeconds(3);
        var first=Asked.AddSeconds(1);
        DateTimeOffset[] asks=[Asked,later];
        Assert.Null(PermissionDecision.Match(Id,asks,[(Now,Activity.Approved)],Now));
        Assert.Null(PermissionDecision.Match(Id,asks,[(later.AddSeconds(1),Activity.Approved),(Now,Activity.Declined)],Now));
        Assert.Equal(Activity.Declined,PermissionDecision.Match(Id,asks,[(first,Activity.Approved),(Now,Activity.Declined)],Now)?.Result);
        Assert.Equal(Activity.Approved,PermissionDecision.Match(Id,asks,[(later.AddSeconds(1),Activity.Approved),(Now,Activity.Approved)],Now)?.Result);
    }

    [Fact]
    public void OnlyCurrentCodexTurnContributes()
    {
        var previous=Note.From(Request with {At=Asked.AddSeconds(-6)});
        var start=Note.From(Request with {State=Activity.Started,At=Asked.AddSeconds(-4)});
        var other=Note.From(Request with {Session=Guid.NewGuid(),At=Asked.AddSeconds(-3)});
        var one=Note.From(Request with {At=Asked.AddSeconds(-2)});
        Note[] notes=[one,previous,Note.From(Request),start,other,one];
        Assert.Equal(new[]{one.At,Asked},PermissionDecision.Requests(Request,notes));
        Assert.Empty(PermissionDecision.Requests(Request with {Agent=Agent.Claude},notes));
        Assert.Empty(PermissionDecision.Requests(Request with {State=Activity.Finished},notes));
    }

    [Fact]
    public void RealQuestionLeadsAndDiscreetModeOmitsTitle()
    {
        var label=new SessionLabel("Private test title","Treasure");
        var card=Story.AgentCard(Agent.Codex,Request,label);
        Assert.Contains("Codex",card.First);
        Assert.Equal(label.Title,card.Last);
        Assert.DoesNotContain(label.Title!,Story.AgentCard(Agent.Codex,Request,label,true).ToString());
    }
}
