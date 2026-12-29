using System.Xml;
using Trasto.Decisions;
using Trasto.Engine;

namespace Trasto.Pet;

// One file, one in-memory suite mapping, no folder scans or idle cloud polling.
// The runner owns execution. Trasto never executes project code or a file command.
internal sealed class NightFile(string path,Action? onDuplicate=null)
{
    internal static readonly TimeSpan Duration=TimeSpan.FromHours(8);
    internal static readonly TimeSpan Poll=TimeSpan.FromSeconds(2);
    internal const int AttemptLimit=16;
    readonly string series=Guid.NewGuid().ToString("N");
    readonly PrivateTestOrder order=new();
    NightFrame? accepted;
    bool duplicate;
    (DateTime Write,long Size)? last,settling;
    internal int Count=>accepted?.Number??0;

    static (DateTime Write,long Size) Stamp(string file)
    {
        var info=new FileInfo(file);
        if(!info.Extension.Equals(".trx",StringComparison.OrdinalIgnoreCase) || info.LinkTarget!=null ||
           (info.Attributes&FileAttributes.ReparsePoint)!=0 || info.Length is <=0 or > 16*1024*1024)
            throw new InvalidDataException();
        return(info.LastWriteTimeUtc,info.Length);
    }

    internal NightFrame? Read(DateTimeOffset now)
    {
        var stamp=Stamp(path);
        if(last==stamp){settling=null;return null;}
        if(settling!=stamp){settling=stamp;return null;}
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        var sample=TrxSample.Read(input,now);
        if(Stamp(path)!=stamp){settling=null;return null;}
        string time=Wire.Stamp(sample.Counts.Finished);
        if(!Wire.Fresh(time,now))throw new InvalidDataException();
        var frame=new NightFrame(series,Count+1,time,order.Encode(sample));
        if(accepted!=null)
        {
            if(string.CompareOrdinal(frame.Finished,accepted.Finished)<0 ||
                frame.Finished==accepted.Finished && frame.Results!=accepted.Results)
                throw new InvalidDataException();
            // The same pass/fail pattern, even on a fresh rerun, needs no Box traffic.
            if(frame.Results==accepted.Results){last=stamp;duplicate=true;return null;}
        }
        if(!frame.Valid(now))throw new InvalidDataException();
        return frame;
    }

    internal async Task Run(Func<CancellationToken,NightFrame?,Task<PullState>> pull,
        Action<PullState,int> progress,TimeProvider clock,CancellationToken stop)
    {
        var start=clock.GetTimestamp();
        var end=clock.GetUtcNow()+Duration;
        bool Fits(TimeSpan delay)=>clock.GetElapsedTime(start)+delay+BoxLink.Timeout<=Duration &&
            clock.GetUtcNow()+delay+BoxLink.Timeout<=end;
        int attempts=0,invalid=0;
        progress(PullState.WaitingReport,0);
        while(Count<NightFrame.Maximum && attempts<AttemptLimit && Fits(Poll))
        {
            stop.ThrowIfCancellationRequested();
            NightFrame? frame;
            try
            {
                frame=Read(clock.GetUtcNow());
                invalid=0;
            }
            catch(Exception e) when(DeskMailbox.StorageFault(e) || e is XmlException)
            {
                // Incomplete writes are local only. A persistent mismatch stays unconfirmed.
                if(++invalid==3)progress(PullState.ReportMismatch,attempts);
                await Task.Delay(Poll,clock,stop).ConfigureAwait(false);
                continue;
            }
            if(duplicate){duplicate=false;onDuplicate?.Invoke();}
            if(frame!=null)
            {
                int failures=0;
                while(true)
                {
                    stop.ThrowIfCancellationRequested();
                    if(attempts==AttemptLimit || !Fits(TimeSpan.Zero))
                    {progress(PullState.Finished,attempts);return;}
                    progress(PullState.Checking,++attempts);
                    var state=await pull(stop,frame).ConfigureAwait(false);
                    stop.ThrowIfCancellationRequested();
                    if(state==PullState.TemporaryFailure && attempts<AttemptLimit &&
                       failures<3 && Fits(BoxLink.Backoff(failures+1)))
                    {
                        progress(PullState.Retrying,attempts+1);
                        await Task.Delay(BoxLink.Backoff(++failures),clock,stop).ConfigureAwait(false);
                        continue;
                    }
                    if(state is not (PullState.Baseline or PullState.Delivered))
                    {progress(state,attempts);return;}
                    accepted=frame;
                    last=settling;
                    progress(state,attempts);
                    break;
                }
            }
            await Task.Delay(Poll,clock,stop).ConfigureAwait(false);
        }
        progress(PullState.Finished,attempts);
    }
}
