using System.Globalization;
using System.Xml;

namespace Trasto.Decisions;

public sealed record TrxCounts(DateTimeOffset Finished, int Total, int Passed);

public sealed record FailureDelta(int Recovered, int Persistent, int Regressions);
public sealed record TrxComparison(TrxCounts First, TrxCounts Retry, FailureDelta Changes);

// Compare test identities in memory. A local one-shot preview can opt into just
// one method identifier. Aggregate readers never request names or logs.
public static class TrxReader
{
    const string Trx = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

    public static TrxCounts Read(Stream stream, DateTimeOffset now) => Parse(stream, now, null);

    public static (TrxCounts First, TrxCounts Retry) Compare(Stream first, Stream retry, DateTimeOffset now,
        bool sortByTime = false)
    {
        var detailed = CompareDetailed(first, retry, now, sortByTime);
        return (detailed.First, detailed.Retry);
    }

    // The test IDs and outcomes are scoped to this comparison. Match unchanged
    // IDs even when the runner enumerates them in a different order.
    public static TrxComparison CompareDetailed(Stream first, Stream retry, DateTimeOffset now,
        bool sortByTime = false)
    {
        var before = TrxSample.Read(first, now);
        var after = TrxSample.Read(retry, now);
        if (sortByTime && after.Counts.Finished < before.Counts.Finished) (before,after)=(after,before);
        return before.Compare(after);
    }

    // Only flat, finished runs. Never infer failures from skipped tests.
    internal static TrxCounts Parse(Stream stream, DateTimeOffset now, Dictionary<Guid, bool>? suite,
        Guid? showMethod=null, Action<string?>? selected=null)
    {
        using var xml = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 16 * 1024 * 1024
        });
        if (xml.MoveToContent() != XmlNodeType.Element || !xml.IsStartElement("TestRun", Trx))
            throw new InvalidDataException();

        DateTimeOffset? finish = null;
        string? outcome = null;
        string? section = null;
        int? total = null, expectedPassed = null;
        int passed = 0, failed = 0, errorNotices = 0;
        bool results = false;
        while (xml.Read())
        {
            if (xml.Depth > 64) throw new InvalidDataException();
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.Depth == 1) section = xml.LocalName;
            if (xml.NamespaceURI != Trx)
            {
                if (xml.Depth <= 2 || xml.LocalName is "UnitTestResult" or "InnerResults") throw new InvalidDataException();
                continue;
            }
            switch (xml.Depth, section, xml.LocalName)
            {
                case (1, _, "Times"):
                    if (finish != null) throw new InvalidDataException();
                    var start = Timestamp(xml.GetAttribute("start"));
                    finish = Timestamp(xml.GetAttribute("finish"));
                    if (finish < start || finish > now) throw new InvalidDataException();
                    break;
                case (1, _, "Results"):
                    if (results) throw new InvalidDataException();
                    results = true;
                    break;
                case (2, "Results", "UnitTestResult"):
                    string? status = xml.GetAttribute("outcome");
                    if (suite != null)
                    {
                        if (!Guid.TryParseExact(xml.GetAttribute("testId"), "D", out var id)
                            || id == Guid.Empty || !suite.TryAdd(id,status=="Failed")) throw new InvalidDataException();
                        if (status=="Failed" && id==showMethod) selected?.Invoke(xml.GetAttribute("testName"));
                    }
                    switch (status)
                    {
                        case "Passed": passed++; break;
                        case "Failed": failed++; break;
                        default: throw new InvalidDataException();
                    }
                    break;
                case (2, "Results", _):
                case (_, _, "UnitTestResult" or "InnerResults"):
                    throw new InvalidDataException();
                case (1, _, "ResultSummary"):
                    if (outcome != null) throw new InvalidDataException();
                    outcome = xml.GetAttribute("outcome") ?? throw new InvalidDataException();
                    break;
                case (2, "ResultSummary", "Counters"):
                    if (total != null) throw new InvalidDataException();
                    total = Count(xml, "total");
                    if (total <= 0 || total != Count(xml, "executed")
                        || total != (long)Count(xml, "passed") + Count(xml, "failed"))
                        throw new InvalidDataException();
                    expectedPassed = Count(xml, "passed");
                    foreach (var name in new[] { "aborted", "error", "timeout", "notExecuted",
                        "inconclusive", "notRunnable", "passedButRunAborted", "disconnected",
                        "warning", "completed", "inProgress", "pending" })
                        if (xml.GetAttribute(name) is not null && Count(xml, name) != 0)
                            throw new InvalidDataException();
                    break;
                case (_, "ResultSummary", "RunInfo"):
                    // xUnit also logs failed tests here. Never count them a second time.
                    switch (xml.GetAttribute("outcome"))
                    {
                        case "Information": break;
                        case "Error": errorNotices++; break;
                        default: throw new InvalidDataException();
                    }
                    break;
            }
        }
        if (!results || finish is null || total != passed + failed || expectedPassed != passed || errorNotices > failed
            || (failed > 0 ? outcome != "Failed" : outcome is not ("Completed" or "Passed")))
            throw new InvalidDataException();
        return new(finish.Value.ToUniversalTime(), passed + failed, passed);
    }

    static int Count(XmlReader xml, string field) =>
        int.TryParse(xml.GetAttribute(field), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value : throw new InvalidDataException();

    static DateTimeOffset Timestamp(string? value) =>
        DateTimeOffset.TryParseExact(value,
            ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var result)
            ? result : throw new InvalidDataException();
}
