using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Trasto.Local;

// An opt-in finite measurement of one headless watcher. Does not read the user's
// project, settings, hook inbox or running desktop. All inputs are generated here.
internal static class FollowBench
{
    internal static async Task<int> Run()
    {
        if (!File.Exists("tools/Trasto.FollowLab/FollowBench.cs") || !File.Exists("Trasto.slnx")) return 2;
        string folder=Path.GetFullPath(Path.Combine("artifacts","watch-"+Guid.NewGuid().ToString("N")[..10]));
        if (Directory.Exists(folder)) return 3;
        Directory.CreateDirectory(folder);
        Console.WriteLine(Path.GetRelativePath(Directory.GetCurrentDirectory(),folder));
        const int seconds=600, cases=1000;
        var start=DateTimeOffset.UtcNow.AddMinutes(-60);
        string watched=Path.Combine(folder,"suite.trx");
        int number=0;
        void Save(int failure)
        {
            string stamp=start.AddSeconds(number++).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture);
            int errors=failure==0 ? 0:1;
            var xml=new StringBuilder($"""
                <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                <Times start="{stamp}" finish="{stamp}" />
                <Results>
                """);
            for (int i=1;i<=cases;i++) xml.Append($"""
                <UnitTestResult testName="Test.Only{i}" testId="d0c0cafe-cc11-4024-8ffe-{i:D12}" outcome="{(i==failure?"Failed":"Passed")}"/>
                """);
            xml.Append($"""
                </Results>
                <ResultSummary outcome="{(errors==0?"Completed":"Failed")}">
                  <Counters total="{cases}" executed="{cases}" passed="{cases-errors}" failed="{errors}" />
                </ResultSummary>
                </TestRun>
                """);
            string staging=Path.Combine(folder,"next.tmp");
            File.WriteAllText(staging,xml.ToString());
            File.Move(staging,watched,true);
        }
        Save(1);
        using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(13));
        var events=Channel.CreateUnbounded<FollowReading>();
        using var follow=new ReportFollow(watched,r=>events.Writer.TryWrite(r.Current),TimeSpan.FromSeconds(seconds+75));
        async Task<FollowReading> Next()
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            return await events.Reader.ReadAsync(timeout.Token);
        }
        var initial=await Next();
        if (initial.Last?.Run.Total!=cases || initial.Last.Pending!=0) return 4;
        using var process=Process.GetCurrentProcess();
        process.Refresh();
        var latency=new List<double>();
        int warnings=0;
        async Task Round(int failure,bool wake)
        {
            long clock=Stopwatch.GetTimestamp();
            Save(failure);
            var view=await Next();
            latency.Add(Stopwatch.GetElapsedTime(clock).TotalMilliseconds);
            if (view.Last?.Run.Finished!=start.AddSeconds(number-1).AddTicks(-start.Ticks%TimeSpan.TicksPerSecond)
                || view.Waiting(DateTimeOffset.UtcNow)!=wake) throw new InvalidDataException("Unexpected notification");
            if (wake)
            {
                warnings++;
                if (!follow.Mark(view.Last.Run.Finished,false)) throw new InvalidDataException();
            }
            if (failure==0 && view.Last.Pending!=0) throw new InvalidDataException("Missed a fix");
        }
        for (int i=2;i<=5;i++)
        {
            await Round(i,true);
            await Round(i,false);
            await Round(0,false);
        }
        // Replace a different filename in the same folder. It must not be read.
        string other=Path.Combine(folder,"unrelated.trx");
        for (int i=0;i<24;i++) File.WriteAllText(other,"Not a report.");
        await Task.Delay(TimeSpan.FromSeconds(8),limit.Token);
        if (events.Reader.TryPeek(out _)) return 5;
        process.Refresh();
        long bytes=process.PrivateMemorySize64;
        long allocated=GC.GetTotalAllocatedBytes();
        var cpu=process.TotalProcessorTime;
        long began=Stopwatch.GetTimestamp();
        Console.WriteLine("Idle interval started");
        await Task.Delay(TimeSpan.FromSeconds(seconds),limit.Token);
        process.Refresh();
        var elapsed=Stopwatch.GetElapsedTime(began);
        var used=process.TotalProcessorTime-cpu;
        long after=process.PrivateMemorySize64;
        long delta=GC.GetTotalAllocatedBytes()-allocated;
        if (events.Reader.TryPeek(out _)) return 6;
        await Round(17,true);
        await Round(0,false);
        if (follow.Current.Last?.Pending!=0 || warnings!=5) return 7;
        latency.Sort();
        var record=new
        {
            sample=true,scope="one-watcher-no-windows-no-hooks",cases,observedUpdates=latency.Count,warnings,
            unrelatedWrites=24,otherCallbacks=0,idleSeconds=elapsed.TotalSeconds,idleCpuMs=used.TotalMilliseconds,
            idlePercentOfOneCore=100*used.TotalSeconds/elapsed.TotalSeconds,
            privateBytesStart=bytes,privateBytesEnd=after,allocatedDuringIdle=delta,
            medianMs=(latency[(latency.Count-1)/2]+latency[latency.Count/2])/2,
            upperMiddleMs=latency[latency.Count/2],maxMs=latency[^1],sortedMs=latency,pendingOnExit=0
        };
        string json=JsonSerializer.Serialize(record,JsonSerializerOptions.Web);
        File.WriteAllText(Path.Combine(folder,"result.json"),json+Environment.NewLine);
        Console.WriteLine(json);
        return 0;
    }
}
