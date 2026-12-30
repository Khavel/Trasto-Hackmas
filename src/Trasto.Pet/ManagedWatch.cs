using Trasto.Engine;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    CancellationTokenSource? managedSession;
    string? managedStatus;
    bool CanManage=>!closed && !offscreen && !locked && AllowShift && automatic.Checked && automatic.Enabled && !BoxRunning;
    async void ChooseManaged(bool demo)
    {
        if(!CanManage || choosingRuns)return;
        choosingRuns=true;
        const string title="Trasto · Fly + Box";
        void Explain(string info)
        {
            if(!closed && !locked)MessageBox.Show(info,title,MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        try
        {
            if(!FlyLease.Bundled){Explain("Use the Trasto + Fly build. It includes the Linux agent and both setup scripts.");return;}
            if(!File.Exists(FlyReader.Executable)){Explain("Install the Fly CLI and sign in first. Trasto uses your personal Fly organization.");return;}
            if(File.Exists(Path.Combine(AppContext.BaseDirectory,FlyLease.Marker)))
            {
                Explain("A previous session needs a cleanup check. See fly-session.local.txt beside Trasto. Verify its Sprite is gone in Fly before removing that note.");
                return;
            }
            string? path=null;
            if(!demo)
            {
                using var select=new OpenFileDialog{Title="Choose the TRX your runner replaces",Filter=TrxFilter+"|*.trx",
                    CheckFileExists=true,RestoreDirectory=true,AddToRecent=false,DereferenceLinks=false};
                if(select.ShowDialog()!=DialogResult.OK || !CanManage ||
                    IsPartOfInbox(select.FileName,AppContext.BaseDirectory))return;
                path=select.FileName;
            }
            var run=AutomaticBox.Production();
            var choice=MessageBox.Show("Keep a readable shift log in a new Box folder? Each update includes UTC times, counts and changed anonymous slots. The latest file contains the whole shift. No keeps the usual compact files in Box. Both survive Sprite cleanup.",
                title,MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
            if(choice==DialogResult.Cancel || !CanManage)return;
            run.Journal=choice==DialogResult.Yes;
            managedStatus="Checking Fly setup";
            var route=await run.Lease.Discover(default);
            if(!CanManage)return;
            string scope=path==null?"Live demo · four fictional results · about a minute (up to 7 min 10 sec plus cleanup)":
                $"{Path.GetFileName(path)} · up to 8 hours, 12 results and 16 attempts including retries";
            string text=$"Personal Fly account · {route.Prefix}\n{scope}\n"+
                (run.Journal?"Readable Box log on\n\n":"Compact Box files only\n\n")+
                "Trasto will create one private Sprite and request deletion on finish, stop or quit. Fly’s $0.09 stop threshold can lag. Disk and network charges can be extra. Keep the computer awake.\n\n"+
                "A random session ID, sequence, UTC time and shuffled test outcomes stay in new Box files. Use a dedicated test account. No raw test reports are sent.\n\nStart this paid session?";
            if(MessageBox.Show(text,title,MessageBoxButtons.OKCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)
                ==DialogResult.OK && CanManage)BeginManaged(run,route,path);
        }
        catch(Exception e) when(FlyLease.Expected(e))
        {
            Explain("Check your Fly login and personal organization. Use one isolated Box connection with a trasto- prefix, labels project:trasto and env:demo, and no attached Sprite. No new Sprite was requested.");
        }
        finally{choosingRuns=false;if(!BoxRunning)managedStatus=null;}
    }

    // One foreground worker keeps the cleanup path alive on ordinary application
    // exit. A hard shutdown may leave a recovery note beside the executable.
    internal void BeginManaged(AutomaticBox run,BoxRoute route,string? path,Action<FlyUpdate>? observe=null)
    {
        if(!CanManage)return;
        bool demo=path==null;
        var life=managedSession=new CancellationTokenSource();
        managedStatus="Preparing Fly";
        if(!demo){expectBox=true;boxOvernight=true;boxRetry=false;EvidenceChanged();}
        void Signal(FlyUpdate item)
        {
            if(closed)return;
            try
            {
                Post(()=>
                {
                    if(managedSession!=life)return;
                    observe?.Invoke(item);
                    var phase=item.Phase;
                    if(item.State is {} status)
                    {
                        boxState=status;
                        boxAttempt=item.Attempts;
                        if(!demo)
                        {
                            if(status==PullState.Delivered)
                            {
                                lastBoxCheck=DateTimeOffset.Now;
                                boxUnconfirmed=false;
                                if(!locked){ReadDesk();NextNotice();}
                            }
                            else if(status is not (PullState.WaitingReport or PullState.Checking or PullState.Finished))
                            {
                                boxUnconfirmed=true;
                                if(!locked)ReadDesk();
                            }
                        }
                    }
                    managedStatus=phase switch
                    {
                        FlyPhase.Starting=>"Setting up a private Sprite",
                        FlyPhase.Private=>"Connected to Box",
                        FlyPhase.Retrying=>"Box delayed · retrying",
                        FlyPhase.First=>"Baseline verified",
                        FlyPhase.Changed=>"A different test failed",
                        FlyPhase.Duplicate=>"Repeat skipped",
                        FlyPhase.Clear=>"All three passed",
                        FlyPhase.Stopping=>"Removing temporary Sprite",
                        FlyPhase.Removed=>run.Complete?"Done · Sprite removed":"Stopped · Sprite removed",
                        FlyPhase.Failed=>run.Lease.Removed?"Check failed · Sprite removed":"Setup failed · "+run.Lease.Stage,
                        FlyPhase.CheckCleanup=>"Check Sprite cleanup",
                        _=>null
                    };
                    if(phase is FlyPhase.Removed or FlyPhase.Failed or FlyPhase.CheckCleanup)managedSession=null;
                    if(locked || hide.Checked || discreet.Checked || !automatic.Checked)return;
                    if(phase==FlyPhase.CheckCleanup)
                        Play(Scene.Verified,new("FLY · CHECK CLEANUP","Check the Sprite.","See fly-session.local.txt"));
                    else if(phase==FlyPhase.Failed && !life.IsCancellationRequested)
                        Play(Scene.Verified,new("FLY · "+run.Lease.Stage.ToUpperInvariant(),"I couldn't finish.",run.Lease.Removed?"Sprite removed.":"Check Box on Fly."));
                    else if(demo && !life.IsCancellationRequested && !PermissionShowing)
                    {
                        if(phase==FlyPhase.Starting)Play(Scene.Verified,new("BOX · LIVE DEMO","I’m on night watch.","Four runs. One receipt."));
                        if(phase==FlyPhase.Retrying)Play(Scene.Verified,new("BOX · LIVE DEMO","Still waiting on Box.","I’ll retry on my own."));
                        if(phase==FlyPhase.Changed)
                            Play(Scene.Verified,new("BOX · LIVE DEMO",Different,"Still 2 of 3 passing."));
                        if(phase==FlyPhase.Clear)
                            Play(Scene.GoodNews,new("BOX · LIVE DEMO","All 3 passed!","I binned the alert."));
                    }
                });
            }
            catch(System.ComponentModel.InvalidAsynchronousStateException){}
            catch(InvalidOperationException) when(closed || life.IsCancellationRequested){}
        }
        var worker=new Thread(()=>
        {
            try{run.Run(route,path,desk,Signal,life.Token).GetAwaiter().GetResult();}
            finally{life.Dispose();}
        }){Name="Trasto Box session",IsBackground=false};
        worker.Start();
    }
}
