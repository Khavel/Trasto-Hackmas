using System.Globalization;
using System.Text.Json;
using Trasto.Decisions;

namespace Trasto.Agent;

// Explicit, local preflight. There is deliberately no account, uploader, endpoint or directory scan here.
internal sealed record Pairing(Batch Night, Batch? Again)
{
    internal static Pairing Read(string[] inputs, DateTimeOffset now)
    {
        if (inputs.Length is not (5 or 9 or 13)) throw new ArgumentException();
        int batch = Number(inputs[0]);
        var first = new List<Check>();
        var rerun = new List<Check>();
        var files = new HashSet<string>(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        Stream Open(string name)
        {
            if (!name.EndsWith(".trx", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException();
            string path = Path.GetFullPath(name);
            if (!files.Add(path) || (File.GetAttributes(path) &
                (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException();
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, FileOptions.SequentialScan);
        }
        for (int i = 1; i < inputs.Length; i += 4)
        {
            string lane = "suite-" + (first.Count + 1).ToString(CultureInfo.InvariantCulture);
            int start = Number(inputs[i]);
            using var source = Open(inputs[i+1]);
            Check Make(TrxCounts summary, int number) => new(lane, number, summary.Total, summary.Passed,
                Wire.Stamp(summary.Finished));
            if (inputs[i+2] == "-" && inputs[i+3] == "-")
            {
                var done = Make(TrxReader.Read(source, now), start);
                if (done.Total != done.Passed) throw new InvalidDataException();
                first.Add(done);
                continue;
            }

            int end = Number(inputs[i+2]);
            using var latest = Open(inputs[i+3]);
            var runs = TrxReader.CompareDetailed(source, latest, now);
            var baseline = Make(runs.First, start);
            var after = Make(runs.Retry, end) with { SharedFailures = runs.Changes.Persistent };
            if (baseline.Total == baseline.Passed || !NightMemory.Follows(baseline, after))
                throw new InvalidDataException();
            first.Add(baseline);
            rerun.Add(after);
        }
        var result = new Pairing(new(1, batch, first.ToArray()),
            rerun.Count == 0 ? null : new(1, batch, rerun.ToArray()));
        if (!result.Night.Valid(now) || result.Again?.Valid(now) == false)
            throw new InvalidDataException();
        return result;
    }

    static int Number(string input) =>
        int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value : throw new ArgumentException();

    // The manifest is the commit marker. Do not copy or consume a directory without it.
    internal void Write(string target)
    {
        string directory = Path.GetFullPath(target);
        if (Path.Exists(directory)) throw new IOException();
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException();
        void Store<T>(string name, T value)
        {
            using var stream = new FileStream(Path.Combine(directory, name), FileMode.CreateNew,
                FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, value, Wire.Strict);
            stream.Flush(flushToDisk:true);
        }
        Store("night.json", Night);
        if (Again != null) Store("again.json", Again);
        Store("shelf.json", new Shelf("night.json", Again != null ? "again.json" : null));
    }
}
