using System.Text.Json;

namespace Trasto.Local;

// Every acknowledgement is a high-water mark for exactly one provider and thread.
// Keeping the event's timestamp prevents a click in an old menu from clearing a newer reply.
internal sealed class ReadLedger
{
    internal sealed record Receipt(Agent Agent,Guid Session,DateTimeOffset Through);
    internal sealed record Snapshot(DateTimeOffset Since,DateTimeOffset Delivered,Receipt[] Seen);
    readonly string path;
    readonly Dictionary<(Agent,Guid),DateTimeOffset> seen = [];
    readonly DateTimeOffset since;
    internal DateTimeOffset Delivered { get; private set; }
    internal bool Saved { get; private set; } = true;

    internal ReadLedger(string path,DateTimeOffset now,bool initialize=true)
    {
        this.path=path;
        since=Delivered=now;
        try
        {
            var file=new FileInfo(path);
            if (file is { Exists:true, LinkTarget:null, Length:>0 and <131072 })
            {
                var data=JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path));
                if (data is { Seen.Length:<=512 } && data.Since<=now && data.Delivered<=now && data.Delivered>=data.Since)
                {
                    since=data.Since;
                    Delivered=data.Delivered;
                    foreach (var item in data.Seen)
                        if (item!=null && Enum.IsDefined(item.Agent) && item.Through<=now && item.Through>now.AddDays(-1))
                            seen[(item.Agent,item.Session)]=item.Through;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        if (initialize) Save(now);
    }

    internal bool Unread(Note n) => n.At>since && n.At>seen.GetValueOrDefault((n.Agent,n.Session));

    // A summary is a snapshot, not a second view of the entire inbox. Refresh it
    // in place, never borrowing an older item or a later reply to the same thread.
    internal DigestRow[] Remaining(IEnumerable<DigestRow> snapshot,IEnumerable<AgentSignal> latest,DateTimeOffset now)
    {
        var superseded=latest.ToLookup(s=>(s.Agent,s.Session ?? Guid.Empty));
        return snapshot.Where(row=>Unread(row.Last) && row.Last.At>=now.AddDays(-1) &&
            !superseded[(row.Last.Agent,row.Last.Session)].Any(s=>s.At>row.Last.At)).ToArray();
    }

    internal DigestRow[] Rows(IEnumerable<Note> notes,IEnumerable<AgentSignal> signals,DateTimeOffset now,bool discreet,
        IEnumerable<AgentSignal>? justShown=null)
    {
        var rows=Digest.Build(notes.Where(Unread),signals.Where(s=>Unread(Note.From(s))),now,discreet:discreet);
        if (justShown==null) return rows;
        var fresh=justShown.Where(s=>now-s.At<TimeSpan.FromMilliseconds(Absence.AwayMs))
            .Select(s=>(s.Agent,s.Session ?? Guid.Empty,s.At)).ToHashSet();
        return rows.Where(r=>r.Last.Priority<4 || r.Count>1 ||
            !fresh.Contains((r.Last.Agent,r.Last.Session,r.Last.At))).ToArray();
    }

    internal void Mark(IEnumerable<Note> entries,DateTimeOffset now)
    {
        foreach (var n in entries)
            if (n.At<=now && Unread(n)) seen[(n.Agent,n.Session)]=n.At;
        Save(now);
    }

    internal void Announced(DateTimeOffset at,DateTimeOffset now)
    {
        if (at<=Delivered || at>now) return;
        Delivered=at;
        Save(now);
    }

    void Save(DateTimeOffset now)
    {
        foreach (var key in seen.Where(k=>k.Value<=now.AddDays(-1)).Select(k=>k.Key).ToArray()) seen.Remove(key);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            var entries=seen.OrderByDescending(k=>k.Value).Take(512)
                .Select(k=>new Receipt(k.Key.Item1,k.Key.Item2,k.Value)).ToArray();
            using (var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(stream,new Snapshot(since,Delivered,entries));
            File.Move(temp,path,true);
            Saved=true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Saved=false;
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}

internal static class Absence
{
    internal const uint AwayMs=90_000;
    // Windows reports 32-bit millisecond ticks. Subtraction wraps about every 49 days.
    internal static uint Elapsed(uint now,uint last)
    {
        uint diff=unchecked(now-last);
        return diff>uint.MaxValue-60_000 ? 0 : diff;
    }
    internal static bool IsAway(uint? elapsed) => elapsed is >=AwayMs;
}
