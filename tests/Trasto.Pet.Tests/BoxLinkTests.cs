using System.Text;
using System.Text.Json;
using Trasto.Engine;
using Trasto.Pet;
using Xunit;

namespace Trasto.Pet.Tests;

[Collection("Desktop copy")]
public sealed class BoxLinkTests : IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory("trasto-watch-").FullName;
    public void Dispose()=>Directory.Delete(root,true);
    internal static readonly BoxTarget Target=new("personal","trasto-test",new string('F',64),new string('a',64));
    internal const string Info="""
        {"name":"trasto-test","backend":"sprites_2","labels":["env:demo","project:trasto"],
        "url_settings":{"auth":"sprite"},"spend_limit":{"amount_cents":9,"reached":false},
        "config":{"max_cpus":1,"max_ram_gb":1,"max_disk_gb":100,"auto_idle":true,"idle_timeout_ms":30000}}
        """;
    internal static readonly DateTimeOffset Base=DateTimeOffset.UtcNow.AddMinutes(-4);
    internal static byte[] Night(string delivery="show",int seconds=0)
    {
        bool clear=delivery=="withdraw";
        var pair=new Comparison(new("suite-1",1,3,2,Wire.Stamp(Base)),
            new("suite-1",clear?3:2,3,clear?3:2,Wire.Stamp(Base.AddMinutes(clear?2:1)),0));
        Receipt receipt=new(1,"box","guard",Wire.Stamp(DateTimeOffset.UtcNow.AddSeconds(seconds)),clear?"quiet":"alert",
            clear?"recovered":"new-failure",delivery,clear?null:"g-"+new string('a',32),
            [new("night","read",1),new("again","read",1)],new(1,[pair],new(1,0,clear?0:1)));
        return JsonSerializer.SerializeToUtf8Bytes(receipt,Wire.Strict);
    }
    DeskMailbox Mail=>new(Path.Combine(root,"Recibos"));
    static Task<byte[]> Bytes(string s)=>Task.FromResult(Encoding.UTF8.GetBytes(s));
    BoxLink Link(FlyCall f)=>new(Target,Mail,f,TimeProvider.System);
    static string Config=>JsonSerializer.Serialize(Target,Wire.Strict);
    [Fact]
    public void ProfileIsClosedAndOnlyPassesTwoPinsToFixedScript()
    {
        var path=Path.Combine(root,BoxTarget.FileName);
        Assert.Null(BoxTarget.Read(root));
        File.WriteAllText(path,Config);
        Assert.Equal(Target,BoxTarget.Read(root));
        Assert.Contains("--no-stdin",Target.Execute);
        Assert.Contains("--no-port-forward",Target.Execute);
        Assert.Equal(new string('f',64),Target.Execute[^2]);
        Assert.Equal(Target.GatewaySha256,Target.Execute[^1]);
        foreach(string value in new[]{Config.Replace("trasto-test","../sample"),Config.Replace("personal","--other"),
            Config.Replace("personal","a b"),Config.Replace("personal","a;echo"),Config.Replace("FF","Fg"),
            Config.Replace("{","{\"token\":\"never\","),Config.Replace("{","{\"sprite\":\"other\","),
            "null",Config+new string(' ',3000)})
        {
            File.WriteAllText(path,value);
            Assert.Null(BoxTarget.Read(root));
        }
    }

    [Theory]
    [InlineData("trasto-test","other")]
    [InlineData("sprites_2","sprites_1")]
    [InlineData("project:trasto","project:other")]
    [InlineData("env:demo","env:prod")]
    [InlineData("\"sprite\"","\"public\"")]
    [InlineData(":9",":11")]
    [InlineData(":9",":0")]
    [InlineData(":false",":true")]
    [InlineData(":true",":false")]
    [InlineData("30000","30001")]
    [InlineData("100","101")]
    [InlineData("max_cpus\":1","max_cpus\":2")]
    [InlineData("max_ram_gb\":1","max_ram_gb\":2")]
    [InlineData("9,","9,\"amount_cents\":1,")]
    [InlineData("9,","9.2,")]
    public async Task FailClosedBeforeExec(string key,string invalid)
    {
        int calls=0;
        var link=Link((a,n,t)=>{calls++;return Bytes(Info.Replace(key,invalid));});
        Assert.Equal(PullState.CannotVerify,await link.Pull(default));
        Assert.Equal(1,calls);
    }

    [Fact]
    public async Task InterruptedFirstDeliveryIsRetriedOnceAndRecoveryRetracts()
    {
        string result="repeat";
        var calls=new List<string[]>();
        var link=Link((a,n,t)=>{
            calls.Add(a);
            return a[1]=="api"?Bytes(Info):Task.FromResult(Night(result));
        });
        DeskRecord Read()=>Assert.Single(Mail.List(DateTimeOffset.UtcNow,out _));
        Assert.Equal(PullState.Delivered,await link.Pull(default));
        Assert.True(Read().Pending);
        Assert.False(Read().Announced);
        Assert.True(Mail.TryMark(Read(),false,DateTimeOffset.UtcNow));
        Assert.Equal(PullState.Delivered,await link.Pull(default));
        Assert.True(Read().Announced);
        Assert.True(Mail.TryMark(Read(),true,DateTimeOffset.UtcNow));
        result="show";
        Assert.Equal(PullState.Delivered,await link.Pull(default));
        Assert.True(Read().Seen);
        result="withdraw";
        Assert.Equal(PullState.Delivered,await link.Pull(default));
        Assert.Null(Read().Ticket);
        Assert.Equal(8,calls.Count);
        for(int i=0;i<8;i+=2){Assert.Equal(Target.Inspect,calls[i]);Assert.Equal(Target.Execute,calls[i+1]);}
    }

    [Fact]
    public async Task RefusesReplayWrongShapeAndClockSkewWithoutLosingLastReceipt()
    {
        byte[] response=Night();
        var link=Link((a,n,t)=>a[1]=="api"?Bytes(Info):Task.FromResult(response));
        Assert.Equal(PullState.Delivered,await link.Pull(default));
        string json=Encoding.UTF8.GetString(response);
        foreach(var bad in new byte[][]{Night(seconds:-30),Night(seconds:40),new byte[20000],
            Encoding.UTF8.GetBytes(json.Replace("box","replay")),Encoding.UTF8.GetBytes(json.Replace("guard","checkout")),
            Encoding.UTF8.GetBytes(json.Replace("new-failure","recovered")),Encoding.UTF8.GetBytes(json+json),
            "{}"u8.ToArray(),"null"u8.ToArray()})
        {
            response=bad;
            Assert.Equal(PullState.InvalidReceipt,await link.Pull(default));
            Assert.True(Assert.Single(Mail.List(DateTimeOffset.UtcNow,out _)).Pending);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task CancellationPreventsDelivery(int after)
    {
        using var cts=new CancellationTokenSource();
        if(after==0)cts.Cancel();
        int calls=0;
        var link=Link((a,n,t)=>{
            if(++calls==after)cts.Cancel();
            return a[1]=="api"?Bytes(Info):Task.FromResult(Night());
        });
        Assert.Equal(PullState.Stopped,await link.Pull(cts.Token));
        Assert.Equal(after,calls);
        Assert.Empty(Mail.List(DateTimeOffset.UtcNow,out _));
    }

    [Fact]
    public void RealDesktopCallbacksKeepMissingEvidenceOutOfTheBin()
    {
        Exception? error=null;
        var thread=new Thread(()=>
        {
            try
            {
                Directory.CreateDirectory(Path.Combine(root,"Agentes"));
                using var wake=new EventWaitHandle(false,EventResetMode.AutoReset);
                using var pet=new Companion(wake,new PetPlace(),root,()=>150000u);
                using var timer=new System.Windows.Forms.Timer(){Interval=30};
                var elapsed=System.Diagnostics.Stopwatch.StartNew();
                string Page(ShiftPage page)
                {
                    string body="";
                    pet.ShowShift(page,(form,act,more)=>body=form.Controls.OfType<TextBox>().Single(x=>x.Multiline).Text);
                    return body;
                }
                int step=0;
                var offline=Link((a,n,t)=>a[1]=="api"?Bytes(Info):throw new IOException());
                BoxLink Good(string mode)=>Link((a,n,t)=>a[1]=="api"?Bytes(Info):Task.FromResult(Night(mode)));
                int readAttempts=0;
                var recovered=new BoxLink(Target,Mail,(a,n,t)=>a[1]=="api"?Bytes(Info):
                    ++readAttempts==1?Bytes("trasto-box/v1 interrupted\n"):Task.FromResult(Night("withdraw")),new Accelerated());
                var pending=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                timer.Tick+=(_,_)=>{
                    try
                    {
                        if(elapsed.Elapsed.TotalSeconds>6)throw new TimeoutException("desktop stage "+step);
                        if(pet.BoxRunning)return;
                        switch(step++)
                        {
                            case 0:
                                pet.BeginBox(Good("show"),true);
                                Assert.True(pet.BoxRunning);
                                break;
                            case 1:
                                Assert.Equal(PullState.Delivered,pet.BoxStatus);
                                Assert.True(pet.WaitingForReturn);
                                Assert.Null(pet.ReturnNotice);
                                Assert.Contains("2/3 passed",Page(ShiftPage.Return));
                                pet.BeginBox(offline,false);
                                break;
                            case 2:
                                Assert.Equal(PullState.Offline,pet.BoxStatus);
                                Assert.True(pet.BoxUnconfirmed);
                                Assert.True(Assert.Single(Mail.List(DateTimeOffset.UtcNow,out _)).Pending);
                                Assert.Contains("Box · reported tests · Unconfirmed",Page(ShiftPage.Bin));
                                Assert.DoesNotContain("2/3 passed",Page(ShiftPage.Return));
                                pet.BeginBox(Link((a,n,t)=>pending.Task),true);
                                pet.StopBox();
                                Assert.False(pet.BoxRunning);
                                pet.BeginBox(recovered,true);
                                pending.SetResult([]);
                                break;
                            case 3:
                                Assert.False(pet.BoxUnconfirmed);
                                Assert.Equal(2,readAttempts);
                                Assert.Contains("Box reconnected",pet.BoxStatusText);
                                Assert.Equal(PullState.Delivered,pet.BoxStatus);
                                Assert.Contains("3/3 passed",Page(ShiftPage.Return));
                                Assert.DoesNotContain("Box · reported tests · Unconfirmed",Page(ShiftPage.Bin));
                                Assert.Null(pet.ReturnFromBreak(DateTimeOffset.UtcNow.AddMinutes(-3)));
                                pet.ExitThread();
                                break;
                        }
                    }
                    catch(Exception ex){error=ex;pet.ExitThread();}
                };
                timer.Start();
                Application.Run(pet);
            }
            catch(Exception ex){error=ex;}
        }) {IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(10000));
        Assert.Null(error);
    }

    sealed class Accelerated : TimeProvider
    {
        public readonly List<double> Waits=[];
        public long Elapsed;
        public override long TimestampFrequency=>1000;
        public override long GetTimestamp()=>Elapsed;
        public override ITimer CreateTimer(TimerCallback callback,object? state,TimeSpan dueTime,TimeSpan period)
        {
            Waits.Add(dueTime.TotalSeconds);
            Elapsed+=(long)dueTime.TotalMilliseconds;
            return base.CreateTimer(callback,state,TimeSpan.Zero,period);
        }
    }

    [Theory]
    [InlineData("interrupted")]
    [InlineData("transport-error")]
    [InlineData("http-408")]
    [InlineData("http-500")]
    [InlineData("http-502")]
    [InlineData("http-503")]
    [InlineData("http-504")]
    public async Task RechecksPinsAndRecoversOnceAfterTwoTemporaryFailures(string second)
    {
        var clock=new Accelerated();
        var calls=new List<string[]>();
        var progress=new List<(PullState,int)>();
        var link=new BoxLink(Target,Mail,(a,n,t)=>{
            calls.Add(a);
            if(a[1]=="api")return Bytes(Info);
            return calls.Count switch
            {
                2=>Bytes("trasto-box/v1 interrupted\n"),
                4=>Bytes($"trasto-box/v1 {second}\r\n"),
                _=>Task.FromResult(Night())
            };
        },clock);
        await link.Run(true,(s,i)=>{
            if(s==PullState.Retrying)Assert.Empty(Mail.List(DateTimeOffset.UtcNow,out _));
            progress.Add((s,i));
        },default);
        Assert.Equal(new[]{5d,20d},clock.Waits);
        Assert.Equal(new[]{(PullState.Checking,1),(PullState.Retrying,2),(PullState.Checking,2),
            (PullState.Retrying,3),(PullState.Checking,3),(PullState.Delivered,3)},progress);
        Assert.Equal(6,calls.Count);
        Assert.Contains("TRASTO_BOX_STATUS=1",Target.Execute);
        for(int i=0;i<6;i+=2){Assert.Equal(Target.Inspect,calls[i]);Assert.Equal(Target.Execute,calls[i+1]);}
        var item=Assert.Single(Mail.List(DateTimeOffset.UtcNow,out _));
        Assert.True(item.Pending);
        Assert.False(item.Announced);
    }

    [Theory]
    [InlineData("access-denied","AccessDenied")]
    [InlineData("missing-report","MissingReport")]
    [InlineData("retry-later","TryLater")]
    [InlineData("http-401","InvalidReceipt")]
    [InlineData("http-502 valid","InvalidReceipt")]
    [InlineData("interrupted\ntrasto-box/v1 interrupted","InvalidReceipt")]
    [InlineData("interrupted\n\n","InvalidReceipt")]
    [InlineData("unknown","InvalidReceipt")]
    [InlineData("http-503\0","InvalidReceipt")]
    public async Task NoAutomaticRetryWithoutExactTemporarySignal(string error,string expected)
    {
        var clock=new Accelerated();
        int calls=0;
        var link=new BoxLink(Target,Mail,(a,n,t)=>{
            calls++;
            return Bytes(a[1]=="api"?Info:"trasto-box/v1 "+error+"\n");
        },clock);
        var states=new List<PullState>();
        await link.Run(false,(s,i)=>states.Add(s),default);
        Assert.Equal(2,calls);
        Assert.Equal(expected,states.Last().ToString());
        Assert.Empty(clock.Waits);
        Assert.Empty(Mail.List(DateTimeOffset.UtcNow,out _));
    }

    [Theory]
    [InlineData(true,4)]
    [InlineData(false,6)]
    public async Task ExhaustionNeverClearsUnreadTicketOrExpandsBudget(bool once,int limit)
    {
        var seed=Link((a,n,t)=>a[1]=="api"?Bytes(Info):Task.FromResult(Night()));
        Assert.Equal(PullState.Delivered,await seed.Pull(default));
        var clock=new Accelerated();
        int calls=0;
        var link=new BoxLink(Target,Mail,(a,n,t)=>{
            calls++;
            return Bytes(a[1]=="api"?Info:"trasto-box/v1 http-504\n");
        },clock);
        var states=new List<PullState>();
        await link.Run(once,(s,i)=>states.Add(s),default);
        Assert.Equal(2*limit,calls);
        Assert.Equal(once?new[]{5d,20d,300d}:new[]{5d,20d,300d,300d,300d},clock.Waits);
        Assert.Equal(PullState.TemporaryFailure,states.Last());
        Assert.True(Assert.Single(Mail.List(DateTimeOffset.UtcNow,out _)).Pending);
        Assert.DoesNotContain(PullState.Delivered,states);
    }

    [Fact]
    public async Task CheckNowWaitsOutTheObservedBoxRenewalFailure()
    {
        var clock=new Accelerated();
        int reads=0;
        var link=new BoxLink(Target,Mail,(a,n,t)=>a[1]=="api"?Bytes(Info):(++reads) switch
        {
            1=>Bytes("trasto-box/v1 interrupted\n"),
            2 or 3=>Bytes("trasto-box/v1 http-500\n"),
            4=>Task.FromResult(Night()),
            _=>throw new InvalidOperationException()
        },clock);
        var states=new List<PullState>();
        await link.Run(true,(s,i)=>states.Add(s),default);
        Assert.Equal(PullState.Delivered,states.Last());
        Assert.Equal(new[]{5d,20d,300d},clock.Waits);
        Assert.True(Assert.Single(Mail.List(DateTimeOffset.UtcNow,out _)).Pending);
    }

    [Fact]
    public async Task RecoveryResetsDelayAndAllowsOneLaterWithdrawal()
    {
        var clock=new Accelerated();
        int exec=0;
        var link=new BoxLink(Target,Mail,(a,n,t)=>{
            if(a[1]=="api")return Bytes(Info);
            return ++exec switch
            {
                1 or 3=>Bytes("trasto-box/v1 http-503\n"),
                2=>Task.FromResult(Night()),
                4=>Task.FromResult(Night("repeat")),
                5=>Task.FromResult(Night("withdraw")),
                _=>Bytes("trasto-box/v1 access-denied\n")
            };
        },clock);
        int notices=0;
        await link.Run(false,(s,i)=>{
            if(s!=PullState.Delivered)return;
            var record=Assert.Single(Mail.List(DateTimeOffset.UtcNow,out _));
            if(!record.Pending||record.Announced)return;
            Assert.True(Mail.TryMark(record,false,DateTimeOffset.UtcNow));
            notices++;
        },default);
        Assert.Equal(new[]{5d,300d,5d,300d,300d},clock.Waits);
        Assert.Equal(1,notices);
        Assert.Null(Assert.Single(Mail.List(DateTimeOffset.UtcNow,out _)).Ticket);
    }

    [Fact]
    public async Task CancellationDuringBackoffPreventsAnyNewInspectOrRead()
    {
        using var cts=new CancellationTokenSource();
        int calls=0;
        var link=Link((a,n,t)=>{
            calls++;
            return Bytes(a[1]=="api"?Info:"trasto-box/v1 interrupted\n");
        });
        var waiting=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task=link.Run(false,(s,i)=>{if(s==PullState.Retrying)waiting.SetResult();},cts.Token);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cts.Cancel();
        await task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(2,calls);
        Assert.Empty(Mail.List(DateTimeOffset.UtcNow,out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetryStopsOnLimitChangeOrElapsedWatch(bool elapsed)
    {
        var clock=new Accelerated();
        int calls=0;
        var link=new BoxLink(Target,Mail,(a,n,t)=>++calls switch
        {
            1=>Bytes(Info),2=>Bytes("trasto-box/v1 http-502\n"),
            3=>Bytes(Info.Replace("\"reached\":false","\"reached\":true")),
            _=>throw new InvalidOperationException("Unexpected API call")
        },clock);
        var states=new List<PullState>();
        await link.Run(false,(s,i)=>{
            states.Add(s);
            if(elapsed && s==PullState.Retrying)clock.Elapsed+=(long)TimeSpan.FromHours(1).TotalMilliseconds;
        },default);
        Assert.Equal(elapsed?2:3,calls);
        Assert.Equal(elapsed?PullState.TemporaryFailure:PullState.CannotVerify,states.Last());
        Assert.Empty(Mail.List(DateTimeOffset.UtcNow,out _));
    }

    sealed class Clock:TimeProvider
    {
        public long Milliseconds;
        public override long TimestampFrequency=>1000;
        public override long GetTimestamp()=>Milliseconds;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SuspendDuringLookupCannotAuthorizeALateRunOrLateDelivery(bool beforeExec)
    {
        var clock=new Clock();
        int calls=0;
        var link=new BoxLink(Target,Mail,(a,n,t)=>{
            calls++;
            if((a[1]=="api")==beforeExec)clock.Milliseconds+=60000;
            return a[1]=="api"?Bytes(Info):Task.FromResult(Night());
        },clock);
        Assert.Equal(beforeExec?PullState.CannotVerify:PullState.InvalidReceipt,await link.Pull(default));
        Assert.Equal(beforeExec?1:2,calls);
        Assert.Empty(Mail.List(DateTimeOffset.UtcNow,out _));
    }

    [Fact]
    public async Task FailedCheckEndsTheSessionAndNoSecondSessionCanOverlap()
    {
        var gate=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var link=Link((a,n,t)=>a[1]=="api"?gate.Task:throw new IOException());
        var states=new List<PullState>();
        var task=link.Run(false,(s,i)=>states.Add(s),default);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>link.Run(true,(_,_)=>{},default));
        gate.SetResult(Encoding.UTF8.GetBytes(Info));
        await task.WaitAsync(TimeSpan.FromSeconds(4));
        Assert.Equal(new[]{PullState.Checking,PullState.Offline},states);
        Assert.Empty(Mail.List(DateTimeOffset.UtcNow,out _));
    }
}
