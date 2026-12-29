using System.ComponentModel;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    CancellationTokenSource? boxSession;
    PullState boxState;
    int boxAttempt;
    bool boxUnconfirmed,boxRetry,boxOvernight;
    DateTimeOffset? lastBoxCheck;
    internal bool BoxRunning=>boxSession!=null || managedSession!=null;
    internal PullState BoxStatus=>boxState;
    internal bool BoxUnconfirmed=>boxUnconfirmed;
    internal string BoxStatusText=>managedStatus??boxState switch
    {
        PullState.WaitingReport=>Pick("Waiting for a test run","Esperando las pruebas"),
        PullState.ReportMismatch=>Pick("Waiting for a matching run","Esperando el mismo conjunto"),
        PullState.Baseline=>Pick("First run in Box · watching","Primera ronda en Box · activo"),
        PullState.Finished=>Pick("Overnight watch ended","Fin de la guardia nocturna"),
        PullState.Checking=>Pick($"Checking · {boxAttempt}",$"Comprobando · {boxAttempt}"),
        PullState.Retrying=>Pick($"Box delayed · retrying ({boxAttempt})",$"Box tarda · reintento ({boxAttempt})"),
        PullState.TemporaryFailure=>Pick("Box still unavailable","Box sigue sin responder"),
        PullState.AccessDenied=>Pick("Check Box access on Fly","Revisa el acceso a Box en Fly"),
        PullState.MissingReport=>Pick("Check selected Box files","Revisa los archivos de Box"),
        PullState.TryLater=>Pick("Box asked us to wait","Box pide esperar"),
        PullState.Delivered=>(boxRetry
            ? Pick($"Box reconnected · {lastBoxCheck:HH:mm}",$"Box conectado · {lastBoxCheck:HH:mm}")
            : Pick($"Checked at {lastBoxCheck:HH:mm}",$"Comprobado a las {lastBoxCheck:HH:mm}"))+
            (BoxRunning?$" · {boxAttempt}/{(boxOvernight?NightFile.AttemptLimit:BoxLink.MaximumChecks)}":""),
        PullState.CannotVerify=>Pick("Check Sprite privacy and limits","Revisa privacidad y límites"),
        PullState.Offline=>Pick("Couldn’t reach the agent","Agente inaccesible"),
        PullState.InvalidReceipt=>Pick("Couldn’t confirm the result","Resultado sin confirmar"),
        PullState.StoreBusy=>Pick("Couldn’t save the receipt","No se guardó el recibo"),
        PullState.Stopped=>Pick("Stopped","Detenida"),
        _=>Pick("Off · uses your Fly account","Apagada · usa tu cuenta de Fly")
    };

    void FillBox(ToolStripItemCollection rows)
    {
        if(!AllowShift || offscreen)return;
        var target=BoxTarget.Read(AppContext.BaseDirectory);
        bool ready=target!=null && File.Exists(FlyReader.Executable);
        var branch=new BranchItem("Box on Fly",Mark.Branch,BoxStatusText);
        rows.Add(branch);
        if(BoxRunning)
        {
            branch.DropDownItems.Add(new BranchItem(Pick("Stop watch","Detener guardia"),Mark.Exit,
                managedSession!=null?Pick("Remove temporary Sprite","Retirar Sprite temporal"):
                Pick("Leaves the Sprite in place","Conserva el Sprite"),StopBox));
            return;
        }
        if(!automatic.Checked || !automatic.Enabled)
        {
            branch.DropDownItems.Add(new BranchItem(Pick("Enable alerts first","Activa primero los avisos"),Mark.Empty){Enabled=false});
            return;
        }
        branch.DropDownItems.Add(new BranchItem(Pick("Live Box demo","Demo real de Box"),Mark.Action,
            Pick("Fictional tests · auto cleanup","Datos ficticios · retirada automática"),()=>Post(()=>ChooseManaged(true))));
        branch.DropDownItems.Add(new BranchItem(Pick("Set up overnight","Preparar la guardia"),Mark.Action,
            Pick("One TRX · temporary Sprite","Un TRX · Sprite temporal"),()=>Post(()=>ChooseManaged(false))));
        if(!ready)return;
        branch.DropDownItems.Add(new BranchItem(Pick("Overnight test watch","Guardia nocturna de pruebas"),Mark.Action,
            Pick("One TRX → Box · up to 8 hours","Un TRX → Box · hasta 8 horas"),()=>Post(()=>ChooseOvernight(target!))));
        branch.DropDownItems.Add(new BranchItem(Pick("Check now","Comprobar ahora"),Mark.Action,
            Pick("Up to 4 attempts","Hasta 4 intentos"),()=>Post(()=>ConfirmBox(target!,true))));
        branch.DropDownItems.Add(new BranchItem(Pick("Watch for 30 minutes","Vigilar 30 minutos"),Mark.Action,
            Pick("Every 5 min · up to 6 attempts","Cada 5 min · hasta 6 intentos"),()=>Post(()=>ConfirmBox(target!,false))));
    }

    void ChooseOvernight(BoxTarget target)
    {
        if(!AllowShift || BoxRunning || offscreen || locked || choosingRuns || !automatic.Checked)return;
        choosingRuns=true;
        try
        {
            using var select=new OpenFileDialog
            {
                Title=Pick("Choose the TRX your runner replaces","Selecciona el TRX que actualiza tu ejecutor"),
                Filter=Ui.TrxFilter+"|*.trx",RestoreDirectory=true,Multiselect=false,CheckFileExists=true,
                DereferenceLinks=false,AddToRecent=false
            };
            if(select.ShowDialog()!=DialogResult.OK || locked || !AllowShift || BoxRunning ||
               IsPartOfInbox(select.FileName,AppContext.BaseDirectory))return;
            var text=Pick(
                "Keep Trasto and your computer awake. Your test runner replaces this file. Trasto sends only the finish time, a random session ID, run number and shuffled pass/fail results to Fly. New JSON files stay in the connected Box account. Use a dedicated test account. No raw TRX, test names or logs leave your PC.",
                "Mantén el equipo y Trasto activos. El ejecutor sustituye este archivo. Trasto envía a Fly la hora final, un identificador aleatorio de sesión, el número de ronda y los resultados en orden aleatorio. Los JSON se quedan en Box. Usa una cuenta de pruebas. No salen del equipo el TRX, los nombres ni los registros.");
            var limits=Pick(
                "Up to 8 hours, 12 files and 16 attempts including retries. Fly can charge for usage and disk. Locking keeps the watch active. Stop watch cancels new checks. The Sprite stays in your account.",
                "Hasta 8 horas, 12 archivos y 16 intentos incluidos reintentos. Fly puede cobrar uso y disco. El bloqueo no detiene la guardia. Detener guardia cancela las siguientes consultas. El Sprite permanece en tu cuenta.");
            if(MessageBox.Show($"{target.Organization} / {target.Sprite}\n{select.SafeFileName}\n\n{text}\n\n{limits}",
                "Trasto · Box",MessageBoxButtons.OKCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.OK || locked)return;
            BeginBox(new(target,desk,FlyReader.Call,TimeProvider.System,new NightFile(select.FileName)),false);
        }
        finally{choosingRuns=false;}
    }

    void ConfirmBox(BoxTarget target,bool once)
    {
        if(!AllowShift || BoxRunning || offscreen || !automatic.Checked)return;
        string scope=once?Pick("One result · up to four attempts","Un resultado · hasta cuatro intentos")
            :Pick("Up to six attempts over 30 minutes","Hasta seis intentos en 30 minutos");
        string info=Pick(
            "Temporary Box errors retry after 5 seconds, then 20 seconds, then every 5 minutes within this limit. Fly usage can cost money. A spend limit of 10¢ or less is required. Disk and network charges can be extra. The Sprite stays in your account. Checks continue on lock until stopped or Trasto exits.",
            "Si el fallo es temporal, se reintenta a los 5 segundos, luego a los 20 y después cada 5 minutos dentro del límite. Fly puede cobrar por el uso. Se exige un límite de 10 ¢ o menos. Disco y red pueden generar costes extra. El Sprite seguirá en tu cuenta. Las consultas continúan con la pantalla bloqueada hasta que pares o cierres Trasto.");
        if(MessageBox.Show($"{target.Organization} / {target.Sprite}\n{scope}\n\n{info}",
            "Box on Fly",MessageBoxButtons.OKCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        BeginBox(new(target,desk,FlyReader.Call,TimeProvider.System),once);
    }

    // Only the active session can change the menu. A late callback from an
    // earlier session must not close a new watch or overwrite its result.
    internal void BeginBox(BoxLink link,bool once)
    {
        if(BoxRunning || !AllowShift || !automatic.Checked || !automatic.Enabled)return;
        managedStatus=null;
        var source=boxSession=new CancellationTokenSource();
        boxOvernight=link.Overnight;
        boxAttempt=1;
        boxRetry=false;
        boxState=PullState.Checking;
        expectBox=true;
        EvidenceChanged();
        void Update(PullState state,int attempt)
        {
            if(source!=boxSession)return;
            if(state==PullState.Retrying)boxRetry=true;
            if(state==PullState.Checking && boxState!=PullState.Retrying)boxRetry=false;
            boxAttempt=attempt;
            boxState=state;
            if(state==PullState.Delivered)
            {
                lastBoxCheck=DateTimeOffset.Now;
                boxUnconfirmed=false;
                if(!locked){ReadDesk();NextNotice();}
            }
            else if(state is not (PullState.Checking or PullState.WaitingReport or PullState.Finished))
            {
                boxUnconfirmed=true;
                if(!locked)ReadDesk();
            }
        }
        void Dispatch(Action work)
        {
            if(source.IsCancellationRequested || closed)return;
            try{Post(work);}
            catch(InvalidAsynchronousStateException){} // The UI thread has exited.
            catch(InvalidOperationException) when(closed || source.IsCancellationRequested){}
        }
        _=Task.Run(async ()=>
        {
            try
            {
                await link.Run(once,(s,i)=>Dispatch(()=>Update(s,i)),source.Token).ConfigureAwait(false);
            }
            catch(Exception ex) when(ex is IOException or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
            {Dispatch(()=>Update(PullState.Offline,boxAttempt));}
            finally
            {
                Dispatch(()=>{ if(source==boxSession)boxSession=null; });
                source.Dispose();
            }
        });
    }

    internal void StopBox()
    {
        if(managedSession is {} active)
        {
            try{active.Cancel();}catch(ObjectDisposedException){}
            return;
        }
        if(boxSession is not {} pendingSession)return;
        boxSession=null;
        if(boxState is PullState.Checking or PullState.Retrying)
        {
            boxUnconfirmed=true;
            if(AllowShift)EvidenceChanged();
        }
        boxState=PullState.Stopped;
        try{pendingSession.Cancel();}
        catch(ObjectDisposedException){} // Completed before the UI handled the final callback.
    }
}
