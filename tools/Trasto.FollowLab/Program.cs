using System.Text.Json;
using System.Threading.Channels;
using Trasto.Local;

// This optional lab is invoked by tools/real-runs.mjs --watch in its disposable sample
// project. The only possible input is the live TRX in that project. No desktop required.
if (args is ["--measure"]) return await FollowBench.Run();
var root=new DirectoryInfo(Directory.GetCurrentDirectory());
if (args.Length!=0 || !root.Name.StartsWith("runner-",StringComparison.Ordinal) ||
    root.Parent?.Name!="artifacts" || !File.Exists("Cart.Tests.csproj")) return 2;
var updates=Channel.CreateUnbounded<FollowReading>();
using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(4));
using var watch=new ReportFollow(Path.GetFullPath("private/live.trx"),w=>updates.Writer.TryWrite(w.Current));
int step=0;
try
{
    while (step<4)
    {
        var next=await updates.Reader.ReadAsync(deadline.Token);
        if (!next.IsCurrent(DateTimeOffset.UtcNow) || next.Last is not { } latest || latest.Runs<=step)
            continue;
        step++;
        if (latest.Runs!=step || latest.Run.Total!=3 || latest.Run.Passed!=new[]{1,2,2,3}[step-1])
            return 3;
        bool nudge=next.Waiting(DateTimeOffset.UtcNow);
        if (nudge!=(step==3) || latest.Pending!=(step==3?1:0)) return 4;
        if (nudge)
        {
            if (latest.Change?.Changes is not { Recovered:1,Persistent:0,Regressions:1 }) return 5;
            // Exercise the same explicit click as the user, privately. Emit only a Boolean.
            if (watch.ReadHint(latest.Run.Finished)!="Private_name_never_leaves_first_month") return 8;
            if (!watch.Mark(latest.Run.Finished,false) || watch.Current.Last is not { Pending:1,ShouldNotify:false })
                return 6;
        }
        Console.WriteLine(JsonSerializer.Serialize(new{step,passed=latest.Run.Passed,
            decision=nudge ? "notify" : step==4 ? "withdraw" : step==1 ? "baseline" : "quiet",
            pending=watch.Current.Last!.Pending,hintChecked=nudge}));
    }
    return 0;
}
catch (OperationCanceledException) { return 7; }
