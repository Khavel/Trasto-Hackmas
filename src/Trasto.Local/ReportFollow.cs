using System.Diagnostics;
using System.Threading.Channels;
using System.Xml;
using Trasto.Decisions;

namespace Trasto.Local;

// All automatic results are aggregate. Only an explicit, local file can start
// a watch. No startup registration, copy, receipt, path preference or project search.
internal sealed record FollowReading(ReportStatus Status, SeriesView? Last, DateTimeOffset Until)
{
    internal bool IsCurrent(DateTimeOffset now) => Status==ReportStatus.Valid && Last!=null &&
        now<Until && now>=Last.Run.Finished && now-Last.Run.Finished<TimeSpan.FromDays(1);
    internal bool Waiting(DateTimeOffset now) => IsCurrent(now) && Last!.ShouldNotify;
}

internal sealed class ReportFollow : IDisposable
{
    static readonly TimeSpan OneDay=TimeSpan.FromDays(1);
    static readonly TimeSpan Quiet=TimeSpan.FromMilliseconds(180);
    readonly object gate=new();
    readonly Channel<bool> changes=Channel.CreateBounded<bool>(1);
    readonly CancellationTokenSource stop=new();
    FileSystemWatcher? watcher;
    readonly Action<ReportFollow> changed;
    readonly Task pump;
    readonly Timer expiry;
    readonly DateTimeOffset until;
    string? path;
    TrxSeries? state;
    ReportStatus status=ReportStatus.Valid;
    bool stopped,failed;
    long generation,lastSignal;

    internal ReportFollow(string selected, Action<ReportFollow> changed, TimeSpan? forTesting=null)
    {
        if (forTesting is { } lease && (lease<=TimeSpan.Zero || lease>OneDay))
            throw new ArgumentOutOfRangeException(nameof(forTesting));
        this.changed=changed;
        // Parse before subscribing. A second read after subscribing closes the handoff gap.
        var (result,first)=Read(selected);
        if (result!=ReportStatus.Valid) throw new InvalidDataException();
        path=Path.GetFullPath(selected);
        state=new(first!);
        TimeSpan duration=forTesting??OneDay;
        until=DateTimeOffset.UtcNow+duration;
        watcher=new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
        {
            IncludeSubdirectories=false,
            NotifyFilter=NotifyFilters.FileName|NotifyFilters.Size|NotifyFilters.LastWrite
        };
        watcher.Created+=Signal;
        watcher.Changed+=Signal;
        watcher.Deleted+=Signal;
        watcher.Renamed+=Signal;
        watcher.Error+=(_,_)=>Queue(true);
        expiry=new Timer(_=>End(notify:true),null,Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
        try { watcher.EnableRaisingEvents=true; }
        catch { watcher.Dispose(); expiry.Dispose(); stop.Dispose(); throw; }
        pump=Pump(stop.Token);
        expiry.Change(duration,Timeout.InfiniteTimeSpan);
        Queue(false,initial:true);
    }

    internal FollowReading Current
    {
        get
        {
            if (DateTimeOffset.UtcNow>=until) End(notify:false);
            lock (gate) return new(status,state?.View,until);
        }
    }

    internal bool Mark(DateTimeOffset run,bool read)
    {
        lock(gate)
        {
            var now=DateTimeOffset.UtcNow;
            return !stopped && status==ReportStatus.Valid && now<until && now>=run &&
                now-run<OneDay && state!.Mark(run,read);
        }
    }

    // On demand only. Neither the sample nor the watch state holds a display name.
    internal string? ReadHint(DateTimeOffset run)
    {
        MethodHint? request;
        string selected;
        long expected;
        lock(gate)
        {
            if (stopped || status!=ReportStatus.Valid || DateTimeOffset.UtcNow>=until) return null;
            request=state!.PrepareHint(run);
            selected=path!;
            expected=generation;
        }
        if (request==null) return null;
        try
        {
            using var input=TrxExporter.OpenLocal(selected,replaceable:true);
            string? hint=request.Read(input,DateTimeOffset.UtcNow);
            lock(gate)
                return !stopped && DateTimeOffset.UtcNow<until && expected==generation ? hint : null;
        }
        catch (Exception e) when (e is IOException or XmlException or ArgumentException or
            UnauthorizedAccessException or NotSupportedException or InvalidDataException)
        { return null; }
    }

    void Signal(object sender,FileSystemEventArgs e) => Queue(false);
    internal void Recheck() => Queue(false);

    void Queue(bool error,bool initial=false)
    {
        lock (gate)
        {
            if (stopped || failed) return;
            failed|=error;
            generation++;
            lastSignal=Stopwatch.GetTimestamp();
            if (!initial) status=ReportStatus.Waiting;
            changes.Writer.TryWrite(true);
        }
    }

    internal static (ReportStatus Status, TrxSample? Sample) Read(string file)
    {
        try
        {
            using var input=TrxExporter.OpenLocal(file,replaceable:true);
            var now=DateTimeOffset.UtcNow;
            var sample=TrxSample.Read(input,now);
            return now-sample.Counts.Finished>=OneDay
                ? (ReportStatus.Outdated,null) : (ReportStatus.Valid,sample);
        }
        catch (FileNotFoundException) { return (ReportStatus.Missing,null); }
        catch (Exception e) when (e is IOException or XmlException or ArgumentException or
            UnauthorizedAccessException or NotSupportedException or InvalidDataException)
        { return (ReportStatus.Unreadable,null); }
    }

    async Task Pump(CancellationToken ct)
    {
        try
        {
            while (await changes.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
            {
                long ticket;
                bool lost;
                string file;
                // Rename + change often arrive together. Pay for one quiet period
                // after the last signal, not one whole delay per filesystem event.
                while (true)
                {
                    TimeSpan remaining;
                    lock(gate)
                    {
                        if (stopped) return;
                        changes.Reader.TryRead(out _);
                        remaining=Quiet-Stopwatch.GetElapsedTime(lastSignal);
                        if (failed || remaining<=TimeSpan.Zero)
                        {
                            ticket=generation;
                            file=path!;
                            lost=failed;
                            if (lost) status=ReportStatus.WatchFailed;
                            break;
                        }
                    }
                    await Task.Delay((int)Math.Ceiling(remaining.TotalMilliseconds),ct).ConfigureAwait(false);
                }
                if (lost)
                {
                    Interlocked.Exchange(ref watcher,null)?.Dispose();
                    changed(this);
                    return;
                }
                if (DateTimeOffset.UtcNow>=until) { End(notify:true); return; }
                var item=Read(file);
                for (int retry=0;retry<3 && item.Sample==null;retry++)
                {
                    // An incoming write supersedes the pending retry straight away.
                    using var backoff=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    backoff.CancelAfter(200 << retry);
                    try
                    {
                        if (await changes.Reader.WaitToReadAsync(backoff.Token).ConfigureAwait(false)) break;
                        return;
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                    if (changes.Reader.TryPeek(out _) || DateTimeOffset.UtcNow>=until) break;
                    item=Read(file);
                }
                if (DateTimeOffset.UtcNow>=until) { End(notify:true); return; }
                lock (gate)
                {
                    if (stopped) return;
                    if (generation!=ticket) continue;
                    status=item.Sample is null ? item.Status :
                        state!.Update(item.Sample) switch
                        {
                            SeriesStep.InvalidOrder=>ReportStatus.Outdated,
                            SeriesStep.Mismatch=>ReportStatus.Mismatch,
                            SeriesStep.Conflict=>ReportStatus.Conflict,
                            _=>ReportStatus.Valid
                        };
                }
                changed(this);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    void End(bool notify)
    {
        lock(gate)
        {
            if (stopped) return;
            stopped=true;
            path=null;
            state=null;
            status=ReportStatus.Outdated;
        }
        expiry.Dispose();
        Interlocked.Exchange(ref watcher,null)?.Dispose();
        changes.Writer.TryComplete();
        stop.Cancel();
        _=pump.ContinueWith(_=>stop.Dispose(),TaskScheduler.Default);
        if (notify) changed(this);
    }

    public void Dispose()=>End(notify:false);
}
