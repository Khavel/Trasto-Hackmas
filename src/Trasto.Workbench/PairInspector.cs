using System.Text.Json;
using System.Xml;
using Trasto.Decisions;

namespace Trasto.Workbench;

// No document paths, timestamps, identifiers, logs, or exception messages
// cross back to JavaScript. Pair reports have no entry in the simulation's log.
internal sealed record PairReport(string State, int Total = 0, int FirstPassed = 0,
    int LatestPassed = 0, FailureDelta? Changes = null);

public static class PairInspector
{
    internal const int Limit = 2 * 1024 * 1024;

    static string Encode(PairReport output) => JsonSerializer.Serialize(output,Session.Json.PairReport);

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
