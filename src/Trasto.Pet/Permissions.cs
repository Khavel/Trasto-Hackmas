using Trasto.Local;
using Activity=Trasto.Local.Activity;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    readonly System.Windows.Forms.Timer decisionTimer=new();
    readonly string decisionFlag=Path.Combine(AppContext.BaseDirectory,"permission-check.local");
    readonly BranchItem decisionToggle=new(Pick("Detect Codex decisions","Detectar decisiones de Codex"),Mark.Toggle);
    bool checkingDecision, permissionBadge;
    int decisionGeneration;
    Action? refreshNeeds;
    // A one-session local QA probe. Only aggregate state transitions after render.
    bool probeEnabled=Environment.GetEnvironmentVariable("TRASTO_PERMISSION_QA")=="1";
    readonly DateTimeOffset probeUntil=DateTimeOffset.UtcNow.AddMinutes(15);
    string? lastProbe;
    void ObservePermission(bool badge)
    {
        if(DateTimeOffset.UtcNow>=probeUntil){probeEnabled=false;return;}
        if(!AllowLookup)return;
        string status=$"bubble={PermissionShowing && frame.Alpha>0} badge={badge} pending={Requests.Count()}";
        if(status==lastProbe)return;
        lastProbe=status;
        try
        {
            var file=new FileInfo(Path.Combine(AppContext.BaseDirectory,"permission-qa.local.txt"));
            if(!file.Exists || file.Length>=32768 || file.LinkTarget!=null){probeEnabled=false;return;}
            File.AppendAllText(file.FullName,$"{DateTimeOffset.UtcNow:O} {status}"+Environment.NewLine);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
    }

    bool PermissionShowing=>scene==Scene.AgentEvent && (isDigest ?
        displayedRows.Any(r=>r.Last.State==Activity.Waiting) : displayed?.State==Activity.Waiting);

    bool CanCheckDecision=>AllowLookup && decisionToggle.Checked && automatic.Checked;
    IEnumerable<AgentSignal> Requests=>known.Values.Where(s=>s.State==Activity.Waiting &&
        s.At>DateTimeOffset.UtcNow.AddDays(-1));

    void SetupDecisions()
    {
        decisionTimer.Tick+=(_,_)=>
        {
            if(CanCheckDecision)CheckDecision();
            else {decisionTimer.Stop();ScheduleDecision();}
        };
        decisionToggle.Checked=File.Exists(decisionFlag);
        decisionToggle.Click+=(_,_)=>{
            try
            {
                if(decisionToggle.Checked)
                {
                    using var marker=File.Open(decisionFlag,FileMode.CreateNew,FileAccess.Write);
                }
                else File.Delete(decisionFlag);
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException)
            {decisionToggle.Checked=File.Exists(decisionFlag);}
            decisionGeneration++;
            ScheduleDecision();
        };
        settings.DropDownItems.Add(Localize(decisionToggle,()=>Pick("Detect Codex decisions","Detectar decisiones de Codex")));
    }

    void ScheduleDecision()
    {
        var requests=Requests.ToArray();
        bool badge=automatic.Checked && AllowLookup && requests.Any(s=>
            (s.Agent==Agent.Codex && CanCheckDecision) || ledger.Unread(Note.From(s)));
        if(permissionBadge!=badge){permissionBadge=badge;Refresh();}
        if(!CanCheckDecision || !requests.Any(s=>s.Agent==Agent.Codex && s.Session.HasValue))
        {
            decisionTimer.Stop();
            if(badge){decisionTimer.Interval=30000;decisionTimer.Start();}
            return;
        }
        if(checkingDecision)return;
        double age=(DateTimeOffset.UtcNow-requests.Max(s=>s.At)).TotalSeconds;
        int delay=age switch { <60=>500,<300=>1400,<1800=>5000,_=>30000 };
        if(decisionTimer.Interval!=delay)decisionTimer.Interval=delay;
        decisionTimer.Start();
    }

    void CheckDecision()
    {
        decisionTimer.Stop();
        if(checkingDecision || !CanCheckDecision)return;
        var jobs=Requests.Where(s=>s.Agent==Agent.Codex && s.Session.HasValue)
            .Select(s=>(Signal:s,Asks:PermissionDecision.Requests(s,notes))).ToArray();
        if(jobs.Length==0){ScheduleDecision();return;}
        int generation=decisionGeneration;
        checkingDecision=true;
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex","logs_2.sqlite");
        _=Task.Run(()=>{
            var answers=new List<(AgentSignal Signal,PermissionDecision Decision)>();
            foreach(var job in jobs)
                if(PermissionDecision.Read(file,job.Signal.Session!.Value,job.Asks,DateTimeOffset.UtcNow) is {} decision)
                    answers.Add((job.Signal,decision));
            Post(()=>{
                checkingDecision=false;
                if(generation==decisionGeneration && CanCheckDecision)
                {
                    foreach(var (signal,decision) in answers)
                    {
                        if(!decision.Matches(known.GetValueOrDefault(signal.FileName)))continue;
                        // Recheck the latest mailbox entry. A new request may have
                        // arrived while the watcher was settling or the query ran.
                        if(!decision.Matches(AgentSignal.ReadFile(Path.Combine(agentFolder,signal.FileName),DateTimeOffset.UtcNow)))continue;
                        known[signal.FileName]=signal with {State=decision.Result};
                        ProjectDecisions();
                        Acknowledge(Note.From(signal));
                        if(!isDigest && displayed==signal && scene==Scene.AgentEvent)EndBubble(false);
                        RefreshDigest();
                        RefreshOpenGuard();
                        refreshNeeds?.Invoke();
                        NextNotice();
                    }
                }
                ScheduleDecision();
            });
        });
    }

    void ProjectDecisions()
    {
        foreach(var signal in known.Values.Where(s=>s.State is Activity.Approved or Activity.Declined))
            for(int i=0;i<notes.Length;i++)
                if(notes[i].Agent==Agent.Codex && notes[i].Session==signal.Session && notes[i].At==signal.At)
                    notes[i]=notes[i] with {State=signal.State};
    }
}
