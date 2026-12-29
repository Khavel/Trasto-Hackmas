using System.Globalization;
using System.Text;

namespace Trasto.Decisions;

// A deliberately small synthetic pair. By default, the two runs have the same size, the
// same number of failures and different failing cases. No user files needed.
public static class TrxExample
{
    public static (byte[] First, byte[] Retry) Make(DateTimeOffset now, int failingOnRetry = 1)
    {
        if (failingOnRetry is not (0 or 1 or 3)) throw new ArgumentOutOfRangeException(nameof(failingOnRetry));
        static byte[] Report(DateTimeOffset time, int missing)
        {
            string at = time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            string Row(int i) => $"""
                <UnitTestResult testId="d0c0cafe-cc11-4024-8ffe-47ec0000000{i}" outcome="{(i == missing ? "Failed" : "Passed")}"/>
                """;
            int failures = missing==0 ? 0 : 1;
            return Encoding.UTF8.GetBytes($"""
                <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                <Times start="{at}" finish="{at}" />
                <Results>{Row(1)}{Row(2)}{Row(3)}</Results>
                <ResultSummary outcome="{(failures==0 ? "Completed" : "Failed")}">
                <Counters total="3" executed="3" passed="{3-failures}" failed="{failures}" />
                </ResultSummary>
                </TestRun>
                """);
        }
        return (Report(now.AddMinutes(-11), 3), Report(now.AddMinutes(-1), failingOnRetry));
    }

    public static TrxComparison Compare(DateTimeOffset now)
    {
        var (before, after) = Make(now);
        using var a = new MemoryStream(before);
        using var b = new MemoryStream(after);
        return TrxReader.CompareDetailed(a,b,now);
    }
}
