using Trasto.Decisions;
using Trasto.Engine;

namespace Trasto.Pet;

internal enum FlyPhase { Starting,Private,Waiting,Retrying,First,Changed,Duplicate,Clear,Stopping,Removed,Failed,CheckCleanup }
internal sealed record FlyUpdate(FlyPhase Phase,PullState? State=null,int Attempts=0);

// Interactive, consented sessions only. The sample has its own files and never
// merges test tickets into the user's inbox. Both modes use the same BoxLink.
internal sealed class AutomaticBox(string root,SetupCall setup,FlyCall inspect,
    Func<string[],int,CancellationToken,byte[]?,Task<byte[]>> send)
{
    internal FlyLease Lease {get;}=new(setup,root);
    internal bool Complete{get;private set;}
    internal bool Journal {get;set;}
    internal static AutomaticBox Production()=>new(AppContext.BaseDirectory,FlyReader.Setup,FlyReader.Call,FlyReader.Send);
    internal async Task Run(BoxRoute route,string? path,DeskMailbox realDesk,Action<FlyUpdate> tell,CancellationToken stop)
    {
        bool demo=path==null;
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(demo?FlyLease.DemoDuration:NightFile.Duration);
        using var watch=CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
        string? temp=null;
        bool fault=false;
        try
        {
            tell(new(FlyPhase.Starting));
            temp=Directory.CreateTempSubdirectory("trasto-fly-").FullName;
            var files=FlyLease.StageFiles(temp);
            var mail=demo?new DeskMailbox(Path.Combine(temp,"inbox")):realDesk;
            mail.Ensure();
            string report=path??Path.Combine(temp,"sample.trx");
            if(demo)File.WriteAllBytes(report,TrxExample.Make(DateTimeOffset.UtcNow).First);
            // Reject incomplete or unsupported local input before provisioning.
            using(var src=new FileStream(report,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(!Path.GetExtension(report).Equals(".trx",StringComparison.OrdinalIgnoreCase) ||
                    new FileInfo(report).LinkTarget!=null || src.Length is <1 or >16*1024*1024)
                    throw new InvalidDataException();
                var sample=TrxSample.Read(src,DateTimeOffset.UtcNow);
                if(!Wire.Fresh(Wire.Stamp(sample.Counts.Finished),DateTimeOffset.UtcNow) ||
                    sample.Counts.Total is <1 or >8192)throw new InvalidDataException();
            }
            var target=await Lease.Open(route,temp,files.Agent,files.Wrapper,limit.Token);
            tell(new(FlyPhase.Private));
            int step=0;
            void Duplicate()
            {
                if(!demo || step!=2)return;
                var issue=mail.List(DateTimeOffset.UtcNow,out var partial).Single();
                if(!issue.Pending || partial)throw new InvalidOperationException();
                tell(new(FlyPhase.Duplicate));
                step=3;
                File.WriteAllBytes(report,TrxExample.Make(DateTimeOffset.UtcNow,0).Retry);
            }
            var file=new NightFile(report,demo?Duplicate:null,Journal);
            var link=new BoxLink(target,mail,inspect,TimeProvider.System,file,send);
            void Progress(PullState state,int n)
            {
                if(state==PullState.Retrying){tell(new(FlyPhase.Retrying,state,n));return;}
                if(!demo || state is not (PullState.Baseline or PullState.Delivered))
                {
                    if(state is not (PullState.WaitingReport or PullState.Checking or PullState.Baseline or
                        PullState.Delivered or PullState.ReportMismatch or PullState.Finished))fault=true;
                    tell(new(FlyPhase.Waiting,state,n));
                    return;
                }
                var list=mail.List(DateTimeOffset.UtcNow,out var incomplete);
                if(incomplete)throw new InvalidOperationException();
                if(step==0 && state==PullState.Baseline && list.Length==0)
                {
                    step=1;
                    tell(new(FlyPhase.First,state,n));
                    File.WriteAllBytes(report,TrxExample.Make(DateTimeOffset.UtcNow).Retry);
                    return;
                }
                var item=list.Single();
                var lane=item.Guard!.Lanes.Single();
                var changes=NightMemory.Changes(item.Guard.Lanes);
                if(step==1 && state==PullState.Delivered && lane.First.Passed==2 && lane.Current.Passed==2 &&
                    lane.Current.Total==3 && item.Pending && changes is {Regressions:1,Recovered:1})
                {
                    step=2;
                    tell(new(FlyPhase.Changed,state,n));
                    File.WriteAllBytes(report,TrxExample.Make(DateTimeOffset.UtcNow).Retry);
                }
                else if(step==3 && state==PullState.Delivered && lane.Current.Passed==3 &&
                    lane.Current.Total==3 && !item.Pending && item.Ticket==null && changes is {Recovered:1,Regressions:0})
                {
                    Complete=true;
                    tell(new(FlyPhase.Clear,state,n));
                    watch.Cancel();
                }
                else throw new InvalidOperationException();
            }
            try{await link.Run(false,Progress,watch.Token);}
            catch(OperationCanceledException) when(Complete){}
            if(!demo && !fault)Complete=true;
            if(demo && !Complete)fault=true;
        }
        catch(Exception ex) when(FlyLease.Expected(ex) || ex is System.Xml.XmlException)
        {fault=!stop.IsCancellationRequested;}
        finally
        {
            if(Lease.Reserved)
            {
                try{tell(new(FlyPhase.Stopping));}
                finally{await Lease.Remove();}
            }
            // Only our fixed staging files, never the selected user path.
            if(temp!=null)ClearTemp(temp);
            tell(new(Lease.Reserved && !Lease.Removed?FlyPhase.CheckCleanup:
                fault || !Lease.Reserved?FlyPhase.Failed:FlyPhase.Removed));
        }
    }

    internal static void ClearTemp(string folder)
    {
        try
        {
            if(new DirectoryInfo(folder).LinkTarget!=null)return;
            foreach(string item in new[]{"Trasto.Agent","box-watch.sh","box-install.sh","sample.trx"})
                File.Delete(Path.Combine(folder,item));
            string demo=Path.Combine(folder,"inbox");
            if(Directory.Exists(demo) && new DirectoryInfo(demo).LinkTarget==null)
            {
                foreach(string file in DeskMailbox.Names)
                {
                    string p=Path.Combine(demo,file);
                    File.Delete(p);
                    File.Delete(p+".lock");
                }
                Directory.Delete(demo);
            }
            Directory.Delete(folder);
        }
        catch(Exception e) when(FlyLease.Expected(e)){}
    }
}
