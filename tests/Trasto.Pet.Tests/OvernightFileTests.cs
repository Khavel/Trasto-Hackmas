using System.Text;
using System.Text.Json;
using System.Xml;
using Trasto.Decisions;
using Trasto.Engine;
using Trasto.Pet;
using Xunit;

namespace Trasto.Pet.Tests;

public sealed class OvernightFileTests:IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory("trasto-output-").FullName;
    public void Dispose()=>Directory.Delete(root,true);
    string Report=>Path.Combine(root,"report.trx");
    readonly DateTimeOffset now=DateTimeOffset.UtcNow;
    int writes;
    void Write(byte[] data)
    {
        File.WriteAllBytes(Report,data);
        File.SetLastWriteTimeUtc(Report,now.UtcDateTime.AddSeconds(++writes));
    }

    [Fact]
    public void NoRunnerMetadataSurvivesAndUnrelatedTestsCannotJoin()
    {
        var pair=TrxExample.Make(now);
        var file=new NightFile(Report);
        Write(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(pair.First).Replace("<UnitTestResult ","<UnitTestResult testName=\"secret\" ")));
        Assert.Null(file.Read(now));
        var f=file.Read(now)!;
        Assert.True(f.Valid(now));
        var json=JsonSerializer.Serialize(f,Wire.Strict);
        Assert.DoesNotContain("d0c0cafe",json);
        Assert.DoesNotContain("secret",json);
        Assert.DoesNotContain(root,json);
        Assert.DoesNotContain("passed",json);
        Assert.Equal(2,f.Passed);
        Write("<unfinished"u8.ToArray());
        Assert.Null(file.Read(now));
        Assert.Throws<XmlException>(()=>file.Read(now));
        Write(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(pair.Retry).Replace("d0c0cafe","d0c0caff")));
        Assert.Null(file.Read(now));
        Assert.Throws<InvalidDataException>(()=>file.Read(now));
    }

    sealed class TimerClock(DateTimeOffset now):TimeProvider
    {
        public long Elapsed;
        public Action<int>? Tick;
        int ticks;
        public override long TimestampFrequency=>1000;
        public override long GetTimestamp()=>Elapsed;
        public override DateTimeOffset GetUtcNow()=>now.AddMilliseconds(Elapsed);
        public override ITimer CreateTimer(TimerCallback callback,object? state,TimeSpan dueTime,TimeSpan period)
        {
            Elapsed+=(long)dueTime.TotalMilliseconds;
            Tick?.Invoke(++ticks);
            return base.CreateTimer(callback,state,TimeSpan.Zero,period);
        }
    }

    [Fact]
    public async Task DetectsAChangedFailureAndIgnoresRepeatedAndPartialWrites()
    {
        var pair=TrxExample.Make(now);
        var file=new NightFile(Report);
        Write(pair.First);
        var clock=new TimerClock(now);
        var seen=new List<NightFrame>();
        var status=new List<PullState>();
        clock.Tick=i=>{
            if(i==2)Write(pair.First);
            if(i==4)Write("<incomplete"u8.ToArray());
            if(i==9)Write(pair.Retry);
            if(i==13)Write(TrxExample.Make(now.AddSeconds(1)).Retry);
            if(i==16)clock.Elapsed+=(long)NightFile.Duration.TotalMilliseconds;
        };
        await file.Run((ct,f)=>{
            seen.Add(f!);
            return Task.FromResult(seen.Count==1?PullState.Baseline:PullState.Delivered);
        },(s,n)=>status.Add(s),clock,default);
        Assert.Equal(2,seen.Count);
        Assert.True(seen[1].Follows(seen[0]));
        Assert.NotEqual(seen[0].Results,seen[1].Results);
        Assert.Equal(seen[0].Passed,seen[1].Passed);
        Assert.Contains(PullState.ReportMismatch,status);
        Assert.Equal(PullState.Finished,status.Last());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task NewerDuplicateBlocksLateOrConflictingGreenUntilFreshFix(int offset)
    {
        var clock=new TimerClock(now);
        var sent=new List<NightFrame>();
        int duplicates=0;
        var watch=new NightFile(Report,()=>duplicates++);
        var duplicateTime=now.AddMinutes(-5);
        byte[] At(int minutes,int broken)=>TrxExample.Make(duplicateTime.AddMinutes(minutes),broken).Retry;
        Write(At(-4,3)); // baseline
        clock.Tick=i=>{
            if(i==3)Write(At(-2,1)); // new regression
            if(i==6)Write(At(0,1)); // same failure, later completion
            if(i==9)Write(At(offset,0)); // late or conflicting green
            if(i==14)Write(At(1,0)); // genuinely newer green
            if(i==18)clock.Elapsed+=(long)NightFile.Duration.TotalMilliseconds;
        };
        await watch.Run((ct,item)=>{
            sent.Add(item!);
            return Task.FromResult(sent.Count==1?PullState.Baseline:PullState.Delivered);
        },(state,n)=>{},clock,default);
        Assert.Equal(1,duplicates);
        Assert.Equal(3,sent.Count);
        Assert.Equal(2,sent[1].Passed);
        Assert.Equal(3,sent[2].Passed);
        Assert.Equal(Wire.Stamp(duplicateTime),sent[2].Finished);
        Assert.True(sent[2].Follows(sent[1]));
    }

    [Fact]
    public async Task BoundedReattemptsUseIdenticalPayloadAndReinspectEveryTime()
    {
        Write(TrxExample.Make(now).First);
        var target=BoxLinkTests.Target;
        var clock=new TimerClock(now);
        var inputs=new List<byte[]>();
        int checks=0;
        var link=new BoxLink(target,new DeskMailbox(root),(a,n,t)=>{
            Assert.Equal(target.Inspect,a);
            checks++;
            return Task.FromResult(Encoding.UTF8.GetBytes(BoxLinkTests.Info));
        },clock,new NightFile(Report),(a,n,t,data)=>{
            Assert.Equal(target.Arrival,a);
            Assert.Contains("--stdin",a);
            inputs.Add(data!);
            return Task.FromResult("trasto-box/v1 http-500\n"u8.ToArray());
        });
        var states=new List<PullState>();
        await link.Run(false,(s,i)=>states.Add(s),default);
        Assert.Equal(4,checks);
        Assert.Equal(4,inputs.Count);
        Assert.All(inputs,x=>Assert.Equal(inputs[0],x));
        Assert.Equal(PullState.TemporaryFailure,states.Last());
        Assert.Empty(new DeskMailbox(root).List(now,out _));
    }

    [Theory]
    [InlineData(false, 12, 12)]
    [InlineData(true, 16, 8)]
    public async Task WatchStopsOnFirstLimitEvenWhenReportsKeepChanging(bool retry,int budget,int stored)
    {
        var clock=new TimerClock(now);
        var file=new NightFile(Report);
        Write(TrxExample.Make(now).First);
        int calls=0;
        var states=new List<PullState>();
        await file.Run((ct,frame)=>{
            Assert.NotNull(frame);
            Assert.Equal(file.Count+1,frame.Number);
            calls++;
            Assert.True(calls<=budget);
            if(retry && calls%2==1)return Task.FromResult(PullState.TemporaryFailure);
            Write(TrxExample.Make(clock.GetUtcNow(),frame.Number%2==1?1:3).Retry);
            return Task.FromResult(frame.Number==1?PullState.Baseline:PullState.Delivered);
        },(s,n)=>states.Add(s),clock,default);
        Assert.Equal(budget,calls);
        Assert.Equal(stored,file.Count);
        Assert.Equal(PullState.Finished,states.Last());
    }

    [Fact]
    public async Task OneStableResultStaysLocalUntilTheEightHourDeadline()
    {
        var clock=new TimerClock(now);
        var file=new NightFile(Report);
        Write(TrxExample.Make(now).First);
        int calls=0;
        var states=new List<PullState>();
        clock.Tick=i=>{if(i==2)clock.Elapsed+=(long)TimeSpan.FromHours(7.98).TotalMilliseconds;};
        await file.Run((ct,f)=>{
            Assert.Equal(1,++calls);
            return Task.FromResult(PullState.Baseline);
        },(s,n)=>states.Add(s),clock,default);
        Assert.Equal(1,calls);
        Assert.InRange(clock.Elapsed, (long)(NightFile.Duration-BoxLink.Timeout-NightFile.Poll).TotalMilliseconds,
            (long)NightFile.Duration.TotalMilliseconds);
        Assert.Equal(PullState.Finished,states.Last());
    }

    [Fact]
    public async Task StoppingDuringLocalWaitMakesNoCall()
    {
        using var stop=new CancellationTokenSource();
        var file=new NightFile(Report);
        var clock=new TimerClock(now){Tick=_=>stop.Cancel()};
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>file.Run((_,_)=>throw new InvalidOperationException(),
            (_,_)=>{},clock,stop.Token));
    }

    [Fact]
    public async Task NoBaselineAcknowledgementCanClearAnIssueOrStandInForALaterReceipt()
    {
        var target=BoxLinkTests.Target;
        var desk=new DeskMailbox(root);
        var record=desk.Deliver(Wire.Read<Receipt>(BoxLinkTests.Night()),DateTimeOffset.UtcNow);
        var link=new BoxLink(target,desk,(a,n,t)=>Task.FromResult(Encoding.UTF8.GetBytes(BoxLinkTests.Info)),
            TimeProvider.System,new NightFile(Report),(a,n,t,data)=>Task.FromResult("trasto-box/v1 baseline\n"u8.ToArray()));
        var item=new NightFrame(Guid.NewGuid().ToString("N"),1,Wire.Stamp(now.AddMinutes(-1)),"011");
        Assert.Equal(PullState.Baseline,await link.Pull(default,item));
        Assert.Equal(PullState.InvalidReceipt,await link.Pull(default,item with{Number=2}));
        Assert.Equal(record.Ticket,Assert.Single(desk.List(DateTimeOffset.UtcNow,out _)).Ticket);
    }
}
