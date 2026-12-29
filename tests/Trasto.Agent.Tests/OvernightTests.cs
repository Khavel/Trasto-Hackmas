using System.Net;
using System.Text.Json;
using Xunit;

namespace Trasto.Agent.Tests;

public sealed class OvernightTests:IDisposable
{
    readonly string root=Directory.CreateTempSubdirectory("trasto-overnight-").FullName;
    readonly DateTimeOffset now=DateTimeOffset.UtcNow;
    readonly string series=Guid.NewGuid().ToString("N");
    public void Dispose()=>Directory.Delete(root,true);
    NightFrame Frame(int number,string bits)=>new(series,number,Wire.Stamp(now.AddMinutes(number-20)),bits);
    const string Gateway="http://sprite.internal/v1/gateway/box/lab";
    sealed class Storage:HttpMessageHandler
    {
        public readonly Dictionary<string,byte[]> Files=[];
        public int Reads,Writes;
        public bool LostUpload,Corrupt;
        public HttpStatusCode? Refuse;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Assert.Null(req.Headers.Authorization);
            Assert.False(req.Headers.Contains("Cookie"));
            Assert.StartsWith(Gateway+"/",req.RequestUri!.AbsoluteUri);
            if(req.Method==HttpMethod.Post)
            {
                Writes++;
                Assert.Equal(Gateway+"/upload/files/content",req.RequestUri.AbsoluteUri);
                var parts=Assert.IsType<MultipartFormDataContent>(req.Content).ToArray();
                Assert.Equal(2,parts.Length);
                Assert.Equal("attributes",parts[0].Headers.ContentDisposition!.Name!.Trim('"'));
                Assert.Equal("file",parts[1].Headers.ContentDisposition!.Name!.Trim('"'));
                using var attrs=JsonDocument.Parse(await parts[0].ReadAsByteArrayAsync(ct));
                string name=attrs.RootElement.GetProperty("name").GetString()!;
                Assert.Matches(@"^Trasto-[0-9a-f]{32}-[0-9]{2}\.json$",name);
                Assert.Equal("0",attrs.RootElement.GetProperty("parent").GetProperty("id").GetString());
                var file=await parts[1].ReadAsByteArrayAsync(ct);
                var frame=Wire.Read<NightFrame>(file);
                Assert.True(frame.Valid(DateTimeOffset.UtcNow));
                string id=frame.Number.ToString();
                if(Refuse is {} status)return new(status);
                var result=new {id,name,type="file"};
                if(!Files.TryAdd(id,file))
                    return new(HttpStatusCode.Conflict){Content=new StringContent(JsonSerializer.Serialize(new{context_info=new{conflicts=result}}))};
                if(LostUpload){LostUpload=false;throw new HttpRequestException();}
                return new(HttpStatusCode.Created){Content=new StringContent(JsonSerializer.Serialize(new{entries=new[]{result}}))};
            }
            Assert.Equal(HttpMethod.Get,req.Method);
            string key=req.RequestUri.Segments[^2].TrimEnd('/');
            Assert.Equal(Gateway+"/2.0/files/"+key+"/content",req.RequestUri.AbsoluteUri);
            Reads++;
            return new(HttpStatusCode.OK){Content=new ByteArrayContent(Corrupt?"{}"u8.ToArray():Files[key])};
        }
    }

    [Fact]
    public async Task VerifiedAdjacentPairsMoveFailureAndWithdrawWithoutManualSelection()
    {
        var store=new Storage();
        using var client=new HttpClient(store);
        var feed=new OvernightFeed(root,client,Gateway,TimeProvider.System);
        var mail=new DeskMailbox(Path.Combine(root,"desk"));
        var first=await feed.Append(Frame(1,"011"),default);
        Assert.Null(first.Error);
        Assert.Null(first.Receipt);
        var changed=(await feed.Append(Frame(2,"101"),default)).Receipt!;
        Assert.Equal("new-failure",changed.Reason);
        Assert.Equal("show",changed.Delivery);
        Assert.Equal(1,changed.Night!.Changes!.Recovered);
        Assert.Equal(1,changed.Night.Changes.Regressions);
        Assert.True(mail.Deliver(changed,DateTimeOffset.UtcNow).Pending);
        var retry=(await feed.Append(Frame(2,"101"),default)).Receipt!;
        Assert.Equal("repeat",retry.Delivery);
        Assert.Equal(changed.Ticket,retry.Ticket);
        var fixedRun=(await feed.Append(Frame(3,"111"),default)).Receipt!;
        Assert.Equal("withdraw",fixedRun.Delivery);
        Assert.Null(mail.Deliver(fixedRun,DateTimeOffset.UtcNow).Ticket);
        Assert.Equal(3,store.Writes);
        Assert.Equal(7,store.Reads);
        Assert.Equal("conflicting-night",(await feed.Append(Frame(3,"101"),default)).Error);
        Assert.Equal("conflicting-night",(await feed.Append(Frame(1,"101"),default)).Error);
        Assert.Equal(3,store.Writes);
    }

    [Fact]
    public async Task LostAckDoesNotDuplicateOrTrustConflictingBytes()
    {
        var store=new Storage{LostUpload=true};
        using var client=new HttpClient(store);
        var feed=new OvernightFeed(root,client,Gateway,TimeProvider.System);
        var f=Frame(1,"011");
        await Assert.ThrowsAsync<HttpRequestException>(()=>feed.Append(f,default));
        store.Corrupt=true;
        Assert.Equal("conflicting-night",(await feed.Append(f,default)).Error);
        store.Corrupt=false;
        Assert.Null((await feed.Append(f,default)).Error);
        Assert.Single(store.Files);
        store.Corrupt=true;
        Assert.Equal("conflicting-night",(await feed.Append(Frame(2,"111"),default)).Error);
        Assert.Single(store.Files);
    }

    [Theory]
    [InlineData(403,"access-denied")]
    [InlineData(429,"retry-later")]
    [InlineData(500,"http-500")]
    [InlineData(503,"http-503")]
    [InlineData(302,"upload-rejected")]
    public async Task NoReadOrEvidenceOnWriteError(int status,string expected)
    {
        var store=new Storage{Refuse=(HttpStatusCode)status};
        using var client=new HttpClient(store);
        var result=await new OvernightFeed(root,client,Gateway,TimeProvider.System).Append(Frame(1,"10"),default);
        Assert.Equal(expected,result.Error);
        Assert.Null(result.Receipt);
        Assert.Equal(0,store.Reads);
    }

    [Fact]
    public async Task RefuseInvalidSeriesOrDataBeforeWriting()
    {
        var store=new Storage();
        using var client=new HttpClient(store);
        var feed=new OvernightFeed(root,client,Gateway,TimeProvider.System);
        var good=Frame(1,"10");
        foreach(var frame in new[]{good with{Series="../escape"},good with{Results="name"},Frame(1,""),
            Frame(13,"11"),Frame(2,"11"),good with{Finished=Wire.Stamp(now.AddDays(-1))}})
            Assert.NotNull((await feed.Append(frame,default)).Error);
        Assert.Equal(0,store.Writes);
    }
}
