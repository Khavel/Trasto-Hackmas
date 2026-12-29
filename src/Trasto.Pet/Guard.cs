using Trasto.Local;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    readonly PetItem guard = new(PetRow.Guard,Ui.Guard+" · 0");
    readonly string history = Path.Combine(AppContext.BaseDirectory,"Historial");
    readonly System.Windows.Forms.Timer batch = new() { Interval=1800 };
    bool returned, isDigest, welcoming;
    DigestRow[] displayedRows=[];
    DateTimeOffset? awaySince;
    Note[] notes = [];
    readonly Dictionary<BranchItem,(DigestRow Row,int Index)> visibleGuard=[];

    void SetupGuard()
    {
        SetupPresence();
        menu.Items.Add(guard);
        guard.DropDownItems.Add(new BranchItem(Ui.StillHere,Mark.Empty) { Enabled=false });
        guard.DropDownOpening += (_,_) =>
        {
            RequestMetadata(known.Values,true);
            FillGuard();
        };
        guard.DropDownClosed += (_,_) => visibleGuard.Clear();
        batch.Tick += (_,_) => { batch.Stop(); NextNotice(); };
    }

    void ClearGroup()
    {
        pending.Clear();
        batch.Stop();
        titleGrace.Stop();
        returnCheck.Stop();
        departureCheck.Stop();
        recentBubbles.Clear();
        waitingForReturn=returned=isDigest=returnVisible=false;
        displayedRows=[];
    }

    DigestRow[] AllRows() => ledger.Rows(notes,known.Values,DateTimeOffset.UtcNow,discreet.Checked,recentBubbles.Values);

    static AgentSignal RowSignal(Note n) => new(n.Agent,n.State,n.At,n.Session==Guid.Empty ? null : n.Session);

    string RowTitle(AgentSignal signal,int index)
    {
        if (discreet.Checked) return Ui.Pick($"Thread {index}",$"Sesión {index}");
        var label=Label(signal);
        string title=Story.Name(signal,label);
        return (label?.Group ?? signal.Group) is string group ? group+" / "+title : title;
    }

    bool NeedsConfirmation(Note n) => AllowLookup && syncReads.Checked && n.Agent==Agent.Codex &&
        n.State==Activity.Finished && (plan.Unconfirmed(n) || !known.ContainsKey(RowSignal(n).FileName));

    void FillGuard()
    {
        visibleGuard.Clear();
        while(guard.DropDownItems.Count>0) guard.DropDownItems[0].Dispose();
        var rows=AllRows();
        var heading=GuardText.Heading(rows,NeedsConfirmation);
        guard.DropDownItems.Add(new BranchItem(heading.First,Mark.Action,
            ledger.Saved ? heading.Last : Ui.SeenError) { Enabled=false });
        if (rows.Length>0)
        {
            guard.DropDownItems.Add(new BranchItem(Ui.MarkAll,Mark.Seen,
                click:()=>Acknowledge(rows.Select(r=>r.Last).ToArray())));
        }
        AddShiftMenu();
        if(rows.Length>0) AddRows(guard,rows,false);
        BranchItem.LayoutBranch(guard,menuZoom,Area,366);
    }

    // Keep targets stationary while a pointer or keyboard selection may be over them.
    // Rebuild without the acknowledged rows the next time the menu opens.
    void RefreshOpenGuard()
    {
        if (!guard.DropDown.Visible || visibleGuard.Count==0) return;
        foreach (var (item,info) in visibleGuard)
        {
            if (!item.Enabled) continue;
            var n=info.Row.Last;
            if (!ledger.Unread(n))
            {
                item.Enabled=false;
                if(n.State==Activity.Waiting && known.TryGetValue(RowSignal(n).FileName,out var decision) &&
                    decision.At==n.At && decision.State is Activity.Approved or Activity.Declined)
                    item.UpdateDetail(Ui.Summary(Note.From(decision)),Ui.SeenCleared);
                else item.UpdateDetail(Ui.SeenCodex,Ui.SeenCleared);
            }
            else if (n.Agent==Agent.Codex)
            {
                var s=RowSignal(n);
                if (known.TryGetValue(s.FileName,out var current) && current.At==s.At) s=current;
                item.UpdateDetail(RowTitle(s,info.Index),GuardText.Detail(info.Row,NeedsConfirmation(n)));
            }
        }
        var left=visibleGuard.Values.Select(v=>v.Row).Where(row=>ledger.Unread(row.Last)).ToArray();
        var heading=GuardText.Heading(left,NeedsConfirmation);
        if (guard.DropDownItems[0] is BranchItem header)
            header.UpdateDetail(heading.First,ledger.Saved ? heading.Last : Ui.SeenError);
        if (left.Length==0 && guard.DropDownItems.Count>1 && guard.DropDownItems[1].Text==Ui.MarkAll)
            guard.DropDownItems[1].Enabled=false;
    }

    void AddRows(ToolStripMenuItem page,IEnumerable<DigestRow> rows,bool chronological)
    {
        int i=0;
        foreach (var row in rows)
        {
            i++;
            if (page.DropDownItems.Count >= 7)
            {
                var more=new BranchItem(chronological ? Ui.Earlier : Ui.More,Mark.Branch);
                page.DropDownItems.Add(more);
                page=more;
            }
            var n=row.Last;
            var signal=RowSignal(n);
            if (known.TryGetValue(signal.FileName,out var current) && current.At==n.At) signal=current;
            string title=RowTitle(signal,i);
            string detail=GuardText.Detail(row,!chronological && NeedsConfirmation(n));
            void Open()
            {
                if (locked || DateTimeOffset.UtcNow-signal.At>TimeSpan.FromDays(1)) return;
                if (!discreet.Checked && signal.Agent==Agent.Codex && signal.Session.HasValue)
                {
                    if (TryOpen(signal,new Card("","","",true))) return;
                    ShowAgent(signal);
                    Unavailable();
                    return;
                }
                ShowAgent(signal);
                Acknowledge(n);
            }
            var entry=new BranchItem(title,n.Agent==Agent.Codex?Mark.Codex:Mark.Claude,detail,Open,
                overlay.Badge,chronological ? null : () => Acknowledge(n));
            if (!chronological) visibleGuard[entry]=(row,i);
            page.DropDownItems.Add(entry);
        }
    }

    void ShowGuard(DigestRow[] rows,bool welcome)
    {
        if (locked || hide.Checked || rows.Length==0) return;
        returnVisible=false;
        isDigest=true;
        displayedRows=rows;
        welcoming=welcome;
        DescribeDigest();
        Play(Scene.AgentEvent);
    }

    void DescribeDigest()
    {
        var signal=RowSignal(displayedRows[0].Last);
        if (known.TryGetValue(signal.FileName,out var actual) && actual.At==signal.At) signal=actual;
        card=GuardText.Focus(displayedRows,signal,Label(signal),welcoming,discreet.Checked);
        if(signal.State!=Activity.Waiting && welcoming && !discreet.Checked && watchFrom is {} start &&
            DateTimeOffset.UtcNow-start<TimeSpan.FromDays(1) && displayedRows.All(r=>r.Last.At>start))
            card=Shift.ReturnCard(displayedRows,start);
        // A group opens the list with a click on the pet. Only one identified
        // conversation can ever get a direct arrow on the bubble.
        displayed=card.Link ? signal : null;
        displayedAgent=displayedRows.All(r=>r.Last.Agent==signal.Agent) ? signal.Agent : null;
    }

    void RefreshDigest(bool confirmed=false)
    {
        if (!isDigest || scene!=Scene.AgentEvent || frame==Story.Sleep) return;
        if(returnVisible){RefreshReturn(confirmed);return;}
        displayedRows=ledger.Remaining(displayedRows,known.Values,DateTimeOffset.UtcNow);
        if (displayedRows.Length==0) { EndBubble(confirmed); return; }
        DescribeDigest();
        Refresh();
    }

    bool TryBatch()
    {
        var now=DateTimeOffset.UtcNow;
        foreach (var key in pending.Where(kv=>now-kv.Value.At>TimeSpan.FromDays(1)).Select(kv=>kv.Key).ToArray())
            pending.Remove(key);
        foreach (var signal in pending.Values.ToArray())
            if (!ledger.Unread(Note.From(signal))) pending.Remove(signal.FileName);
        if (pending.Count==0) { returned=false; awaySince=null; return false; }
        if (!returned && pending.Values.Any(s=>s.State==Activity.Waiting)) return false;
        if (!returned && batch.Enabled) return true;
        if (!returned && pending.Count==1) return false;
        var events=pending.Values.ToArray();
        var keys=events.Select(s=>(s.Agent,s.Session)).ToHashSet();
        var start=returned && awaySince.HasValue ? awaySince.Value : events.Min(s=>s.At);
        var rows=ledger.Rows(notes.Where(n=>keys.Contains((n.Agent,(Guid?)n.Session)) && n.At>=start),
            events,now,discreet:discreet.Checked);
        bool welcome=returned;
        ledger.Announced(events.Max(s=>s.At),now);
        awaySince=null;
        pending.Clear();
        returned=false;
        batch.Stop();
        ShowGuard(rows,welcome);
        return true;
    }

    Card Individual(AgentSignal s)
    {
        var basic=Story.AgentCard(s.Agent,s,Label(s),discreet.Checked);
        if (discreet.Checked || s.State!=Activity.Finished) return basic;
        var match=notes.FirstOrDefault(n=>n.Session==s.Session && n.Agent==s.Agent && n.At==s.At);
        return match is { Hint:not Hint.None } ? basic with { Last=Ui.Summary(match)+"." } : basic;
    }
}

internal static class GuardText
{
    internal static Card Focus(DigestRow[] rows,AgentSignal signal,SessionLabel? label,bool welcome,bool discreet)
    {
        var general=CardFor(rows,true);
        if (welcome) general=general with { Title=Ui.Welcome };
        if (rows.Length==0 || discreet) return general;
        var note=rows[0].Last;
        if (signal.Agent!=note.Agent || (signal.Session??Guid.Empty)!=note.Session ||
            signal.At!=note.At || signal.State!=note.State ||
            (label?.Title??signal.Title)==null || signal.Session==null) return general;
        var basic=Story.AgentCard(signal.Agent,signal,label);
        if(signal.State==Activity.Waiting) return basic with {Link=rows.Length==1 && basic.Link};
        string? group=label?.Group??signal.Group;
        string time=signal.At.ToLocalTime().ToString("HH:mm");
        string action=Ui.Summary(note)+".";
        if (rows.Length==1)
        {
            string title=group==null ? $"{signal.Agent}   ·   {time}" : basic.Title;
            return basic with { Title=title, Last=note.Hint==Hint.None ? basic.Last : action };
        }
        // Digest.Build has already sorted permissions and failures before routine turns.
        string main=group?.ToUpperInvariant()??signal.Agent.ToString();
        return new(Ui.Pick($"{rows.Length} THREADS   ·   {main}",$"{rows.Length} HILOS   ·   {main}"),basic.First,action);
    }

    internal static Card Heading(DigestRow[] rows,Func<Note,bool> unconfirmed)
    {
        var card=CardFor(rows,false);
        int unknown=rows.Count(r=>unconfirmed(r.Last));
        return unknown==0 ? card : card with { Last=unknown==1
            ? Ui.Unknown
            : Ui.Pick($"{unknown} unconfirmed Codex threads.",$"Codex no confirma la lectura de {unknown} hilos.") };
    }

    internal static string Detail(DigestRow r,bool unconfirmed=false) =>
        (unconfirmed ? Ui.Pick("Unconfirmed","Sin confirmar")+$" · {r.Last.At.ToLocalTime():HH:mm} · {Ui.Summary(r.Last)}" :
        $"{r.Last.Agent} · {Ui.Summary(r.Last)} · {r.Last.At.ToLocalTime():HH:mm}")+
        (r.Count>1 ? $" · ×{r.Count}" : "");

    internal static Card CardFor(DigestRow[] rows,bool group)
    {
        int count=rows.Length, attention=rows.Count(r=>r.Last.Priority<4);
        int events=rows.Sum(r=>r.Count);
        string title=group ? Ui.GuardNew : Ui.GuardPending;
        if (count==0) return new(title,Ui.UpToDate,Ui.BackToSleep);
        string first=count==1 ? Ui.OnePending : Ui.Pick($"{count} unread threads",$"{count} hilos pendientes");
        string last=attention>0 ? (attention==1 ? Ui.OneReview : Ui.Pick($"{attention} need a look.",$"Hay {attention} para revisar.")) :
            group ? Ui.Notes : events==1 ? Ui.OneAlert : Ui.Pick($"{events} notes, in order.",$"{events} avisos. Te los he ordenado.");
        if (!group) last=Ui.Tap;
        if (group && count==1) last=Ui.Summary(rows[0].Last)+".";
        return new(title,first,last);
    }
}
