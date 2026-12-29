using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Trasto.Local;
using Trasto.Decisions;
using Xunit;

namespace Trasto.Tests;

public sealed class SeriesTests : IDisposable
{
    readonly string folder=Directory.CreateTempSubdirectory("trasto-series-").FullName;
    readonly DateTimeOffset now=DateTimeOffset.UtcNow;
    string Watched=>Path.Combine(folder,"suite 1.trx");

    string Report(int mask,int order,int salt=0,bool reversed=false)
    {
        int n=(int)BitOperations.PopCount((uint)mask);
        string at=now.AddMinutes(order-60).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
            System.Globalization.CultureInfo.InvariantCulture);
        string rows=string.Concat(Enumerable.Range(0,4).Select(k=>
        {
            int i=reversed ? 3-k:k;
            return $"""
                <UnitTestResult testName="PRIVATE.{i}(do-not-store)" testId="d0c0cafe-cc11-4024-8ffe-{salt+1+i:D12}" outcome="{(((mask>>i)&1)==1?"Failed":"Passed")}"/>
                """;
        }));
        return $"""
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
            <Times start="{at}" finish="{at}" />
            <Results>{rows}</Results>
            <ResultSummary outcome="{(n==0?"Completed":"Failed")}">
              <Counters total="4" executed="4" passed="{4-n}" failed="{n}" />
              <Output><StdOut>DO NOT STORE</StdOut></Output>
            </ResultSummary>
            </TestRun>
            """;
    }

    TrxSample Sample(int mask,int order,int salt=0,bool reversed=false)
    {
        using var buffer=new MemoryStream(Encoding.UTF8.GetBytes(Report(mask,order,salt,reversed)));
        return TrxSample.Read(buffer,now);
    }

    [Fact]
    public async Task AnUnfinishedWriteCanBeSupersededWithoutRevivingTheWrongAlert()
    {
        File.WriteAllText(Watched,Report(0,1));
        var events=Channel.CreateUnbounded<FollowReading>();
        using var follow=new ReportFollow(Watched,f=>events.Writer.TryWrite(f.Current));
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        async Task<FollowReading> Until(int n)
        {
            while(true)
            {
                var update=await events.Reader.ReadAsync(timeout.Token);
                if (update.Status==ReportStatus.Valid && update.Last?.Runs==n) return update;
            }
        }
        void Replace(string text)
        {
            var temp=Path.Combine(folder,"writing.tmp");
            File.WriteAllText(temp,text);
            File.Move(temp,Watched,true);
        }
        await Until(1);
        Replace(Report(1,2));
        var first=await Until(2);
        Assert.True(first.Waiting(now));
        Assert.True(follow.Mark(first.Last!.Run.Finished,false));
        // A writer may truncate first, wait through a retry, then rename in a batch.
        Replace("<not-finished>");
        await Task.Delay(475,timeout.Token);
        Assert.False(follow.Mark(first.Last.Run.Finished,true));
        for(int i=0;i<20;i++) Replace("<writing>");
        Replace(Report(2,3));
        var second=await Until(3);
        Assert.True(second.Waiting(now));
        Assert.Equal(1,second.Last!.Pending);
        Assert.Equal(new FailureDelta(1,0,1),second.Last.Change!.Changes);
        Assert.False(follow.Mark(first.Last.Run.Finished,true));
        for(int i=0;i<24;i++) follow.Recheck();
        Replace(Report(0,4));
        var fixedRun=await Until(4);
        Assert.Equal(0,fixedRun.Last!.Pending);
        Assert.False(fixedRun.Waiting(now));
        Assert.Equal(4,follow.Current.Last!.Runs);
    }

    [Fact]
    public void ThreeRunsWithUnreadShownOrReadAlertsMatchAnIndependentBitModel()
    {
        static int Bits(int value)=>(int)BitOperations.PopCount((uint)value);
        int[] all=Enumerable.Range(0,16).ToArray();
        var reports=Enumerable.Range(0,3).Select(t=>all.Select(m=>Sample(m,t,reversed:t==1)).ToArray()).ToArray();
        foreach (var a in all)
        foreach (var b in all)
        foreach (var c in all)
        for (int action=0;action<3;action++)
        {
            var series=new TrxSeries(reports[0][a]);
            Assert.False(series.View.ShouldNotify);
            Assert.Equal(SeriesStep.Updated,series.Update(reports[1][b]));
            int fresh=b & ~a;
            Assert.Equal(Bits(fresh),series.View.Pending);
            var prior=series.View.Run.Finished;
            if (action!=0) Assert.True(series.Mark(prior,action==2));
            Assert.Equal(SeriesStep.Updated,series.Update(reports[2][c]));
            int unread=(action==2 ? 0 : fresh & c) | (c & ~b);
            int offered=action==1 ? fresh & c : 0;
            Assert.Equal(Bits(unread),series.View.Pending);
            Assert.Equal((unread & ~offered)!=0,series.View.ShouldNotify);
            var retained=series.View;
            Assert.False(series.Mark(prior,true));
            Assert.Equal(retained,series.View);
            Assert.Equal(3,series.View.Runs);
        }
    }

    [Fact]
    public void NeverTrustAReplacedSeriesJustBecauseTheCountLooksBetter()
    {
        var series=new TrxSeries(Sample(4,1));
        series.Update(Sample(1,2));
        var alert=series.View;
        Assert.True(alert.ShouldNotify);
        Assert.Equal(new FailureDelta(1,0,1),alert.Change!.Changes);
        Assert.Equal(SeriesStep.Mismatch,series.Update(Sample(0,3,1)));
        Assert.Equal(SeriesStep.InvalidOrder,series.Update(Sample(0,1)));
        Assert.Equal(SeriesStep.Conflict,series.Update(Sample(4,2)));
        Assert.Equal(SeriesStep.Duplicate,series.Update(Sample(1,2,reversed:true)));
        Assert.Equal(alert,series.View);
        Assert.Equal(SeriesStep.Updated,series.Update(Sample(1,3)));
        Assert.Equal(alert.Change,series.View.Change);
        Assert.True(series.View.ShouldNotify);
        series.Update(Sample(0,4));
        Assert.False(series.View.ShouldNotify);
        Assert.Equal(0,series.View.Pending);
        series.Update(Sample(1,5));
        Assert.True(series.View.ShouldNotify);
        string projection=JsonSerializer.Serialize(new{series.View,Sample=Sample(1,2)});
        foreach(var word in new[]{"PRIVATE","d0c0cafe","DO NOT","store","Cases"})
            Assert.DoesNotContain(word,projection);
    }

    [Theory]
    [InlineData("Demo.Cart.Reprices(email:private@example.test, id:54)","Reprices")]
    [InlineData("Cart.Keeps_The_Price_1","Keeps_The_Price_1")]
    [InlineData("Cart._Smoke","_Smoke")]
    [InlineData("custom display name",null)]
    [InlineData("Cart.12345",null)]
    [InlineData("Cart.Test Name",null)]
    [InlineData("Cart.hello@private.invalid",null)]
    [InlineData("Cart.Path/Detail",null)]
    [InlineData("Cart..Test",null)]
    [InlineData("Cart.Ángulo",null)]
    [InlineData("Cart.Method\u202eFoo",null)]
    public void AOneShotHintChecksTheEntireSameRunAndDropsParameters(string name,string? expected)
    {
        var series=new TrxSeries(Sample(1,1));
        series.Update(Sample(3,2));
        var view=series.View;
        var hint=series.PrepareHint(view.Run.Finished);
        Assert.NotNull(hint);
        Assert.Null(series.PrepareHint(view.Run.Finished.AddSeconds(-1)));
        string actual=Report(3,2).Replace("PRIVATE.1(do-not-store)",name);
        using var buffer=new MemoryStream(Encoding.UTF8.GetBytes(actual));
        Assert.Equal(expected,hint.Read(buffer,now));
        using var conflicting=new MemoryStream(Encoding.UTF8.GetBytes(Report(6,2).Replace("PRIVATE.1(do-not-store)",name)));
        Assert.Null(hint.Read(conflicting,now));
        buffer.Position=0;
        Assert.Null(hint.Read(buffer,now.AddDays(1)));
        Assert.Equal(view,series.View);
        Assert.DoesNotContain("private",JsonSerializer.Serialize(series),StringComparison.OrdinalIgnoreCase);
        series.Update(Sample(0,3));
        Assert.Null(series.PrepareHint(series.View.Run.Finished));
    }

    [Fact]
    public void FollowOnlyAcceptsARegularLocalRecentFileWithStableIds()
    {
        foreach(var file in new[]{"suite.trx","//remote.invalid/s.trx",Path.Combine(folder,"suite.xml")})
            Assert.Equal(ReportStatus.Unreadable,ReportFollow.Read(file).Status);
        File.WriteAllText(Watched,Report(1,-1440));
        Assert.Equal(ReportStatus.Outdated,ReportFollow.Read(Watched).Status);
        File.WriteAllText(Watched,Report(1,1).Replace("000000000001","000000000002"));
        Assert.Equal(ReportStatus.Unreadable,ReportFollow.Read(Watched).Status);
        File.WriteAllText(Watched,Report(1,1));
        using(var large=File.OpenWrite(Watched))large.SetLength(16*1024*1024+1);
        Assert.Throws<InvalidDataException>(()=>new ReportFollow(Watched,_=>{}));
    }

    [Fact]
    public async Task WatchATempReportThroughReplacementPartialWriteMismatchAndRepair()
    {
        File.WriteAllText(Watched,Report(1,1));
        var messages=Channel.CreateUnbounded<FollowReading>();
        using var watch=new ReportFollow(Watched,f=>messages.Writer.TryWrite(f.Current));
        async Task<FollowReading> Take(Func<FollowReading,bool> accept)
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while(true)
            {
                var msg=await messages.Reader.ReadAsync(timeout.Token);
                if (accept(msg)) return msg;
            }
        }
        void Replace(string xml)
        {
            string temp=Path.Combine(folder,"writing.tmp");
            File.WriteAllText(temp,xml);
            File.Move(temp,Watched,true);
        }
        var baseline=await Take(r=>r.Status==ReportStatus.Valid);
        Assert.False(baseline.Waiting(now));
        string neighbour=Path.Combine(folder,"other.trx");
        File.WriteAllText(neighbour,Report(15,9));
        await Task.Delay(600);
        Assert.False(messages.Reader.TryRead(out _));
        File.WriteAllText(Watched,"<unfinished");
        await Task.Delay(75);
        Replace(Report(2,2));
        var red=await Take(r=>r.Last?.Runs==2);
        Assert.True(red.Waiting(now));
        Assert.Null(watch.ReadHint(red.Last!.Run.Finished.AddMinutes(-1)));
        Assert.Null(watch.ReadHint(red.Last.Run.Finished)); // The fixture uses a numeric display name.
        Assert.True(watch.Mark(red.Last.Run.Finished,false));
        Assert.Equal(1,watch.Current.Last!.Pending);
        Assert.False(watch.Current.Waiting(now));
        Replace(Report(0,3,50));
        var changed=await Take(r=>r.Status==ReportStatus.Mismatch);
        Assert.Equal(1,changed.Last!.Pending);
        Assert.False(watch.Mark(red.Last.Run.Finished,true));
        File.Delete(Watched);
        var gone=await Take(r=>r.Status==ReportStatus.Missing);
        Assert.Equal(1,gone.Last!.Pending);
        Replace(Report(0,4));
        var recovered=await Take(r=>r.Last?.Runs==3);
        Assert.Equal(0,recovered.Last!.Pending);
        Assert.False(recovered.Waiting(now));
        watch.Dispose();
        Assert.Null(watch.Current.Last);
        Assert.Equal(2,Directory.GetFiles(folder).Length);
        Assert.Equal(Report(0,4),File.ReadAllText(Watched));
        Assert.Equal(Report(15,9),File.ReadAllText(neighbour));
    }

    [Fact]
    public async Task ExpirationDropsStateAndCannotBeRenewedByWriting()
    {
        File.WriteAllText(Watched,Report(0,1));
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch=new ReportFollow(Watched,f=>{if(f.Current.Last==null) done.TrySetResult();},
            TimeSpan.FromMilliseconds(260));
        await done.Task.WaitAsync(TimeSpan.FromSeconds(6));
        watch.Recheck();
        File.WriteAllText(Watched,Report(1,2));
        Assert.Null(watch.Current.Last);
        Assert.Equal(ReportStatus.Outdated,watch.Current.Status);
        Assert.Equal([Watched],Directory.GetFiles(folder));
    }

    public void Dispose()
    {
        foreach(var item in Directory.EnumerateFiles(folder)) File.Delete(item);
        Directory.Delete(folder);
    }
}
