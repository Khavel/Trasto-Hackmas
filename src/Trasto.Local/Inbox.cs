using System.Globalization;
using System.Threading.Channels;
using System.Xml;
using Trasto.Decisions;

namespace Trasto.Local;

internal sealed record LocalRun(DateTimeOffset Finished, int Total, int Passed, TrxComparison? Pair = null)
{
    internal int Failed => Total - Passed;
}

internal enum ReportStatus { Waiting, Valid, Missing, Unreadable, Outdated, Conflict, Mismatch, StalePair, WatchFailed }
internal readonly record struct Reading(ReportStatus Status, LocalRun? Run = null);

// Called only on the owning thread. Remember the high-water mark, not the contents of the report.
internal sealed class Briefing(string directory)
{
    readonly string receipt = Path.Combine(directory, "visto.local.txt");
    long seen = Load(Path.Combine(directory, "visto.local.txt"));
    LocalRun? newest;
    internal Reading Current { get; private set; }
    internal bool Saved { get; private set; } = true;

    internal void Update(Reading input)
    {
        if (input is not { Status: ReportStatus.Valid, Run: { } run })
        {
            Current = new(input.Status);
            return;
        }
        if (run.Finished.UtcTicks < seen || run.Finished < newest?.Finished)
        {
            Current = new(ReportStatus.Outdated);
            return;
        }
        // Supplying or removing a baseline is not a new run. Conflicting
        // evidence for the same two timestamps must still be rejected.
        if (run.Finished == newest?.Finished &&
            (run.Total != newest.Total || run.Passed != newest.Passed ||
                run.Pair is { } pair && newest.Pair is { } prior &&
                pair.First.Finished == prior.First.Finished && pair != prior))
        {
            Current = new(ReportStatus.Conflict);
            return;
        }
        newest = run;
        Current = input;
        if (run.Failed == 0) Acknowledge(run);
    }

    internal LocalRun? Pending(DateTimeOffset now)
    {
        var run = Current.Run;
        return run is { Failed: > 0 } && run.Finished.UtcTicks > seen &&
            run.Finished <= now && now - (run.Pair?.First.Finished ?? run.Finished) < TimeSpan.FromDays(1)
            ? run : null;
    }

    internal void Acknowledge(LocalRun run)
    {
        if (run != Current.Run || run.Finished.UtcTicks <= seen) return;
        seen = run.Finished.UtcTicks;
        var tmp = receipt + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
                writer.Write(seen.ToString(CultureInfo.InvariantCulture));
            File.Move(tmp, receipt, overwrite: true);
            Saved = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Saved = false;
            try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static long Load(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Directory!.LinkTarget != null || !info.Exists || info.Length > 32 || info.LinkTarget != null) return 0;
            return long.TryParse(File.ReadAllText(path), NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
                && ticks <= DateTimeOffset.UtcNow.UtcTicks ? ticks : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }
}

internal sealed class Inbox : IDisposable
{
    internal const string Name = "ultimo.trx";
    internal const string Baseline = "inicial.trx";
    readonly string path;
    readonly Action<Reading> publish;
    readonly FileSystemWatcher watcher;
    // Bursts collapse into one pending read of the latest file, with no background polling.
    readonly Channel<bool> changes = Channel.CreateBounded<bool>(1);
    readonly CancellationTokenSource stop = new();
    readonly Task pump;
    volatile bool failed;

    internal Inbox(string directory, Action<Reading> publish)
    {
        path = Path.Combine(directory, Name);
        this.publish = publish;
        Directory.CreateDirectory(directory);
        if (new DirectoryInfo(directory).LinkTarget != null) throw new InvalidDataException();
        watcher = new FileSystemWatcher(directory, Name)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite
        };
        watcher.Filters.Add(Baseline);
        watcher.Created += Changed;
        watcher.Changed += Changed;
        watcher.Deleted += Changed;
        watcher.Renamed += Changed;
        watcher.Error += (_, _) => { failed = true; Check(); };
        try { watcher.EnableRaisingEvents = true; }
        catch { watcher.Dispose(); stop.Dispose(); throw; }
        pump = Pump(stop.Token);
        Check();
    }

    void Changed(object sender, FileSystemEventArgs e) => Check();
    internal void Check() => changes.Writer.TryWrite(true);

    async Task Pump(CancellationToken ct)
    {
        try
        {
            while (await changes.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
            {
                await Task.Delay(320, ct).ConfigureAwait(false);
                if (!changes.Reader.TryRead(out _)) break;
                if (failed) { publish(new(ReportStatus.WatchFailed)); return; }
                var reading = Read(path);
                for (int attempt = 0; attempt < 3 && reading.Status != ReportStatus.Valid; attempt++)
                {
                    await Task.Delay(200 << attempt, ct).ConfigureAwait(false);
                    if (changes.Reader.TryPeek(out _)) break;
                    reading = Read(path);
                }
                if (!ct.IsCancellationRequested && !changes.Reader.TryPeek(out _)) publish(reading);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    internal static Reading Read(string path)
    {
        bool pairing = false;
        try
        {
            if (!string.Equals(Path.GetFileName(path), Name, StringComparison.OrdinalIgnoreCase))
                return new(ReportStatus.Unreadable);
            using var input = TrxExporter.OpenLocal(path);
            var baseline = Path.Combine(Path.GetDirectoryName(path)!, Baseline);
            FileStream earlier;
            pairing = true;
            try { earlier = TrxExporter.OpenLocal(baseline); }
            catch (FileNotFoundException)
            {
                pairing = false;
                return new(ReportStatus.Valid, TrxExporter.ReadLocal(input, DateTimeOffset.UtcNow));
            }
            using (earlier)
            {
                var now = DateTimeOffset.UtcNow;
                var pair = TrxReader.CompareDetailed(earlier, input, now);
                if (now - pair.First.Finished >= TimeSpan.FromDays(1))
                    return new(ReportStatus.StalePair);
                var run = pair.Retry;
                return new(ReportStatus.Valid, new(run.Finished, run.Total, run.Passed, pair));
            }
        }
        catch (FileNotFoundException) { return new(ReportStatus.Missing); }
        catch (Exception e) when (e is XmlException or InvalidDataException or IOException
            or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new(pairing ? ReportStatus.Mismatch : ReportStatus.Unreadable);
        }
    }

    public void Dispose()
    {
        watcher.Dispose();
        changes.Writer.TryComplete();
        stop.Cancel();
        _ = pump.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
