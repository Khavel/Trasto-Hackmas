using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text.Json;
using System.Threading.Channels;
using Trasto.Decisions;
using Trasto.Engine;
using Trasto.Local;
using Activity = Trasto.Local.Activity;

namespace Trasto.Pet.Tests;

// Runs from the finite console harness in tools/Trasto.DeskLab. This test assembly
// already has access to the actual desktop internals. Production grants no extra access.
// No Companion, Application, window, presentation API, shell, CLI or user data.
public static class DeskExercise
{
    sealed record Rest(double Seconds, double CpuMs, long BeforeBytes, long AfterBytes,
        long AllocatedBytes, int FrameCount, int Callbacks);
    sealed record Snapshot(int Round, int Draws, int Notices, int TestChanges, int Retired,
        int AutoReads, int ManualReads, int Offers, double WorkMs, double CpuMs, long PrivateBytes);

    static void Check(bool success, string condition)
    {
        if (!success) throw new InvalidDataException(condition);
    }

    static async Task<T> Take<T>(Channel<T> channel, CancellationToken stop, Func<T,bool> match)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(7));
        while (true)
        {
            var next=await channel.Reader.ReadAsync(limit.Token);
            if (match(next)) return next;
        }
    }

    public static async Task<int> Run(bool extended)
    {
        if (!File.Exists("tools/Trasto.DeskLab/Program.cs") || !File.Exists("Trasto.slnx")) return 2;
        const string scope="offscreen-painter-and-four-file-watchers";
        int segments=extended?6:1, seconds=extended?600:3;
        using var limit=new CancellationTokenSource(extended?TimeSpan.FromMinutes(67):TimeSpan.FromMinutes(2));
        var stop=limit.Token;
        string folder=Path.GetFullPath(Path.Combine("artifacts","desk-lab-"+Guid.NewGuid().ToString("N")[..10]));
        if (Directory.Exists(folder)) return 3;
        Directory.CreateDirectory(folder);
        Console.WriteLine(Path.GetRelativePath(Directory.GetCurrentDirectory(),folder));
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(folder,name)).FullName;
        string signals=Folder("Agentes"),history=Folder("Historial"),shelf=Folder("Recibos"),parts=Folder("Partes");
        string selected=Path.Combine(Folder("Ronda"),"shop.trx"),state=Path.Combine(folder,"guardia.local.json");
        var first=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()-7200);
        var baseline=TrxExample.Make(first);
        File.WriteAllBytes(Path.Combine(parts,Inbox.Baseline),baseline.First);
        File.WriteAllBytes(Path.Combine(parts,Inbox.Name),baseline.Retry);
        File.WriteAllBytes(selected,baseline.First);

        using var process=Process.GetCurrentProcess();
        var setup=Stopwatch.StartNew();
        using var painter=new Painter(1);
        using var surface=new Bitmap(painter.Size.Width,painter.Size.Height,PixelFormat.Format32bppPArgb);
        using var graphics=Graphics.FromImage(surface);
        int draws=0, signalCallbacks=0, deskCallbacks=0, inboxCallbacks=0, trxCallbacks=0, failures=0;
        var times=new List<double>();
        void Draw(Scene scene, Card card=default, Pin pin=Pin.None, bool reduced=false)
        {
            for (int elapsed=0, i=0; ; i++)
            {
                Check(i<500,"animation did not settle");
                var tick=Stopwatch.GetTimestamp();
                var frame=Story.At(scene,elapsed,reduced);
                if (scene is Scene.Tour or Scene.Switch) card=DeskTour.At(elapsed,reduced,scene==Scene.Switch).Card;
                painter.Paint(graphics,frame,card,pin);
                graphics.Flush();
                times.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
                draws++;
                if (frame.Delay==0)
                {
                    Check(frame==Story.Sleep, "scene did not return to sleep");
                    break;
                }
                Check(frame.Delay>0,"invalid clock");
                elapsed+=frame.Delay;
            }
        }
        var changes=Channel.CreateBounded<FollowReading>(4);
        var briefs=Channel.CreateBounded<Local.Reading>(4);
        using var reports=new ReportFollow(selected, sender=>{
            Interlocked.Increment(ref trxCallbacks);
            if(!changes.Writer.TryWrite(sender.Current)) Interlocked.Increment(ref failures);
        });
        using var inbox=new Inbox(parts, reading=>{
            Interlocked.Increment(ref inboxCallbacks);
            if(!briefs.Writer.TryWrite(reading)) Interlocked.Increment(ref failures);
        });
        using var agents=AgentSignal.Watch(signals,()=>Interlocked.Increment(ref signalCallbacks),()=>Interlocked.Increment(ref failures));
        using var watch=new FileSystemWatcher(shelf,"*.local.json"){
            IncludeSubdirectories=false, NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite
        };
        watch.Renamed+=(_,_)=>Interlocked.Increment(ref deskCallbacks);
        watch.Created+=(_,_)=>Interlocked.Increment(ref deskCallbacks);
        watch.Changed+=(_,_)=>Interlocked.Increment(ref deskCallbacks);
        watch.Error+=(_,_)=>Interlocked.Increment(ref failures);
        watch.EnableRaisingEvents=true;
        var desk=new DeskMailbox(shelf);
        var ledger=new ReadLedger(state,first.AddMinutes(-14));
        setup.Stop();
        int Count() => Volatile.Read(ref trxCallbacks)+Volatile.Read(ref signalCallbacks)+
            Volatile.Read(ref deskCallbacks)+Volatile.Read(ref inboxCallbacks);
        await Take(changes,stop,x=>x.Last is {Runs:1,Pending:0});
        await Take(briefs,stop,x=>x.Run?.Pair?.Changes.Regressions==1);
        Check(Story.Sleep.Delay==0,"idle clock");
        var pauses=new List<Rest>();
        var samples=new List<Snapshot>();
        var sessions=Enumerable.Range(0,8).Select(_=>Guid.NewGuid()).ToArray();
        int count=0, notices=0, retired=0, automatic=0, manual=0, offers=0;
        var wall=Stopwatch.StartNew();
        var lastRun=first.AddMinutes(-11);

        async Task Change(int failed, bool notify)
        {
            var stamp=first.AddSeconds(++count);
            var (initial,retry)=TrxExample.Make(stamp,failed);
            // Keep the fixed inbox pair and the opted-in series in different synthetic folders.
            File.WriteAllBytes(Path.Combine(parts,Inbox.Baseline),initial);
            File.WriteAllBytes(Path.Combine(parts,Inbox.Name),retry);
            var temp=selected+".tmp";
            File.WriteAllBytes(temp,retry);
            File.Move(temp,selected,true);
            var finished=stamp.AddMinutes(-1);
            var next=await Take(changes,stop,x=>x.Last?.Run.Finished==finished);
            var part=await Take(briefs,stop,x=>x.Run?.Finished==finished);
            Check(part.Run?.Pair?.Retry==next.Last!.Run && next.Waiting(DateTimeOffset.UtcNow)==notify,"TRX result");
            Check(!reports.Mark(lastRun,true),"obsolete read");
            lastRun=finished;
            if (notify)
            {
                Check(reports.Mark(finished,false),"popup reservation");
                Check(!reports.Current.Waiting(DateTimeOffset.UtcNow) && reports.Current.Last?.Pending==1,"notice lost");
                Draw(Scene.Report,FollowText.Note(next,false));
                notices++;
            }
            if (failed==0)
            {
                Check(reports.Current.Last?.Pending==0,"missed resolution");
                Draw(Scene.Tidy);
                retired++;
            }
        }

        void Batch(int round)
        {
            var when=first.AddMinutes(5+round);
            var events=sessions.Select((id,i)=>new AgentSignal(i%2==0?Agent.Codex:Agent.Claude,
                Activity.Finished,when.AddSeconds(i),id)).ToArray();
            foreach (var signal in events)
            {
                NoteStore.Record(history,Note.From(signal,signal.Agent==Agent.Codex
                    ?Note.Classify("Necesito tu confirmación."):Note.Classify("All tests passed.")));
                signal.Save(signals);
            }
            var now=when.AddSeconds(20);
            var recent=SessionInbox.Recent(signals,now);
            var notes=NoteStore.Read(history,now);
            DigestRow[] Visible() => ledger.Rows(notes,recent,now,false);
            var pending=Visible();
            Check(pending.Length==8 && pending.All(p=>p.Count==1),"inbox count");
            var label=new SessionLabel("Revisar el carrito","Tienda de prueba");
            Draw(Scene.AgentEvent,GuardText.Focus(pending,events.Single(x=>x.Session==pending[0].Last.Session),label,true,false),Pin.Spiral);
            var plan=new ReceiptPlan();
            foreach (var signal in recent) plan.Enqueue(signal,now,true,true);
            var jobs=plan.Start(now);
            Check(jobs.Length==4,"provider isolation");
            foreach (var job in jobs)
            {
                var signal=job.Signal;
                var synthetic=new CodexReceipt(signal.Session!.Value,label,ReadFlag.Read,signal.At.ToUnixTimeSeconds());
                Check(plan.Complete(job,synthetic,signal,now),"fresh receipt rejection");
                ledger.Mark([Note.From(signal)],now);
                automatic++;
            }
            var left=Visible();
            Check(left.Length==4&&left.All(r=>r.Last.Agent==Agent.Claude),"cross-provider read");
            Draw(Scene.AgentEvent,GuardText.Focus(left,events.Single(x=>x.Session==left[0].Last.Session),null,false,true),Pin.Star,true);
            ledger.Mark(left.Select(item=>item.Last),now);
            manual+=left.Length;
            Check(ledger.Saved,"ledger write");
            ledger=new ReadLedger(state,now,initialize:false);
            Check(Visible().Length==0,"read returned");
        }

        void Deal(int round)
        {
            var t=first.AddMinutes(25+round);
            var at=Wire.Stamp(t);
            const string clause="Plan Café · 5 € el primer mes. Desde el segundo mes, 20 € al mes. España · IVA incluido · Nuevas altas.";
            var receipt=new Engine.Receipt(1,"replay","checkout",at,"alert","renewal-increase","show",
                "p-"+Guid.NewGuid().ToString("N"),[new("terms","read",0)],
                Price:new(Request.Plan,at,500,2000,22500,clause));
            var item=desk.Deliver(receipt,t);
            Check(desk.TryMark(item,false,t)&&!desk.TryMark(item,false,t),"duplicate popup");
            Draw(Scene.Verified,DeskText.Note(item));
            Check(desk.TryMark(item,true,t)&&desk.Deliver(receipt,t).Seen,"duplicate read");
            var later=Wire.Stamp(t.AddSeconds(2));
            var quiet=receipt with { ObservedUtc=later,State="quiet",Reason="no-increase",Delivery="withdraw",Ticket=null,
                Price=new(Request.Plan,later,500,500,6000,clause.Replace("20 €","5 €")) };
            var fixedPrice=desk.Deliver(quiet,t.AddSeconds(2));
            Check(fixedPrice.Ticket==null&&!fixedPrice.Pending &&
                desk.List(t.AddSeconds(3),out var failed).Length==1&&!failed,"offer withdrawal");
            Check(!File.ReadAllText(Path.Combine(shelf,item.FileName)).Contains("Café"),"clause persisted");
            offers++;
        }

        async Task Work(int round)
        {
            process.Refresh();
            var cpu=process.TotalProcessorTime;
            var tick=Stopwatch.GetTimestamp();
            int signalsBefore=Volatile.Read(ref signalCallbacks), deskBefore=Volatile.Read(ref deskCallbacks);
            Batch(round);
            Deal(round);
            Draw(Scene.Switch);
            Draw(Scene.Tour);
            await Change(1,true);
            await Change(1,false);
            await Change(3,true);
            await Change(0,false);
            Draw(Scene.Nap);
            Check(Volatile.Read(ref signalCallbacks)>signalsBefore&&Volatile.Read(ref deskCallbacks)>deskBefore,"silent watcher");
            Check(Volatile.Read(ref failures)==0,"missed notification");
            process.Refresh();
            var sample=new Snapshot(round,draws,notices,count,retired,automatic,manual,offers,
                Stopwatch.GetElapsedTime(tick).TotalMilliseconds,(process.TotalProcessorTime-cpu).TotalMilliseconds,process.PrivateMemorySize64);
            samples.Add(sample);
            Console.WriteLine(JsonSerializer.Serialize(sample,JsonSerializerOptions.Web));
        }

        await Work(0);
        // Keep all four subscriptions, artwork, graphics, receipt state and inboxes alive during rest.
        // Settle tiered compilation and delayed writes before starting each measurement.
        for(int i=1;i<=segments;i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(extended?10:1),stop);
            process.Refresh();
            int before=Count(), frame=draws;
            var bytes=process.PrivateMemorySize64;
            var allocated=GC.GetTotalAllocatedBytes();
            var cpu=process.TotalProcessorTime;
            var tick=Stopwatch.GetTimestamp();
            await Task.Delay(TimeSpan.FromSeconds(seconds),stop);
            var elapsed=Stopwatch.GetElapsedTime(tick);
            process.Refresh();
            var used=process.TotalProcessorTime-cpu;
            var rest=new Rest(elapsed.TotalSeconds,used.TotalMilliseconds,bytes,process.PrivateMemorySize64,
                GC.GetTotalAllocatedBytes()-allocated,draws-frame,Count()-before);
            pauses.Add(rest);
            Check(rest.FrameCount==0 && rest.Callbacks==0,"unexpected idle activity");
            Console.WriteLine(JsonSerializer.Serialize(rest,JsonSerializerOptions.Web));
            await Work(i);
        }
        wall.Stop();
        times.Sort();
        double totalCpu=pauses.Sum(x=>x.CpuMs),duration=pauses.Sum(x=>x.Seconds);
        var result=new {
            scope, extended, sample=true, personal=Painter.PersonalPins, nativeWindow=false, realAccounts=false,
            timeSeconds=wall.Elapsed.TotalSeconds, setupMs=setup.Elapsed.TotalMilliseconds,
            idleSeconds=duration,idleCpuMs=totalCpu,idlePercentOneCore=totalCpu/(10*duration),
            estimatedSurfaceBytes=surface.Width*surface.Height*4,
            draws,p50Ms=(times[(draws-1)/2]+times[draws/2])/2,p95Ms=times[(int)Math.Ceiling(draws*.95)-1],
            maxMs=times[^1],notices,testChanges=count,retired,automatic,manual,offers,
            remaining=reports.Current.Last!.Pending,failures,pauses,samples
        };
        var json=JsonSerializer.Serialize(result,JsonSerializerOptions.Web);
        File.WriteAllText(Path.Combine(folder,"result.json"),json+Environment.NewLine);
        Console.WriteLine($"OK {draws} draws. {totalCpu:F3} ms CPU over {duration:F2} s at rest.");
        return 0;
    }
}
