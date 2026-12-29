using System.Runtime.InteropServices;
using Trasto.Local;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    readonly ReadLedger ledger;
    readonly System.Windows.Forms.Timer returnCheck = new() { Interval=4000 };
    readonly System.Windows.Forms.Timer departureCheck = new() { Interval=92_000 };
    readonly Dictionary<string,AgentSignal> recentBubbles = [];
    bool waitingForReturn;
    bool ReportWaiting => !discreet.Checked && briefing.Pending(DateTimeOffset.UtcNow)!=null;
    bool NoNoticeWaiting => pending.Count==0 && !DeskWaiting && !ReportWaiting && !FollowWaiting;

    [StructLayout(LayoutKind.Sequential)]
    struct InputStamp { public uint Size, Last; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputStamp info);

    // Query only elapsed inactivity of this session. No key, pointer, window or application data.
    readonly Func<uint?> idleTime;
    internal static uint? WindowsIdle()
    {
        InputStamp stamp=new() { Size=(uint)Marshal.SizeOf<InputStamp>() };
        return GetLastInputInfo(ref stamp) ? Absence.Elapsed(unchecked((uint)Environment.TickCount),stamp.Last) : null;
    }

    void SetupPresence()
    {
        returnCheck.Tick += (_,_) =>
        {
            if (locked || hide.Checked || !automatic.Checked || NoNoticeWaiting)
            {
                returnCheck.Stop();
                waitingForReturn=false;
                return;
            }
            if (idleTime() is not uint elapsed || Absence.IsAway(elapsed)) return;
            returnCheck.Stop();
            waitingForReturn=false;
            ReturnFromBreak(awaySince);
        };
        departureCheck.Tick += (_,_) =>
        {
            departureCheck.Stop();
            if (!locked && idleTime() is uint elapsed && Absence.IsAway(elapsed))
                RequeueMissed(DateTimeOffset.UtcNow.AddMilliseconds(-elapsed));
            else recentBubbles.Clear();
            if (!locked) NextNotice();
        };
    }

    internal bool WaitingForReturn=>waitingForReturn;
    internal Card? ReturnNotice=>returnVisible && frame!=Story.Sleep ? card : null;

    internal Card? ReturnFromBreak(DateTimeOffset? since)
    {
        awaySince=since;
        returned=true;
        ReadAgents(false,defer:true);
        ReadDesk();
        NextNotice();
        return returnVisible?card:null;
    }

    void RequeueMissed(DateTimeOffset? since=null)
    {
        if (automatic.Checked && !hide.Checked)
            foreach (var (key,s) in recentBubbles)
                if ((since==null || s.At>=since) && known.TryGetValue(key,out var current) && current.At==s.At && ledger.Unread(Note.From(s)))
                    pending.TryAdd(key,s);
        recentBubbles.Clear();
        departureCheck.Stop();
    }

    bool WaitForReturn()
    {
        if (NoNoticeWaiting || returned) return false;
        if (waitingForReturn) return true;
        if (idleTime() is not uint elapsed || !Absence.IsAway(elapsed)) return false;
        awaySince=DateTimeOffset.UtcNow.AddMilliseconds(-elapsed);
        waitingForReturn=true;
        returnCheck.Start();
        return true;
    }

    void Delivered(AgentSignal s)
    {
        ledger.Announced(s.At,DateTimeOffset.UtcNow);
        // An ordinary bubble can arrive just after the person walked away. Recheck once.
        if (returned) return;
        recentBubbles[s.FileName]=s;
        departureCheck.Stop();
        departureCheck.Start();
    }

    void ResumeGuard()
    {
        if (!automatic.Checked) { Rest(); return; }
        var rows=AllRows().Where(r=>r.Last.At>ledger.Delivered).ToArray();
        foreach (var row in rows)
        {
            var s=RowSignal(row.Last);
            pending[s.FileName]=known.TryGetValue(s.FileName,out var current) && current.At==s.At ? current : s;
        }
        if (NoNoticeWaiting)
        {
            Play(!offscreen && FirstLook.Invite(AppContext.BaseDirectory,discreet.Checked,PermissionShowing)
                ? Scene.Intro : Scene.Hello);
            return;
        }
        Rest();
        returned=!Absence.IsAway(idleTime());
        NextNotice();
        if (waitingForReturn) Rest();
    }

    void Acknowledge(params Note[] entries)
    {
        var now=DateTimeOffset.UtcNow;
        if(AllowShift)
            foreach(var entry in entries.DistinctBy(n=>(n.Agent,n.Session)).Where(ledger.Unread))
            {
                var current=known.GetValueOrDefault(RowSignal(entry).FileName);
                bool answered=current?.At==entry.At && current.State is Activity.Approved or Activity.Declined;
                bin.Add(SourceOf(entry.Agent),answered?Filed.Answered:Filed.Reviewed,now);
            }
        ledger.Mark(entries,now);
        foreach (var n in entries)
        {
            if (n.Agent==Agent.Codex) plan.Ignore(n.Session,n.At);
            string key=RowSignal(n).FileName;
            if (pending.TryGetValue(key,out var p) && p.At<=n.At) pending.Remove(key);
            if (recentBubbles.TryGetValue(key,out var r) && r.At<=n.At) recentBubbles.Remove(key);
        }
        if (NoNoticeWaiting)
        {
            waitingForReturn=false;
            returnCheck.Stop();
        }
        if (recentBubbles.Count==0) departureCheck.Stop();
        UpdateBadge();
    }

    void UpdateBadge()
    {
        guard.Text=Ui.Guard+" · "+AllRows().Length;
        ScheduleDecision();
    }
}
