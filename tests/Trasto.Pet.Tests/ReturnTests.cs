using Trasto.Local;
using Trasto.Engine;
using Trasto.Decisions;
using Xunit;

namespace Trasto.Pet.Tests;

[Collection("Desktop copy")]
public sealed class ReturnTests
{
    static readonly DateTimeOffset Now=new(2026,12,29,0,0,0,TimeSpan.Zero);
    static ShiftThread Thread(Activity state, int minutes, bool unread=true,Hint hint=Hint.None)
    {
        Note n=new(Agent.Claude,Guid.NewGuid(),Now.AddMinutes(-minutes),state,hint);
        return new(n,[n],unread);
    }
    static Homecoming Home(ShiftThread[] threads,params ShiftReport[] reports)=>
        new(new(Now,threads,reports,false),Now.AddMinutes(-10));
    [Fact]
    public void WindowsCompanionConsumesRealMailboxAndBuildsBothPagesOffscreen()
    {
        Exception? error=null;
        var test=new System.Threading.Thread(()=>
        {
            string root=Directory.CreateTempSubdirectory("trasto-015-").FullName;
            try
            {
                string inbox=Directory.CreateDirectory(Path.Combine(root,"Agentes")).FullName;
                using var wake=new EventWaitHandle(false,EventResetMode.AutoReset);
                using var pet=new Companion(wake,new PetPlace(),root);
                var id=Guid.NewGuid();
                void Send(Agent agent,string kind)
                {
                    using var data=new MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
                        new {session_id=id,hook_event_name=kind,notification_type="permission_prompt",
                            last_assistant_message="I read it PRIVATE-canary",cwd="PRIVATE-canary"}));
                    SessionInbox.Relay(data,agent,inbox,null,true);
                }
                var since=DateTimeOffset.UtcNow.AddMinutes(-3);
                Send(Agent.Claude,"Stop");
                Assert.Null(pet.ReturnFromBreak(since));
                Send(Agent.Codex,"PermissionRequest");
                Assert.Contains("Permission requests · 1",pet.ReturnFromBreak(since)!.Value.First);
                pet.ShowShift(ShiftPage.Return,(form,act,more)=>{
                    string Copy()=>form.Controls.OfType<TextBox>().Single(t=>t.Multiline).Text;
                    Assert.Contains("Check permissions first",Copy());
                    Assert.Contains("Other unread replies · 1",Copy());
                    Assert.DoesNotContain("PRIVATE-canary",Copy());
                    more();
                    Assert.Contains("Just crumbs",Copy());
                    act();
                    Assert.Contains("Check permissions first",Copy());
                    act();
                    Assert.Contains("permission prompt",Copy());
                });
                Send(Agent.Codex,"Stop");
                Assert.Null(pet.ReturnFromBreak(since));
                pet.ShowShift(ShiftPage.Bin,(form,act,more)=>{
                    string Copy()=>form.Controls.OfType<TextBox>().Single(t=>t.Multiline).Text;
                    Assert.Contains("Newer signal replaced",Copy());
                    Assert.DoesNotContain(id.ToString(),Copy());
                    act();
                    Assert.Contains("Other unread replies · 2",Copy());
                });

                // Optional build artifact drawn by the unshown form itself. No
                // screen capture, existing app or user conversation is involved.
                static void Preview(Form form,string name)
                {
                    if(Environment.GetEnvironmentVariable("TRASTO_DRAW_FIXTURE")!="1")return;
                    using var image=new Bitmap(form.ClientSize.Width,form.ClientSize.Height);
                    using(var graphics=Graphics.FromImage(image))graphics.Clear(form.BackColor);
                    foreach(Control control in form.Controls)
                        if(control is Label or Button or PictureBox or TextBox {Multiline:true})
                            control.DrawToBitmap(image,control.Bounds);
                    image.Save(Path.Combine(AppContext.BaseDirectory,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
                }
                var desk=new DeskMailbox(Path.Combine(root,"Recibos"));
                var now=DateTimeOffset.UtcNow;
                Receipt Box(int run,bool clean,int observed)
                {
                    var pair=new Comparison(new("suite-1",1,3,2,Wire.Stamp(now.AddMinutes(-3))),
                        new("suite-1",run,3,clean?3:2,Wire.Stamp(now.AddSeconds(-120+run)),0));
                    return new(1,"box","guard",Wire.Stamp(now.AddSeconds(observed)),clean?"quiet":"alert",
                        clean?"recovered":"new-failure",clean?"withdraw":"show",clean?null:"g-"+new string('a',32),
                        [new("night","read",1),new("again","read",1)],new(1,[pair],new(1,0,clean?0:1)));
                }
                desk.Deliver(Box(2,false,-3),now);
                Assert.Contains("New test failures · 1",pet.ReturnFromBreak(since)!.Value.First);
                pet.ShowShift(ShiftPage.Return,(form,act,more)=>{
                    var text=form.Controls.OfType<TextBox>().Single(t=>t.Multiline);
                    Assert.Contains("Failures · 1 → 1",text.Text);
                    Assert.Contains("Recovered · 1",text.Text);
                    Preview(form,"return-briefing");
                    act();
                    Assert.Contains("New failures · 1",text.Text);
                });
                desk.Deliver(Box(2,false,-2) with {Delivery="repeat"},now);
                Assert.Null(pet.ReturnFromBreak(since));
                desk.Deliver(Box(3,true,-1),now);
                Assert.Null(pet.ReturnFromBreak(since));
                pet.ShowShift(ShiftPage.Bin,(form,act,more)=>{
                    var text=form.Controls.OfType<TextBox>().Single(t=>t.Multiline);
                    Assert.Contains("Same failures",text.Text);
                    Preview(form,"bin");
                    Assert.Equal(2,text.Text.Split("Tests recovered").Length);
                    act();
                    Assert.Contains("3/3 passed",text.Text);
                    Assert.DoesNotContain("2/3 passed",text.Text);
                });
                File.Delete(Path.Combine(root,"Recibos","box-guard.local.json"));
                Assert.Null(pet.ReturnFromBreak(since));
                pet.ShowShift(ShiftPage.Bin,(form,act,more)=>{
                    var text=form.Controls.OfType<TextBox>().Single(t=>t.Multiline);
                    Assert.Contains("Box · reported tests · Unconfirmed",text.Text);
                    Assert.Equal(2,text.Text.Split("Tests recovered").Length);
                });
            }
            catch(Exception e){error=e;}
            finally{Directory.Delete(root,true);}
        });
        test.SetApartmentState(ApartmentState.STA);
        test.Start();
        Assert.True(test.Join(TimeSpan.FromSeconds(15)));
        if(error!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public void ReturnKeepsOlderOpenRequestsAndSeparatesEvidenceFromHints()
    {
        var h=Home([Thread(Activity.Waiting,12),Thread(Activity.Waiting,3),
            Thread(Activity.Finished,1,true,Hint.Failures),Thread(Activity.Finished,2),
            Thread(Activity.Finished,4,false)],new ShiftReport("Suite",Now,2,3,1,1,1));
        Assert.Equal(4,h.Updates.Length);
        Assert.Equal(2,h.Requests);
        Assert.Equal(1,h.Flagged);
        Assert.False(h.Bubble().Link);
        Assert.Contains("Permission requests · 2",h.Bubble().First);
        var text=h.Read(_=>"Project",0);
        Assert.True(text.IndexOf("permissions",StringComparison.Ordinal)<text.IndexOf("Suite",StringComparison.Ordinal));
        Assert.Contains("Recovered · 1",text);
        Assert.Contains("New failures · 1",text);
        Assert.Contains("Other unread replies · 1",text);
    }
    [Theory]
    [InlineData(Activity.Started)]
    [InlineData(Activity.Approved)]
    [InlineData(Activity.Declined)]
    [InlineData(Activity.Finished)]
    public void RoutineAndUnconfirmedStayQuiet(object state)
    {
        var home=Home([Thread((Activity)state,3),Thread(Activity.Waiting,1,false)],new ShiftReport("Lost",null,0,0));
        Assert.False(home.Actionable);
        Assert.Contains("Unconfirmed",home.Read(_=>"Agent",0));
    }
    [Fact]
    public void HintNeverEstablishesTestFailureOrRecovery()
    {
        var h=Home([Thread(Activity.Finished,1,true,Hint.Failures)]);
        Assert.Empty(h.Failures);
        Assert.Contains("Flagged",h.Bubble().First);
        Assert.DoesNotContain("Recovered",h.Read(_=>"Test",0));
    }
    [Fact]
    public void OnlyEightRecentAnonymousSlipsAndNoReplayOfOneObservation()
    {
        SmartBin b=new();
        for(int i=10;i>0;i--)b.Add(SlipSource.Claude,Filed.Replaced,Now.AddMinutes(-i));
        var report=new ShiftReport("PRIVATE",Now,2,3,1,1,1);
        for(int i=0;i<20;i++)b.Observe(report,Now);
        Assert.Equal(8,b.Recent(Now).Length);
        Assert.Single(b.Recent(Now),s=>s.Why==Filed.Recovered);
        Assert.DoesNotContain("PRIVATE",b.Explain(Now));
        Assert.Empty(b.Recent(Now.AddDays(1)));
        b.Clear();
        Assert.Empty(b.Recent(Now));
    }
    [Fact]
    public void RerunDoesNotRecycleAnOldDelta()
    {
        var old=new TrxComparison(new(Now.AddMinutes(-2),3,2),new(Now.AddMinutes(-1),3,2),new(1,0,1));
        var follow=new FollowReading(ReportStatus.Valid,new(new(Now,3,2),old,3,1,false),Now.AddHours(1));
        var r=Assert.Single(Shift.Evidence(Now,new(ReportStatus.Missing),follow,[],false));
        Assert.Equal(0,r.Regressions);
        Assert.Equal(0,r.Recovered);
        var bin=new SmartBin();
        bin.Observe(r,Now);
        Assert.Equal(Filed.Repeat,Assert.Single(bin.Recent(Now)).Why);
        Assert.True(Home([],r).Actionable);
    }
    [Fact]
    public void ADisconnectedSourceStaysUnconfirmedOutsideTheBin()
    {
        var reports=Shift.Evidence(Now,new(ReportStatus.Missing),null,[],false,true,true);
        Assert.Equal(2,reports.Length);
        Assert.All(reports,r=>Assert.True(r.Unknown));
        var home=Home([],reports);
        Assert.False(home.Actionable);
        var b=new SmartBin();
        Assert.Contains("outside the bin",b.Explain(home.View));
        Assert.Empty(b.Recent(Now));
    }
    [Fact]
    public void UnknownOrExpiredCannotMintSlips()
    {
        var bin=new SmartBin();
        foreach(var status in Enum.GetValues<ReportStatus>().Where(s=>s!=ReportStatus.Valid))
            foreach(var r in Shift.Evidence(Now,new(status),null,[],true))bin.Observe(r,Now);
        bin.Observe(new("File",Now.AddDays(-1),2,2,1,0,1),Now);
        bin.Observe(new("File",Now,2,2,1),Now);
        Assert.Empty(bin.Recent(Now));
    }
    [Fact]
    public async Task SpriteWireToRealMailboxWithSameScoreRegressionDuplicateAndWithdrawal()
    {
        string dir=Path.Combine(Path.GetTempPath(),"trasto-guard-"+Guid.NewGuid().ToString("N"));
        var desk=new DeskMailbox(dir);
        var bin=new SmartBin();
        async Task<ShiftReport> Receive(int run,bool fixedRun)
        {
            var lane=new Comparison(new("suite-1",1,3,2,Wire.Stamp(Now.AddMinutes(-5))),
                new("suite-1",run,3,fixedRun?3:2,Wire.Stamp(Now.AddMinutes(run-5)),0));
            var proof=new NightProof(1,[lane],new(1,0,fixedRun?0:1));
            Receipt receipt=new(1,"box","guard",Wire.Stamp(Now),fixedRun?"quiet":"alert",
                fixedRun?"recovered":"new-failure",fixedRun?"withdraw":"show",fixedRun?null:"g-"+new string('a',32),
                [new("night","read",1),new("again","read",1)],proof);
            using var input=new MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(receipt,Wire.Strict));
            var entry=desk.Deliver(await DeskMailbox.Input(input,CancellationToken.None),Now);
            if(!entry.Announced)Assert.True(desk.TryMark(entry,false,Now));
            else Assert.True(Assert.Single(desk.List(Now,out _)).Announced);
            var records=desk.List(Now,out bool incomplete);
            var report=Assert.Single(Shift.Evidence(Now,new(ReportStatus.Missing),null,records,incomplete));
            bin.Observe(report,Now);
            return report;
        }
        try
        {
            var initial=await Receive(2,false);
            Assert.Contains("New test failures · 1",Home([],initial).Bubble().First);
            Assert.Equal(1,initial.Recovered);
            Assert.Contains("different one failed",Home([],initial).Lead);
            await Receive(2,false);
            Assert.Single(bin.Recent(Now));
            Assert.False(Home([],await Receive(3,true)).Actionable);
            Assert.False(Assert.Single(desk.List(Now,out _)).Pending);
            Assert.Single(bin.Recent(Now));
        }
        finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }
}
