using System.Text;
using System.Text.Json;
using Trasto.Decisions;
using Trasto.Workbench;
using Xunit;

namespace Trasto.Agent.Tests;

public class PairInspectorTests
{
    static DateTimeOffset Now => Clock.Now;

    [Theory]
    [InlineData(0,3,1,0,0)]
    [InlineData(1,2,1,0,1)]
    [InlineData(3,2,0,1,0)]
    public void TheLessonGoesThroughTheSameReaderAsTheTwoSelectedFiles(int variant,
        int passed, int recovered, int persistent, int regressions)
    {
        var (a,b)=TrxExample.Make(Now,variant);
        var report=new PairReport("compared",3,2,passed,new(recovered,persistent,regressions));
        Assert.Equal(report,PairInspector.Check(a,b,Now));
        Assert.Equal(report,PairInspector.Check(b,a,Now));
        Assert.Equal(report,JsonSerializer.Deserialize(PairInspector.Example(variant),Trasto.Workbench.Session.Json.PairReport));
    }

    [Fact]
    public void EmittedSummaryExcludesAllRawDataAndTimes()
    {
        var (a,b)=TrxExample.Make(DateTimeOffset.UtcNow);
        string initial=Encoding.UTF8.GetString(a).Replace("<UnitTestResult ","<UnitTestResult computerName=\"PRIVATE_HOST\" testName=\"PRIVATE_TEST\" ");
        string recent=Encoding.UTF8.GetString(b).Replace("</TestRun>","<Output><StdOut>PRIVATE_LOG</StdOut></Output></TestRun>");
        var result=PairInspector.Compare(Encoding.UTF8.GetBytes(initial),Encoding.UTF8.GetBytes(recent));
        Assert.Equal(PairInspector.Example(1),result);
        Assert.DoesNotContain("PRIVATE",result);
        Assert.DoesNotContain("d0c0cafe",result);
        Assert.DoesNotContain("time",result,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("finish",result,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComparisonRejectsUnreadableStalePartialAndFutureEvidence()
    {
        var (a,b)=TrxExample.Make(Now);
        var stale=TrxExample.Make(Now.AddMinutes(-24*60+11));
        Assert.Equal("stale",PairInspector.Check(stale.First,b,Now).State);
        Assert.Equal("size",PairInspector.Check(null,b,Now).State);
        Assert.Equal("size",PairInspector.Check(a,[],Now).State);
        Assert.Equal("size",PairInspector.Check(a,new byte[PairInspector.Limit+1],Now).State);
        Assert.Equal("invalid",PairInspector.Check(a,a,Now).State);
        Assert.Equal("invalid",PairInspector.Check(a,b[..47],Now).State);
        Assert.Equal("invalid",PairInspector.Check(a,b,Now.AddMinutes(-2)).State);
        Assert.Equal("invalid",PairInspector.Check(a,Encoding.UTF8.GetBytes("PRIVATE_INPUT"),Now).State);
        Assert.Equal("invalid",JsonSerializer.Deserialize(PairInspector.Example(7),Trasto.Workbench.Session.Json.PairReport)!.State);
        Assert.Throws<ArgumentOutOfRangeException>(()=>TrxExample.Make(Now,2));
    }

    [Fact]
    public void FilesMayBeDifferentEncodingsAndTheirActualBytesAreRespected()
    {
        var (a,b)=TrxExample.Make(Now);
        byte[] wide=[..Encoding.Unicode.GetPreamble(),..Encoding.Unicode.GetBytes(Encoding.UTF8.GetString(b))];
        Assert.Equal(new FailureDelta(1,0,1),PairInspector.Check(wide,a,Now).Changes);
    }
}
