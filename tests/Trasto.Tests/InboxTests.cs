using System.Threading.Channels;
using Trasto.Local;
using Trasto.Decisions;
using System.Text;
using Xunit;

namespace Trasto.Tests;

public sealed class InboxTests : IDisposable
{
    readonly string directory = Directory.CreateTempSubdirectory("trasto-inbox-").FullName;
    readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    readonly string sample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "failures.trx"));
    string PathToReport => Path.Combine(directory, Inbox.Name);

    [Fact]
    public void DoesNotLoseSecondRunInSameSecondOrRepeatAfterRestart()
    {
        var item = new LocalRun(now.AddSeconds(-1), 40, 38);
        var reading = new Reading(ReportStatus.Valid, item);
        var state = new Briefing(directory);
        state.Update(reading);
        Assert.Equal(item, state.Pending(now));
        state.Acknowledge(item);
        Assert.True(state.Saved);
        state.Update(reading);
        Assert.Null(state.Pending(now));
        var restarted = new Briefing(directory);
        restarted.Update(reading);
        Assert.Null(restarted.Pending(now));
        var later = item with { Finished = item.Finished.AddTicks(1) };
        restarted.Update(reading with { Run = later });
        Assert.Equal(later, restarted.Pending(now));
        Assert.Equal(item.Finished.UtcTicks.ToString(), File.ReadAllText(Path.Combine(directory, "visto.local.txt")));
    }

    [Fact]
    public void FixedBeforeUnlockRetiresTheAlertAndPreventsRollback()
    {
        var state = new Briefing(directory);
        var red = new Reading(ReportStatus.Valid, new(now.AddMinutes(-9), 40, 38));
        state.Update(red);
        Assert.NotNull(state.Pending(now));
        state.Update(new(ReportStatus.Valid, new(now.AddMinutes(-1), 40, 40)));
        Assert.Null(state.Pending(now));
        var restarted = new Briefing(directory);
        restarted.Update(red);
        Assert.Equal(ReportStatus.Outdated, restarted.Current.Status);
        Assert.Null(restarted.Pending(now));
    }

    [Fact]
    public void ConflictsAndInvalidReportsSuppressPendingAlerts()
    {
        var state = new Briefing(directory);
        var run = new LocalRun(now, 2, 1);
        state.Update(new(ReportStatus.Valid, run));
        state.Update(new(ReportStatus.Valid, run with { Passed = 2 }));
        Assert.Equal(ReportStatus.Conflict, state.Current.Status);
        Assert.Null(state.Pending(now));
        state.Update(new(ReportStatus.Unreadable));
        Assert.Null(state.Current.Run);
        Assert.Null(state.Pending(now));
    }

    [Fact]
    public void OldRunIsAvailableOnDemandOnly()
    {
        var state = new Briefing(directory);
        state.Update(new(ReportStatus.Valid, new(now.AddDays(-1), 1, 0)));
        Assert.Null(state.Pending(now));
        Assert.Equal(1, state.Current.Run!.Failed);
    }

    [Fact]
    public void FalseAllClearIsImpossibleFromPartialFile()
    {
        File.WriteAllText(PathToReport, sample[..100]);
        Assert.Equal(ReportStatus.Unreadable, Inbox.Read(PathToReport).Status);
    }

    [Fact]
    public async Task WatcherSeesOnlyTheNamedReportAcrossWritesAndAtomicReplacement()
    {
        var queue = Channel.CreateUnbounded<Reading>();
        using var inbox = new Inbox(directory, reading => queue.Writer.TryWrite(reading));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        async Task<Reading> Next() => await queue.Reader.ReadAsync(deadline.Token);

        Assert.Equal(ReportStatus.Missing, (await Next()).Status);
        File.WriteAllText(Path.Combine(directory, "other.trx"), sample);
        await Task.Delay(500, deadline.Token);
        Assert.False(queue.Reader.TryRead(out _));
        File.WriteAllText(PathToReport, sample[..100]);
        await Task.Delay(400, deadline.Token);
        File.AppendAllText(PathToReport, sample[100..]);
        Assert.Equal(2, (await Next()).Run!.Failed);
        var tmp = Path.Combine(directory, "next.tmp");
        File.WriteAllText(tmp, sample.Replace("08:30:00", "08:30:00.1234567")
            .Replace("outcome=\"Failed\"", "outcome=\"Passed\"")
            .Replace("passed=\"38\" failed=\"2\"", "passed=\"40\" failed=\"0\""));
        File.Move(tmp, PathToReport, true);
        Assert.Equal(0, (await Next()).Run!.Failed);
        File.Delete(PathToReport);
        Assert.Equal(ReportStatus.Missing, (await Next()).Status);
    }

    [Fact]
    public void PairRequiresAValidBaselineAndMatchingIdsInIncreasingOrder()
    {
        var baseline=Path.Combine(directory, Inbox.Baseline);
        var pair=TrxExample.Make(now);
        File.WriteAllBytes(PathToReport,pair.Retry);
        Assert.Null(Inbox.Read(PathToReport).Run!.Pair);
        File.WriteAllBytes(baseline,pair.First);
        var input=Inbox.Read(PathToReport);
        Assert.Equal(ReportStatus.Valid,input.Status);
        Assert.Equal(new FailureDelta(1,0,1),input.Run!.Pair!.Changes);
        Assert.Equal(1,input.Run.Failed);
        var hold=new Briefing(directory);
        hold.Update(input);
        Assert.NotNull(hold.Pending(now));
        Assert.Null(hold.Pending(now.AddHours(24).AddMinutes(-4)));
        File.WriteAllBytes(baseline,pair.Retry);
        Assert.Equal(ReportStatus.Mismatch, Inbox.Read(PathToReport).Status);
        File.WriteAllText(baseline,Encoding.UTF8.GetString(pair.First).Replace("47ec00000003","47ec00000009"));
        Assert.Equal(ReportStatus.Mismatch, Inbox.Read(PathToReport).Status);
        File.WriteAllBytes(baseline,TrxExample.Make(now.AddDays(-1)).First);
        Assert.Equal(ReportStatus.StalePair,Inbox.Read(PathToReport).Status);
        File.WriteAllBytes(baseline,pair.First[..25]);
        Assert.Equal(ReportStatus.Mismatch,Inbox.Read(PathToReport).Status);
        Assert.Equal(ReportStatus.Unreadable,Inbox.Read(baseline).Status);
        Assert.Equal(2,Directory.GetFiles(directory).Length);
    }

    [Fact]
    public void AHighWaterMarkSurvivesOptionalEvidenceWithoutRepeating()
    {
        var baseline=Path.Combine(directory,Inbox.Baseline);
        var pair=TrxExample.Make(now);
        File.WriteAllBytes(PathToReport,pair.Retry);
        var memory=new Briefing(directory);
        memory.Update(Inbox.Read(PathToReport));
        var entry=memory.Pending(now);
        Assert.NotNull(entry);
        memory.Acknowledge(entry);
        File.WriteAllBytes(baseline,pair.First);
        var full=Inbox.Read(PathToReport);
        memory.Update(full);
        Assert.Equal(new FailureDelta(1,0,1),memory.Current.Run!.Pair!.Changes);
        Assert.Null(memory.Pending(now));
        var run=full.Run!;
        memory.Update(full with { Run=run with { Pair=run.Pair! with { Changes=new(0,1,0) } } });
        Assert.Equal(ReportStatus.Conflict,memory.Current.Status);
        File.Delete(baseline);
        memory.Update(Inbox.Read(PathToReport));
        Assert.Null(memory.Current.Run!.Pair);
        Assert.Null(memory.Pending(now));
        Assert.Equal(entry.Finished.UtcTicks.ToString(),File.ReadAllText(Path.Combine(directory,"visto.local.txt")));
    }

    [Fact]
    public async Task WatcherPairsOnlyTheTwoFixedNamesAndHandlesAtomicReplacement()
    {
        var changes=Channel.CreateUnbounded<Reading>();
        using var inbox=new Inbox(directory,e=>changes.Writer.TryWrite(e));
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        async Task<Reading> Next(Func<Reading,bool> accept)
        {
            while(true)
            {
                var update=await changes.Reader.ReadAsync(limit.Token);
                if (accept(update)) return update;
            }
        }
        await Next(item=>item.Status==ReportStatus.Missing);
        var a=TrxExample.Make(now.AddMinutes(-1));
        var b=TrxExample.Make(now);
        string first=Path.Combine(directory,Inbox.Baseline);
        File.WriteAllBytes(PathToReport,b.Retry);
        await Next(x=>x.Run is { Pair:null });
        File.WriteAllBytes(first,a.First);
        var seed=await Next(x=>x.Run?.Pair!=null);
        Assert.Equal(new FailureDelta(1,0,1),seed.Run!.Pair!.Changes);
        string temp=Path.Combine(directory,"write.tmp");
        File.WriteAllBytes(temp,a.Retry);
        File.Move(temp,first,true);
        await Next(x=>x.Run?.Pair?.Changes==new FailureDelta(0,1,0));
        File.Delete(first);
        await Next(x=>x.Run is { Pair:null });
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
