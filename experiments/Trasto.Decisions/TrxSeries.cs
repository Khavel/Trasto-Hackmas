namespace Trasto.Decisions;

// Opaque, process-local. Only IDs and a failed/passed bit survive parsing.
// No project path, name, test output, exception, machine, source or XML is retained here.
public sealed class TrxSample
{
    internal Dictionary<Guid, bool> Cases { get; } = [];
    public TrxCounts Counts { get; }
    internal TrxSample(Stream input, DateTimeOffset now,Guid? show=null,Action<string?>? selected=null)
        => Counts=TrxReader.Parse(input,now,Cases,show,selected);
    public static TrxSample Read(Stream input, DateTimeOffset now) => new(input,now);

    public TrxComparison Compare(TrxSample next)
    {
        if (next.Counts.Finished <= Counts.Finished || next.Cases.Count != Cases.Count)
            throw new InvalidDataException();
        int still=0;
        foreach (var (id,failed) in Cases)
        {
            if (!next.Cases.TryGetValue(id,out bool now)) throw new InvalidDataException();
            if (failed && now) still++;
        }
        var changes=new FailureDelta(Counts.Total-Counts.Passed-still, still,
            next.Counts.Total-next.Counts.Passed-still);
        return new(Counts,next.Counts,changes);
    }

    internal bool Same(TrxSample other) => Counts==other.Counts &&
        Cases.All(t=>other.Cases.TryGetValue(t.Key,out var value) && t.Value==value);
}

// This map exists only in the desktop process. Even a stable test ID is never exported.
public sealed class PrivateTestOrder
{
    Guid[]? order;
    public string Encode(TrxSample sample)
    {
        if(sample.Cases.Count is <1 or >8192)throw new InvalidDataException();
        if(order==null)
        {
            order=sample.Cases.Keys.ToArray();
            Random.Shared.Shuffle(order);
        }
        if(sample.Cases.Count!=order.Length)throw new InvalidDataException();
        var bits=new char[order.Length];
        for(int i=0;i<order.Length;i++)
            bits[i]=sample.Cases.TryGetValue(order[i],out bool failed) ? (failed?'0':'1') : throw new InvalidDataException();
        return new string(bits);
    }
}

public enum SeriesStep { Updated, Duplicate, InvalidOrder, Mismatch, Conflict }

public sealed record SeriesView(TrxCounts Run, TrxComparison? Change, int Runs, int Pending, bool ShouldNotify);

// One explicitly selected series. A repeat is silent, including after a partial fix.
// If one failure disappears and another takes its place, the new one earns its own alert.
public sealed class TrxSeries(TrxSample initial)
{
    TrxSample last=initial;
    TrxComparison? change;
    int runs=1;
    readonly HashSet<Guid> unread=[];
    readonly HashSet<Guid> offered=[];
    public SeriesView View => new(last.Counts,change,runs,unread.Count,unread.Count>offered.Count);

    public SeriesStep Update(TrxSample next)
    {
        if (next.Counts.Finished < last.Counts.Finished) return SeriesStep.InvalidOrder;
        if (next.Counts.Finished == last.Counts.Finished)
            return last.Same(next) ? SeriesStep.Duplicate : SeriesStep.Conflict;

        TrxComparison pair;
        try { pair=last.Compare(next); }
        catch (InvalidDataException) { return SeriesStep.Mismatch; }

        foreach (var (id,failed) in next.Cases)
        {
            if (!failed) { unread.Remove(id); offered.Remove(id); }
            else if (!last.Cases[id]) unread.Add(id);
        }
        // Keep the last meaningful change through quiet reruns.
        if (pair.Changes is { Recovered:>0 } or { Regressions:>0 }) change=pair;
        last=next;
        runs++;
        return SeriesStep.Updated;
    }

    // The automatic path never calls this. The reader must re-open the selected file,
    // find one failed test and confirm that it is still the exact same run.
    public MethodHint? PrepareHint(DateTimeOffset expected)
    {
        if (last.Counts.Finished!=expected) return null;
        Guid id=unread.Count>0 ? unread.First() : last.Cases.FirstOrDefault(entry=>entry.Value).Key;
        return id==Guid.Empty ? null : new MethodHint(last,id);
    }

    // A card being displayed is not evidence that the user read it. Actions are scoped
    // to the exact run, so a stale click cannot acknowledge later failures.
    public bool Mark(DateTimeOffset expected, bool read)
    {
        if (expected!=last.Counts.Finished) return false;
        if (read) { unread.Clear(); offered.Clear(); }
        else offered.UnionWith(unread);
        return true;
    }
}

// Kept separate from SeriesView and receipt serialization. Only requested by a deliberate
// click. Never show arguments, assembly, namespace, class, stack or custom display text.
public sealed class MethodHint
{
    readonly TrxSample expected;
    readonly Guid requested;
    internal MethodHint(TrxSample expected,Guid requested) { this.expected=expected; this.requested=requested; }

    public string? Read(Stream input,DateTimeOffset now)
    {
        if (now-expected.Counts.Finished>=TimeSpan.FromDays(1)) return null;
        string? hint=null;
        var check=new TrxSample(input,now,requested,name=>hint=SimpleIdentifier(name));
        return expected.Same(check) ? hint : null;
    }

    static string? SimpleIdentifier(string? raw)
    {
        if (raw is not {Length:>0 and <=1024}) return null;
        var name=raw.AsSpan();
        int args=name.IndexOf('(');
        if (args>=0) name=name[..args];
        int dot=name.LastIndexOf('.');
        if (dot<=0 || name.Length-dot-1 is <1 or >64) return null;
        bool start=true;
        foreach (char c in name)
        {
            if (c=='.' && !start) {start=true;continue;}
            if (!(char.IsAsciiLetter(c) || c=='_' || !start && char.IsAsciiDigit(c))) return null;
            start=false;
        }
        return name[(dot+1)..].ToString();
    }
}
