using System.Net;
using Trasto.Decisions;
using Xunit;

namespace Trasto.Box.Tests;

public sealed class ReportTests
{
    const string Gateway = "http://sprite.internal/v1/gateway/box/test_abc-12";
    const string PathToReport = Gateway + "/2.0/files/123/content";
    const string Signed = "https://dl.boxcloud.com/d/1/fake/download";
    const string Seen = "2026-12-26T06:00:00Z";
    static readonly string Example = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "night.json"));

    [Fact]
    public async Task IsolatedControlCannotClaimBoxEvidence()
    {
        using var sample = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Example));
        var result = await ReportReader.CheckInputAsync(sample, Seen, new Clock(), CancellationToken.None);
        Assert.Equal(new Decision("alert", "tests-failed", "stdin:tests#run-43", Failed: 2), result);
    }

    sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);
    }

    sealed class Replies(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        public List<string> Calls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Null(req.Headers.Authorization);
            Assert.False(req.Headers.Contains("Cookie"));
            Assert.Null(req.Content);
            Calls.Add(req.RequestUri!.AbsoluteUri);
            return Task.FromResult(responses[Calls.Count - 1]);
        }
    }

    static async Task<Decision> Read(Replies replies, string? gateway = Gateway, string file = "123", string seen = Seen)
    {
        using var client = new HttpClient(replies);
        return await ReportReader.ReadAsync(client, gateway, file, seen, new Clock(), CancellationToken.None);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task MissingGatewayIsDistinctFromBadConfigAndSendsNothing(string? gateway)
    {
        var replies = new Replies();
        Assert.Equal(new Decision("unknown", "missing-gateway"), await Read(replies, gateway));
        Assert.Empty(replies.Calls);
    }

    static HttpResponseMessage Ok(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };
    static HttpResponseMessage Redirect(string link) => new(HttpStatusCode.Found)
    {
        Headers = { Location = new Uri(link, UriKind.RelativeOrAbsolute) }
    };

    sealed class NonSeekable(int size) : MemoryStream(new byte[size])
    {
        public override bool CanSeek => false;
    }

    [Theory]
    [InlineData(false,16384,true)]
    [InlineData(false,16385,false)]
    [InlineData(true,16385,true)]
    [InlineData(true,2097152,true)]
    [InlineData(true,2097153,false)]
    public async Task StreamingReadsHonorTheSelectedCapAfterRedirect(bool raw, int size, bool accepted)
    {
        var reply = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new NonSeekable(size)) };
        Assert.Null(reply.Content.Headers.ContentLength);
        var replies = new Replies(Redirect(Signed),reply);
        using var client = new HttpClient(replies);
        var result = await new BoxTransport(client,Gateway).GetAsync("123",default,report:raw);
        Assert.Equal([PathToReport,Signed],replies.Calls);
        Assert.Equal(2,result.Calls);
        if (accepted)
        {
            Assert.Null(result.Error);
            Assert.Equal(size,result.Bytes!.Length);
        }
        else
        {
            Assert.Null(result.Bytes);
            Assert.Equal("too-large",result.Error);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5000)]
    public async Task TheSizeOfTheReceivedFileMustMatchTheDeclaration(long declared)
    {
        var reply = Ok("small file");
        reply.Content.Headers.ContentLength = declared;
        var replies = new Replies(reply);
        using var client = new HttpClient(replies);
        var result = await new BoxTransport(client,Gateway).GetAsync("123",default,report:true);
        Assert.Null(result.Bytes);
        Assert.Equal("invalid-response",result.Error);
        Assert.Single(replies.Calls);
    }

    [Fact]
    public async Task ProcessesReportAfterOneSignedRedirect()
    {
        var replies = new Replies(Redirect(Signed), Ok(Example));
        var result = await Read(replies);
        Assert.Equal([PathToReport, Signed], replies.Calls);
        Assert.Equal(new Decision("alert", "tests-failed", "box:tests#run-43", Failed: 2), result);
    }

    [Fact]
    public async Task DirectReportChangesResultAndRespectsLastSeen()
    {
        var replies = new Replies(Ok(Example.Replace("38", "40")));
        Assert.Equal("all-passed", (await Read(replies, Gateway + "/")).Reason);
        Assert.Equal([PathToReport], replies.Calls);
        Assert.Equal("already-seen", (await Read(new(Ok(Example)), seen: "2026-12-26T07:30:00Z")).Reason);
    }

    [Theory]
    [InlineData("https://dl.boxcloud.com.fake.invalid/d/1/fake")]
    [InlineData("https://dl.boxcloud.com:123/d/1/fake")]
    [InlineData("https://user@dl.boxcloud.com/d/1/fake")]
    [InlineData("http://dl.boxcloud.com/d/1/fake")]
    [InlineData("http://sprite.internal/v1/gateway/list")]
    [InlineData("/relative")]
    public async Task BlocksOtherLocations(string location)
    {
        var replies = new Replies(Redirect(location));
        Assert.Equal("blocked-redirect", (await Read(replies)).Reason);
        Assert.Single(replies.Calls);
    }

    [Fact]
    public async Task NoFollowUpToSecondRedirect()
    {
        var replies = new Replies(Redirect(Signed), Redirect(Signed));
        Assert.Equal("unexpected-status", (await Read(replies)).Reason);
        Assert.Equal(2, replies.Calls.Count);
    }

    [Theory]
    [InlineData(401, "access-denied")]
    [InlineData(403, "access-denied")]
    [InlineData(404, "missing-report")]
    [InlineData(429, "retry-later")]
    [InlineData(202, "retry-later")]
    [InlineData(400, "unexpected-status")]
    [InlineData(408, "http-408")]
    [InlineData(500, "http-500")]
    [InlineData(501, "unexpected-status")]
    [InlineData(502, "http-502")]
    [InlineData(503, "http-503")]
    [InlineData(504, "http-504")]
    public async Task SanitizesFailures(int status, string reason)
    {
        var message = Ok("sensitive body");
        message.StatusCode = (HttpStatusCode)status;
        Assert.Equal(new Decision("unknown", reason), await Read(new(message)));
    }

    [Theory]
    [InlineData("120")]
    [InlineData("invalid")]
    public async Task ServerBackoffSuppressesAutomaticRetry(string hint)
    {
        var response=Ok("private");
        response.StatusCode=HttpStatusCode.ServiceUnavailable;
        Assert.True(response.Headers.TryAddWithoutValidation("Retry-After", hint));
        Assert.Equal("retry-later",(await Read(new(response))).Reason);
    }

    [Fact]
    public async Task RejectsArbitraryGatewaysAndIdsBeforeAnyRequest()
    {
        Assert.Equal("invalid-config", (await Read(new(), "https://api.box.com")).Reason);
        Assert.Equal("invalid-config", (await Read(new(), Gateway + "/../list")).Reason);
        Assert.Equal("invalid-config", (await Read(new(), file: "../12")).Reason);
        Assert.Equal("invalid-config", (await Read(new(), seen: "tomorrow")).Reason);
    }

    [Fact]
    public async Task RejectsBadAndOversizedData()
    {
        foreach (var raw in new[] { "{}", "bad", Example.Replace("38", "45"),
                     Example.Replace("{", "{\"secret\":1,"), Example.Replace("{", "{\"passed\":1,") })
            Assert.Equal("invalid-report", (await Read(new(Ok(raw)))).Reason);
        Assert.Equal("too-large", (await Read(new(Ok(new string(' ', 16385))))).Reason);
    }
}
