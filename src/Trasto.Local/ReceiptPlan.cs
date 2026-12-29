namespace Trasto.Local;

// No permanent polling. One entry per known local thread. Time bounds are derived from
// the event rather than the timer, which can run late after suspension.
internal sealed class ReceiptPlan
{
    internal sealed record Job(AgentSignal Signal,DateTimeOffset SentAt,bool Sync);
    sealed class State(AgentSignal signal)
    {
        internal AgentSignal Signal=signal;
        internal DateTimeOffset? Due, Hold;
        internal bool Sync, InFlight, RefreshRequested, Unconfirmed;
        internal DateTimeOffset Last;
    }

    readonly Dictionary<Guid,State> entries=[];
    internal DateTimeOffset? Next => entries.Values.Where(v=>!v.InFlight).Select(v=>v.Due).Min();
    internal int Count => entries.Count;
    internal void Clear() => entries.Clear();
    internal void Remove(Guid id) => entries.Remove(id);
    internal bool Unconfirmed(Note note) => note.Agent==Agent.Codex && note.State==Activity.Finished &&
        entries.TryGetValue(note.Session,out var e) && e.Sync && e.Signal.At==note.At && e.Unconfirmed;

    internal static bool Eligible(AgentSignal s) =>
        s.Agent==Agent.Codex && s.Session is Guid id && id!=Guid.Empty && s.State==Activity.Finished;

    internal void Enqueue(AgentSignal signal,DateTimeOffset now,bool sync,bool force)
    {
        if (signal.Agent!=Agent.Codex || signal.Session is not Guid id || id==Guid.Empty ||
            signal.State==Activity.Started || signal.At>now || now-signal.At>TimeSpan.FromDays(1)) return;
        sync &= Eligible(signal);
        if (!entries.TryGetValue(id,out var entry) || entry.Signal.At<signal.At)
        {
            entry=entries[id]=new State(signal);
        }
        else
        {
            if (entry.Signal.At!=signal.At) return;
            if (entry.Last!=default && (!force || now-entry.Last<TimeSpan.FromSeconds(1))) return;
            if (entry.InFlight)
            {
                if (sync && force && entry.Sync) entry.RefreshRequested=true;
                return;
            }
        }
        entry.Due=now;
        entry.Sync=sync;
        if(sync) entry.Hold=now.AddMilliseconds(1200);
    }

    internal Job[] Start(DateTimeOffset now)
    {
        foreach (var id in entries.Where(p=>!p.Value.InFlight &&
            (p.Value.Signal.At>now || now-p.Value.Signal.At>TimeSpan.FromDays(1))).Select(p=>p.Key).ToArray())
            entries.Remove(id);
        List<Job> work=[];
        foreach (var e in entries.Values.Where(s=>!s.InFlight && s.Due<=now)
            .OrderByDescending(s=>s.Signal.At).Take(SessionInbox.Limit))
        {
            e.Due=null;
            e.RefreshRequested=false;
            e.InFlight=true;
            e.Last=now;
            work.Add(new(e.Signal,now,e.Sync));
        }
        return work.ToArray();
    }

    internal void Ignore(Guid id,DateTimeOffset through)
    {
        if (!entries.TryGetValue(id,out var entry) || entry.Signal.At>through) return;
        entry.Hold=entry.Due=null;
        entry.Sync=entry.RefreshRequested=entry.Unconfirmed=false;
    }

    internal DateTimeOffset? HoldUntil(IEnumerable<AgentSignal> queue,DateTimeOffset now)
    {
        DateTimeOffset? until=null;
        foreach (var signal in queue)
        {
            if (signal.State is Activity.Waiting or Activity.Failed) return null;
            if (!Eligible(signal) || !entries.TryGetValue(signal.Session!.Value,out var entry) ||
                entry.Signal.At!=signal.At || entry.Hold is not { } hold || hold<=now) continue;
            if (until==null || hold>until) until=hold;
        }
        return until;
    }

    internal bool Complete(Job job,CodexReceipt? receipt,AgentSignal? current,DateTimeOffset now)
    {
        if (job.Signal.Session is not Guid id || !entries.TryGetValue(id,out var e) ||
            e.Signal.At!=job.Signal.At || !e.InFlight || e.Last!=job.SentAt) return false;
        e.InFlight=false;
        e.Hold=null;
        if (!e.Sync || !job.Sync || current?.At!=job.Signal.At || current.Agent!=Agent.Codex ||
            current.State!=Activity.Finished || current.Session!=id || now-current.At>TimeSpan.FromDays(1))
            return false;
        var action=receipt?.Decide(job.Signal,current,job.SentAt) ?? Disposition.Keep;
        e.Unconfirmed=action==Disposition.Keep && receipt?.Flag!=ReadFlag.Unread;
        if (action==Disposition.Dismiss)
        {
            e.Sync=false;
            return true;
        }
        if (action==Disposition.Retry)
        {
            var mature=current.At+CodexReceipt.Grace+TimeSpan.FromMilliseconds(100);
            e.Due=mature>now ? mature : now;
            if (receipt?.Flag==ReadFlag.Read) e.Hold=mature.AddMilliseconds(1200);
            return false;
        }
        // A menu check at +2s must not consume the scheduled +15s/+92s checks.
        // If a slow request crosses a deadline, do one catch-up, not a series.
        if (e.RefreshRequested) e.Due=now;
        else if (job.SentAt<current.At.AddSeconds(15)) e.Due=current.At.AddSeconds(15);
        else if (job.SentAt<current.At.AddSeconds(92)) e.Due=current.At.AddSeconds(92);
        if (e.Due<now) e.Due=now;
        return false;
    }
}
