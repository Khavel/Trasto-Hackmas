using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Trasto.Engine;

namespace Trasto.Pet;

// The desktop needs four public selectors, never a Box login or a shell command.
// The profile is read once per explicit session. Replacing it cannot retarget a running watch.
internal sealed record BoxTarget(string Organization,string Sprite,string AgentSha256,string GatewaySha256)
{
    internal const string FileName="box-watch.local.json";
    static bool Slug(string? s)=>s!=null && Regex.IsMatch(s,@"\A[a-z0-9][a-z0-9-]{0,62}\z");
    static bool Hash(string? s)=>s!=null && Regex.IsMatch(s,@"\A[0-9a-fA-F]{64}\z");
    internal bool Valid=>Slug(Organization) && Slug(Sprite) && Hash(AgentSha256) && Hash(GatewaySha256);

    internal static BoxTarget? Read(string root)
    {
        try
        {
            var file=new FileInfo(Path.Combine(root,FileName));
            if(!file.Exists || file.Length is <=0 or >2048 || file.LinkTarget!=null)return null;
            using var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.Read);
            Span<byte> data=stackalloc byte[2049];
            int n=stream.ReadAtLeast(data,data.Length,false);
            if(n>=data.Length)return null;
            var target=Wire.Read<BoxTarget>(data[..n]);
            return target.Valid?target:null;
        }
        catch(Exception ex) when(DeskMailbox.StorageFault(ex)){return null;}
    }

    internal string[] Inspect=>["sprites","api","--org",Organization,"/v1/sprites/"+Sprite,
        "-H","Sprites-Api-Version: 2026-12-01","--max-time","12"];
    internal string[] Execute=>["sprites","exec","--org",Organization,"--sprite",Sprite,
        "--no-stdin","--no-port-forward","--timeout","35s","--","env","TRASTO_BOX_STATUS=1","sh","/home/sprite/trasto-watch/box-watch.sh",
        AgentSha256.ToLowerInvariant(),GatewaySha256.ToLowerInvariant()];

    internal string[] Arrival=>["sprites","exec","--org",Organization,"--sprite",Sprite,
        "--stdin","--no-port-forward","--timeout","35s","--","env","TRASTO_BOX_STATUS=1","TRASTO_BOX_MODE=overnight",
        "sh","/home/sprite/trasto-watch/box-watch.sh",AgentSha256.ToLowerInvariant(),GatewaySha256.ToLowerInvariant()];

    internal bool Accepts(ReadOnlyMemory<byte> data)
    {
        try
        {
            using var doc=JsonDocument.Parse(data,new JsonDocumentOptions{MaxDepth=20,AllowDuplicateProperties=false});
            var info=doc.RootElement;
            var cost=info.GetProperty("spend_limit");
            var config=info.GetProperty("config");
            var labels=info.GetProperty("labels").EnumerateArray().Select(e=>e.GetString()).ToArray();
            return info.GetProperty("name").GetString()==Sprite && info.GetProperty("backend").GetString()=="sprites_2"
                && info.GetProperty("url_settings").GetProperty("auth").GetString()=="sprite"
                && labels.Length==2 && labels.Contains("project:trasto") && labels.Contains("env:demo")
                && cost.GetProperty("amount_cents").GetInt32() is >0 and <=10 && !cost.GetProperty("reached").GetBoolean()
                && config.GetProperty("max_cpus").GetDecimal()==1 && config.GetProperty("max_ram_gb").GetDecimal()==1
                && config.GetProperty("max_disk_gb").GetDecimal() is >0 and <=100 && config.GetProperty("auto_idle").GetBoolean()
                && config.GetProperty("idle_timeout_ms").GetInt32() is >0 and <=30000;
        }
        catch(Exception e) when(e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {return false;}
    }
}

internal enum PullState
{
    Ready, Checking, Delivered, NoSetup, CannotVerify, Offline, InvalidReceipt, StoreBusy, Stopped,
    Retrying, TemporaryFailure, AccessDenied, MissingReport, TryLater, Baseline, WaitingReport, ReportMismatch, Finished
}

internal delegate Task<byte[]> FlyCall(string[] args,int limit,CancellationToken cancel);

internal static class FlyReader
{
    internal static string Executable=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".fly","bin","fly.exe");

    internal static Task<byte[]> Call(string[] args,int limit,CancellationToken cancel)=>Send(args,limit,cancel,null);

    internal static Task<byte[]> Send(string[] args,int limit,CancellationToken cancel,byte[]? input)
        =>Run(args,limit,cancel,input,null,false);

    internal static Task<byte[]> Setup(string[] args,string? folder,CancellationToken token)
        =>Run(args,256*1024,token,null,folder,true);

    static async Task<byte[]> Run(string[] args,int limit,CancellationToken cancel,byte[]? input,string? folder,bool emptyOk)
    {
        cancel.ThrowIfCancellationRequested();
        var exe=new FileInfo(Executable);
        if(!exe.Exists || exe.LinkTarget!=null)throw new FileNotFoundException();
        var start=new ProcessStartInfo(exe.FullName)
        {
            UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden,
            WorkingDirectory=folder??exe.DirectoryName!, RedirectStandardInput=true,
            RedirectStandardError=true,RedirectStandardOutput=true
        };
        start.Environment["FLY_NO_PROMPT"]="1";
        // Always use the user's local Fly login in the nominated organization.
        foreach(string key in new[]{"SPRITE_TOKEN","SPRITES_TOKEN","FLY_API_TOKEN","FLY_ACCESS_TOKEN","FLY_ORG","SPRITE_NAME"})
            start.Environment.Remove(key);
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var child=Process.Start(start)??throw new IOException();
        using var kill=cancel.Register(()=>Stop(child));
        try
        {
            var drain=child.StandardError.BaseStream.CopyToAsync(Stream.Null,cancel);
            if(input!=null)await child.StandardInput.BaseStream.WriteAsync(input,cancel).ConfigureAwait(false);
            child.StandardInput.Close();
            byte[] buffer=new byte[limit+1];
            int n=await child.StandardOutput.BaseStream.ReadAtLeastAsync(buffer,buffer.Length,false,cancel).ConfigureAwait(false);
            if(!emptyOk && n==0 || n>limit)throw new InvalidDataException();
            await child.WaitForExitAsync(cancel).ConfigureAwait(false);
            await drain.ConfigureAwait(false);
            if(child.ExitCode!=0)throw new IOException();
            return buffer[..n];
        }
        finally{Stop(child);}
    }

    static void Stop(Process child)
    {
        try{if(!child.HasExited)child.Kill(entireProcessTree:true);}
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException or AggregateException){}
    }
}

// One session belongs to one UI action. No provisioning, no prompt automation, no automatic restarts.
internal sealed class BoxLink(BoxTarget target,DeskMailbox mailbox,FlyCall call,TimeProvider clock,
    NightFile? overnight=null, Func<string[],int,CancellationToken,byte[]?,Task<byte[]>>? send=null)
{
    internal const int MaximumChecks=6;
    // Include the first long delay. The managed gateway can still return 500
    // on both short retries while renewing access.
    internal const int SingleCheckLimit=4;

    // A control line never enters the mailbox. Old scripts still emit only receipts.
    internal static PullState? Control(ReadOnlySpan<byte> data)
    {
        if(data.Length>48 || !data.StartsWith("trasto-box/v1 "u8))return null;
        if(data.EndsWith("\r\n"u8))data=data[..^2];
        else if(data.EndsWith("\n"u8))data=data[..^1];
        return System.Text.Encoding.ASCII.GetString(data) switch
        {
            "trasto-box/v1 interrupted" or "trasto-box/v1 transport-error" or
            "trasto-box/v1 http-408" or "trasto-box/v1 http-500" or "trasto-box/v1 http-502" or
            "trasto-box/v1 http-503" or "trasto-box/v1 http-504"=>PullState.TemporaryFailure,
            "trasto-box/v1 access-denied"=>PullState.AccessDenied,
            "trasto-box/v1 missing-report"=>PullState.MissingReport,
            "trasto-box/v1 retry-later"=>PullState.TryLater,
            _=>PullState.InvalidReceipt
        };
    }
    internal static readonly TimeSpan Interval=TimeSpan.FromMinutes(5);
    internal static TimeSpan Backoff(int failures)=>failures switch
    {
        1=>TimeSpan.FromSeconds(5),
        2=>TimeSpan.FromSeconds(20),
        _=>Interval
    };
    internal static readonly TimeSpan Duration=TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan Timeout=TimeSpan.FromSeconds(55);
    int running;
    internal bool Overnight=>overnight!=null;

    internal async Task<PullState> Pull(CancellationToken stop,NightFrame? frame=null)
    {
        if(!target.Valid)return PullState.NoSetup;
        long began=clock.GetTimestamp();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(Timeout);
        var token=deadline.Token;
        PullState failed=PullState.CannotVerify;
        try
        {
            token.ThrowIfCancellationRequested();
            var info=await call(target.Inspect,65536,token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if(info.Length>65536 || !target.Accepts(info) || clock.GetElapsedTime(began)>=Timeout)
                return PullState.CannotVerify;
            failed=PullState.Offline;
            var started=clock.GetUtcNow();
            var output=frame==null
                ?await call(target.Execute,Wire.DocumentLimit,token).ConfigureAwait(false)
                :await (send??FlyReader.Send)(target.Arrival,Wire.DocumentLimit,token,
                    JsonSerializer.SerializeToUtf8Bytes(frame,Wire.Strict)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            failed=PullState.InvalidReceipt;
            if(output.Length>Wire.DocumentLimit || clock.GetElapsedTime(began)>=Timeout)return failed;
            if(frame?.Number==1 && (output.AsSpan().SequenceEqual("trasto-box/v1 baseline\n"u8) ||
                output.AsSpan().SequenceEqual("trasto-box/v1 baseline\r\n"u8)))return PullState.Baseline;
            if(Control(output) is {} status)return status;
            if(frame?.Number==1)return PullState.InvalidReceipt;
            var receipt=Wire.Read<Receipt>(output);
            var now=clock.GetUtcNow();
            if(receipt is not {Source:"box",Event:"guard"} ||
                !Wire.Time(receipt.ObservedUtc,out var at) || at<started.AddSeconds(-10) || at>now ||
                now-started>Timeout || now<started)return failed;
            _=DeskRecord.From(receipt,now);
            if(frame!=null && (receipt.Night?.Lanes is not [{First.Lane:"trx",Latest:{} latest}] ||
                latest.CompletedUtc!=frame.Finished || latest.Total!=frame.Results.Length ||
                latest.Passed!=frame.Passed))return PullState.InvalidReceipt;
            token.ThrowIfCancellationRequested();
            failed=PullState.StoreBusy;
            // A dropped first response can leave the Sprite one observation ahead.
            // Treat a repeat as eligible locally. Merge keeps a prior display/read reservation.
            mailbox.Deliver(receipt.Delivery=="repeat"?receipt with {Delivery="show"}:receipt,now);
            return PullState.Delivered;
        }
        catch(OperationCanceledException){return stop.IsCancellationRequested?PullState.Stopped:failed;}
        catch(Exception ex) when(DeskMailbox.StorageFault(ex) || ex is InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException)
        {return stop.IsCancellationRequested?PullState.Stopped:failed;}
    }

    internal async Task Run(bool once,Action<PullState,int> progress,CancellationToken stop)
    {
        if(Interlocked.Exchange(ref running,1)!=0)throw new InvalidOperationException();
        try
        {
            if(overnight!=null)
            {
                await overnight.Run(Pull,progress,clock,stop).ConfigureAwait(false);
                return;
            }
            long start=clock.GetTimestamp();
            var end=clock.GetUtcNow()+Duration;
            // Retries consume existing watch slots. No parallel refreshes or extra background jobs.
            int attempts=once?SingleCheckLimit:MaximumChecks;
            int failures=0;
            var delay=TimeSpan.Zero;
            bool Fits(TimeSpan wait)=>clock.GetElapsedTime(start)+wait+Timeout<=Duration &&
                clock.GetUtcNow()+wait+Timeout<=end;
            for(int i=1;i<=attempts;i++)
            {
                if(delay>TimeSpan.Zero)await Task.Delay(delay,clock,stop).ConfigureAwait(false);
                if(stop.IsCancellationRequested)break;
                if(!Fits(TimeSpan.Zero))
                {
                    if(failures>0)progress(PullState.TemporaryFailure,i-1);
                    break;
                }
                progress(PullState.Checking,i);
                var state=await Pull(stop).ConfigureAwait(false);
                if(state==PullState.TemporaryFailure && i<attempts)
                {
                    delay=Backoff(++failures);
                    if(Fits(delay))
                    {
                        progress(PullState.Retrying,i+1);
                        continue;
                    }
                }
                progress(state,i);
                if(once || state!=PullState.Delivered || !Fits(Interval))break;
                failures=0;
                delay=Interval;
            }
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested){}
        finally{Volatile.Write(ref running,0);}
    }
}
