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
        public int Reads,Writes,Folders;
        public bool LostUpload,Corrupt;
        public HttpStatusCode? Refuse;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Assert.Null(req.Headers.Authorization);
            Assert.False(req.Headers.Contains("Cookie"));
            Assert.StartsWith(Gateway+"/",req.RequestUri!.AbsoluteUri);
            if(req.Method==HttpMethod.Post)
            {
                if(req.RequestUri.AbsoluteUri==Gateway+"/2.0/folders")
                {
                    Folders++;
                    var body=await req.Content!.ReadAsStringAsync(ct);
                    using var request=JsonDocument.Parse(body);
                    string folder=request.RootElement.GetProperty("name").GetString()!;
                    return new(HttpStatusCode.Created){Content=new StringContent(JsonSerializer.Serialize(
                        new{type="folder",id="777",name=folder,parent=new{id="0"}}))};
                }
                Writes++;
                Assert.Equal(Gateway+"/upload/files/content",req.RequestUri.AbsoluteUri);
                var parts=Assert.IsType<MultipartFormDataContent>(req.Content).ToArray();
                Assert.Equal(2,parts.Length);
                Assert.Equal("attributes",parts[0].Headers.ContentDisposition!.Name!.Trim('"'));
                Assert.Equal("file",parts[1].Headers.ContentDisposition!.Name!.Trim('"'));
                using var attrs=JsonDocument.Parse(await parts[0].ReadAsByteArrayAsync(ct));
                string name=attrs.RootElement.GetProperty("name").GetString()!;
                if(Folders==0)Assert.Matches(@"^Trasto-[0-9a-f]{32}-[0-9]{2}\.json$",name);
                else Assert.Matches(@"^Shift-[0-9]{2}\.txt$",name);
                Assert.Equal(Folders==0?"0":"777",attrs.RootElement.GetProperty("parent").GetProperty("id").GetString());
                var file=await parts[1].ReadAsByteArrayAsync(ct);
                var frame=ShiftBook.Read(file,Folders>0).Frame;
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
    public async Task JournalRetainsTheShiftAndRefusesAnAlteredBaseline()
    {
        var store=new Storage();
        using var client=new HttpClient(store);
        var feed=new OvernightFeed(root,client,Gateway,TimeProvider.System);
        NightFrame Run(int step,string bits)=>Frame(step,bits) with {Journal=true};
        Assert.Null((await feed.Append(Run(1,"011"),default)).Error);
        Assert.Equal("show",(await feed.Append(Run(2,"101"),default)).Receipt!.Delivery);
        store.Corrupt=true;
        Assert.Equal("conflicting-night",(await feed.Append(Run(3,"111"),default)).Error);
        Assert.Equal(2,store.Writes);
        store.Corrupt=false;
        Assert.Equal("withdraw",(await feed.Append(Run(3,"111"),default)).Receipt!.Delivery);
        Assert.Equal(1,store.Folders);
        Assert.Equal(3,store.Writes);
        string text=System.Text.Encoding.UTF8.GetString(store.Files["3"]);
        Assert.Contains("Baseline recorded",text);
        Assert.Contains("New failures (1)   2",text);
        Assert.Contains("All tests passed",text);
        Assert.Contains("Shift-02.txt (Box file 2)",text);
        Assert.DoesNotContain(root,text);
    }

    // The static demo exposes only these little synthetic decisions.
    // Reproduce them via the real agent against the in-memory Box test double.
    [Fact]
    public async Task CheckoutExamplesUseVerifiedBoxComparisons()
    {
        static string Bits(int mask)=>string.Concat(Enumerable.Range(0,3)
            .Select(i=>(mask & 1<<i)==0?'1':'0'));
        var grid=new List<string>();
        for(int before=0;before<8;before++)
        for(int after=0;after<8;after++)
        {
            if(before==after){grid.Add("local");continue;}
            string folder=Path.Combine(root,$"pair-{before}-{after}");
            var store=new Storage();
            using var client=new HttpClient(store);
            var feed=new OvernightFeed(folder,client,Gateway,TimeProvider.System);
            NightFrame Run(int step,int value)=>Frame(step,Bits(value)) with {Journal=true};
            Assert.Null((await feed.Append(Run(1,0),default)).Error);
            if(before!=0)Assert.Equal("show",(await feed.Append(Run(2,before),default)).Receipt!.Delivery);
            int writes=store.Writes, reads=store.Reads;
            var result=await feed.Append(Run(before==0?2:3,after),default);
            Assert.Null(result.Error);
            Assert.Equal(writes+1,store.Writes);
            Assert.Equal(reads+2,store.Reads);
            var action=result.Receipt!.Delivery;
            if(after==0)Assert.Equal("withdraw",action);
            if((after & ~before)!=0)Assert.Equal("show",action);
            grid.Add(action);
        }
        // Keep this public artifact independent of the test clock and machine.
        var stamp=new DateTimeOffset(2026,12,30,2,12,0,TimeSpan.Zero);
        NightFrame Fixed(int i,int mask)=>new("11111111111111111111111111111111",i,
            Wire.Stamp(stamp.AddMinutes(i)),Bits(mask)){Journal=true};
        string history="";
        NightFrame? prior=null;
        foreach(int mask in new[]{4,1,0})
        {
            var next=Fixed((prior?.Number??0)+1,mask);
            byte[] data=ShiftBook.Write(next,prior,history,prior?.Number.ToString());
            (prior,history)=ShiftBook.Read(data,true);
        }
        var export=JsonSerializer.Serialize(new{grid,history});
        var sample=Path.Combine(AppContext.BaseDirectory,"checkout.json");
        if(Environment.GetEnvironmentVariable("TRASTO_WRITE_CHECKOUT_SAMPLE")=="1")
            File.WriteAllText(sample,export);
        string? top=Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        while(top!=null && !File.Exists(Path.Combine(top,"Trasto.slnx")))top=Path.GetDirectoryName(top);
        if(top!=null && File.Exists(Path.Combine(top,"showcase","night","build.mjs")) &&
           Environment.GetEnvironmentVariable("TRASTO_WRITE_CHECKOUT_SAMPLE")!="1")
            Assert.Equal(export,File.ReadAllText(Path.Combine(top,"showcase","night","checkout.json")).Trim());
    }

    [Fact]
    public void FullSizeJournalStaysInsideTransportLimit()
    {
        string history="";
        NightFrame? prior=null;
        for(int i=1;i<=12;i++)
        {
            var next=Frame(i,new string(i%2==0?'1':'0',8192)) with {Journal=true};
            byte[] data=ShiftBook.Write(next,prior,history,"12345678901234");
            (prior,history)=ShiftBook.Read(data,true);
            Assert.Equal(next,prior);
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
