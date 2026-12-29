using Trasto.Local;
using Activity=Trasto.Local.Activity;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    readonly ReceiptPlan plan=new();
    readonly System.Windows.Forms.Timer lookupTimer=new();
    readonly BranchItem syncReads=new(Ui.Reads,Mark.Toggle);
    readonly string manualReads=Path.Combine(AppContext.BaseDirectory,"solo-manual.local");
    CancellationTokenSource queries=new();
    bool reading;
    bool AllowLookup => !offscreen && !closed && !locked && !hide.Checked && !discreet.Checked;

    void SetupCodex()
    {
        lookupTimer.Tick+=(_,_)=>RunLookup();
        syncReads.Checked=!File.Exists(manualReads);
        syncReads.Click+=(_,_)=>
        {
            try
            {
                if (syncReads.Checked) File.Delete(manualReads);
                else using (new FileStream(manualReads,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { }
                readsNotSaved=false;
                syncReads.Text=Ui.Reads;
            }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException)
            { readsNotSaved=true; syncReads.Text=Ui.ReadError; }
            ResetLookup();
            ReadAgents(false,defer:true);
        };
        settings.DropDownItems.Add(syncReads);
    }

    void ResetLookup()
    {
        decisionGeneration++;
        decisionTimer.Stop();
        lookupTimer.Stop();
        queries.Cancel();
        queries.Dispose();
        queries=new();
        reading=false;
        plan.Clear();
        labels.Clear();
    }

    void RequestMetadata(IEnumerable<AgentSignal> signals,bool force)
    {
        if (!AllowLookup) return;
        var now=DateTimeOffset.UtcNow;
        foreach (var s in signals)
        {
            if (s.Agent!=Agent.Codex || s.Session is not Guid id || s.State==Activity.Started) continue;
            bool sync=syncReads.Checked && ReceiptPlan.Eligible(s) && ledger.Unread(Note.From(s));
            if (!sync && labels.ContainsKey(id)) continue;
            plan.Enqueue(s,now,sync,force);
        }
        ScheduleLookup();
    }

    void ScheduleLookup()
    {
        lookupTimer.Stop();
        if (reading || !AllowLookup || plan.Next is not DateTimeOffset due) return;
        lookupTimer.Interval=(int)Math.Clamp(Math.Ceiling((due-DateTimeOffset.UtcNow).TotalMilliseconds),60,120000);
        lookupTimer.Start();
    }

    void RunLookup()
    {
        lookupTimer.Stop();
        if (reading || !AllowLookup) return;
        var jobs=plan.Start(DateTimeOffset.UtcNow);
        if (jobs.Length==0) { ScheduleLookup(); return; }
        var token=queries.Token;
        reading=true;
        _=Task.Run(async ()=>
        {
            var results=await CodexLookup.Read(jobs.Select(j=>j.Signal.Session!.Value),token);
            if (token.IsCancellationRequested) return;
            Post(() =>
            {
                if (token.IsCancellationRequested) return;
                reading=false;
                if (!AllowLookup) { plan.Clear(); return; }
                var seen=new List<Note>();
                var now=DateTimeOffset.UtcNow;
                foreach (var job in jobs)
                {
                    var s=job.Signal;
                    var id=s.Session!.Value;
                    var current=known.GetValueOrDefault(s.FileName);
                    var receipt=results.GetValueOrDefault(id);
                    bool matched=plan.Complete(job,receipt,current,now);
                    if (current?.At!=s.At || receipt==null || receipt.Id!=id) continue;
                    labels[id]=receipt.Label;
                    if (matched && syncReads.Checked && ledger.Unread(Note.From(s))) seen.Add(Note.From(s));
                }
                if (seen.Count>0) Acknowledge(seen.ToArray());
                RefreshOpenGuard();
                ScheduleLookup();
                if (scene==Scene.AgentEvent && frame!=Story.Sleep)
                {
                    if (isDigest) RefreshDigest(confirmed:seen.Count>0);
                    else if (displayed is { } current)
                    {
                        if (seen.Any(n=>n.Session==current.Session && n.Agent==current.Agent && n.At==current.At))
                            EndBubble(confirmed:true);
                        else if (current.Agent==Agent.Codex && Label(current)!=null)
                        { card=Individual(current); Refresh(); }
                    }
                }
                NextNotice();
            });
        });
    }

    bool WaitForReadState()
    {
        if (!AllowLookup || !syncReads.Checked) return false;
        var now=DateTimeOffset.UtcNow;
        if (plan.HoldUntil(pending.Values,now) is not DateTimeOffset end) return false;
        titleGrace.Interval=(int)Math.Clamp(Math.Ceiling((end-now).TotalMilliseconds),20,6500);
        titleGrace.Start();
        return true;
    }
}
