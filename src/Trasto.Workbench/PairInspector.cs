using System.Text.Json;
using System.Xml;
using Trasto.Decisions;
using Trasto.Engine;

namespace Trasto.Workbench;

// No document paths, timestamps, identifiers, logs, or exception messages
// cross back to JavaScript. Pair reports have no entry in the simulation's log.
internal sealed record PairReport(string State, int Total = 0, int FirstPassed = 0,
    int LatestPassed = 0, FailureDelta? Changes = null);

public static class PairInspector
{
    internal const int Limit = 2 * 1024 * 1024;

    static string Encode(PairReport output) => JsonSerializer.Serialize(output,Session.Json.PairReport);

    // Editable shop fixture. The three bits select failed tests, in display
    // order. No user file, command, credential or remote call on this route.
    public static string TryShift(int failed)
    {
        if (failed is < 0 or > 7) return Encode(new("invalid"));
        var now = DateTimeOffset.UtcNow;
        const string series = "c0ffeec0ffeec0ffeec0ffeec0ffee01";
        var first = new NightFrame(series, 1, Wire.Stamp(now.AddMinutes(-2)), "110");
        var bits = new string(Enumerable.Range(0, 3).Select(i => (failed & (1 << i)) == 0 ? '1' : '0').ToArray());
        var next = new NightFrame(series, 2, Wire.Stamp(now.AddMinutes(-1)), bits);
        var changes = NightMemory.Changes([new Comparison(first.ToCheck(), next.ToCheck(first))]);
        return Encode(new("compared", 3, first.Passed, next.Passed, changes));
    }

    public static string Example(int variant)
    {
        if (variant is not (0 or 1 or 3)) return Encode(new("invalid"));
        var now = DateTimeOffset.UtcNow;
        var sample = TrxExample.Make(now,variant);
        return Encode(Check(sample.First,sample.Retry,now));
    }

    public static string Compare(byte[] before, byte[] after) =>
        Encode(Check(before,after,DateTimeOffset.UtcNow));

    internal static PairReport Check(byte[]? before, byte[]? after, DateTimeOffset now)
    {
        if (before is not { Length: >0 and <=Limit } || after is not { Length: >0 and <=Limit })
            return new("size");
        try
        {
            using var a = new MemoryStream(before,writable:false);
            using var b = new MemoryStream(after,writable:false);
            var pair = TrxReader.CompareDetailed(a,b,now,sortByTime:true);
            if (now - pair.First.Finished >= TimeSpan.FromDays(1)) return new("stale");
            return new("compared",pair.First.Total,pair.First.Passed,pair.Retry.Passed,pair.Changes);
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException or IOException or
            ArgumentException or FormatException or NotSupportedException)
        {
            return new("invalid");
        }
    }
}
