using System.Text;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using Trasto.Lens;
using Trasto.Pet;
using Xunit;

public class LensTests
{
    // Chrome receives two public excerpts. Read its reply separately from
    // the 512-byte inbound intent and desktop pipe, which never carry excerpts.
    static async Task<JsonDocument> ReadBrowserReply(Stream stream,CancellationToken cancel)
    {
        byte[] prefix=new byte[4];
        await stream.ReadExactlyAsync(prefix,cancel);
        int size=BitConverter.ToInt32(prefix);
        Assert.InRange(size,2,4096);
        byte[] body=new byte[size];
        await stream.ReadExactlyAsync(body,cancel);
        return JsonDocument.Parse(body);
    }

    const string Valid="""{"v":1,"currency":"EUR","first":499,"renewal":999,"duration":1,"upTo":false,"plan":"away"}""";
    [Fact]
    public async Task BrowserToDesktop()
    {
        using var stop=new CancellationTokenSource(6000);
        string name="trasto-test-"+Guid.NewGuid().ToString("N");
        Card card=default;
        var listening=LensPipe.Listen(name,(q,_)=>{
            card=Companion.LensCard(q);
            return Task.FromResult(true);
        },stop.Token);
        var data=Encoding.UTF8.GetBytes(Valid);
        using var input=new MemoryStream();
        await LensPipe.Write(input,data,stop.Token);
        input.Position=0;
        var body=await LensPipe.Read(input,stop.Token);
        Assert.Equal("shown",await LensPipe.Send(name,body,stop.Token));
        Assert.Contains("Away",card.Title);
        Assert.Contains("4.99",card.First.Replace(',','.'));
        Assert.Contains("9.99",card.First.Replace(',','.'));
        stop.Cancel();
        await listening;
    }

    [Fact]
    public async Task StrictFrames()
    {
        foreach(string value in new[]{Valid.Replace("999","499"),Valid.Replace("EUR","USD"),
            Valid.Replace("false","true"),Valid.Replace("away","account"),Valid.Replace("499","-1"),
            Valid.Replace("{","{\"url\":\"ignored\","),Valid.Replace("{","{\"v\":1,")})
            Assert.Throws<InvalidDataException>(()=>LensPipe.Parse(Encoding.UTF8.GetBytes(value)));
        await Assert.ThrowsAsync<InvalidDataException>(()=>LensPipe.Read(new MemoryStream(BitConverter.GetBytes(513)),default));
        await Assert.ThrowsAsync<EndOfStreamException>(()=>LensPipe.Read(new MemoryStream(BitConverter.GetBytes(48)),default));
    }

    [Theory]
    [InlineData("trace:focus:cooldown:-","logged")]
    [InlineData("trace:worker:enabled:-","logged")]
    [InlineData("trace:worker:disabled:-","logged")]
    [InlineData("trace:worker:shown:-","rejected")]
    [InlineData("extra","rejected")]
    [InlineData("duplicate","rejected")]
    [InlineData("nonstring","rejected")]
    [InlineData("trace:load:minimized:different,partial","logged")]
    [InlineData("trace:activate:cancel-focus:-","logged")]
    [InlineData("trace:load:cancel-navigation:partial","logged")]
    [InlineData("trace:load:cancel-private:-","rejected")]
    [InlineData("trace:focus:shown:-","rejected")]
    [InlineData("trace:focus:cooldown:https://private.invalid","rejected")]
    [InlineData("trace:unknown:cooldown:-","rejected")]
    public async Task IsolatedTraceWhenStaged(string code,string expected)
    {
        var folder=Environment.GetEnvironmentVariable("TRASTO_LENS_ISOLATED_LIVE_TEST");
        if(string.IsNullOrEmpty(folder))return;
        var file=Path.Combine(folder,"fine-print.log");
        var exe=Path.Combine(folder,"Trasto.Lens.TestHost.exe");
        Assert.True(File.Exists(exe));
        var before=Enumerable.Range(0,64).Select(i=>$"trasto sample {i}").ToArray();
        await File.WriteAllTextAsync(file,string.Join("\n",before)+"\n");
        using var host=Process.Start(new ProcessStartInfo(exe)
        {
            Environment={["TRASTO_TEST_PIPE"]="trasto-test-"+Guid.NewGuid().ToString("N")},
            ArgumentList={"chrome-extension://aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/","--parent-window=0"},
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true
        })!;
        using var stop=new CancellationTokenSource(5000);
        var payload=code switch
        {
            "duplicate"=>"""{"diagnostic":"trace:worker:enabled:-","diagnostic":"trace:worker:enabled:-"}"""u8.ToArray(),
            "extra"=>JsonSerializer.SerializeToUtf8Bytes(new{diagnostic="trace:worker:enabled:-",intent="pricing"}),
            "nonstring"=>JsonSerializer.SerializeToUtf8Bytes(new{diagnostic=42}),
            _=>JsonSerializer.SerializeToUtf8Bytes(new{diagnostic=code})
        };
        await LensPipe.Write(host.StandardInput.BaseStream,payload,stop.Token);
        using var reply=JsonDocument.Parse(await LensPipe.Read(host.StandardOutput.BaseStream,stop.Token));
        Assert.Equal(expected,reply.RootElement.GetProperty("status").GetString());
        await host.WaitForExitAsync(stop.Token);
        var rows=await File.ReadAllLinesAsync(file);
        Assert.Equal(64,rows.Length);
        if(expected=="rejected")Assert.Equal(before,rows);
        else
        {
            Assert.Equal(before[1],rows[0]);
            Assert.EndsWith("extension "+code[6..].Replace(':',' '),rows[^1]);
        }
    }

    [Theory]
    [InlineData("true","shown")]
    [InlineData("\"automatic\"","automatic shown")]
    [InlineData("\"manual\"","manual shown")]
    [InlineData("\"automatic:load:partial,different\"","automatic shown")]
    [InlineData("\"automatic:activate:-\"","automatic shown",true)]
    [InlineData("\"automatic:activate:-\"","automatic shown",true,"www.spotify.com","es/premium/","trial")]
    [InlineData("\"automatic:activate:-\"","automatic shown",false,"github.com","pricing","seat")]
    [InlineData("\"automatic:activate:-\"","automatic shown",false,"www.notion.com","pricing","annual")]
    public async Task PackagedBridgeWhenStaged(string confirmation,string expected,bool trial=false,
        string? vendor=null,string? route=null,string? topic=null)
    {
        var folder=Environment.GetEnvironmentVariable("TRASTO_LENS_ISOLATED_LIVE_TEST");
        if (string.IsNullOrEmpty(folder)) return;
        using var manifest=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder,"io.trasto.lens.json")));
        var origin=manifest.RootElement.GetProperty("allowed_origins")[0].GetString()!;
        var pipe="trasto-test-"+Guid.NewGuid().ToString("N");
        Assert.EndsWith("Trasto.Lens.TestHost.exe",manifest.RootElement.GetProperty("path").GetString());
        var probe=Path.Combine(folder,"delivery-probe.local");
        var log=Path.Combine(folder,"fine-print.log");
        await File.WriteAllTextAsync(log,"");
        await File.WriteAllTextAsync(probe,"pending");
        using var receiver=new NamedPipeServerStream(pipe,PipeDirection.InOut,1,
            PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
        using var deadline=new CancellationTokenSource(15000);
        var t=deadline.Token;
        var connected=receiver.WaitForConnectionAsync(t);
        using var host=Process.Start(new ProcessStartInfo(Path.Combine(folder,"Trasto.Lens.TestHost.exe"))
        {
            Environment={["TRASTO_TEST_PIPE"]=pipe},
            ArgumentList={origin,"--parent-window=0"},UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true
        })!;
        bool advisory=vendor!=null&&!trial;
        byte[] signal=vendor!=null?JsonSerializer.SerializeToUtf8Bytes(new{domain=vendor,intent="pricing",route,brief=true,detail=true}):trial?"""{"domain":"www.spotify.com","intent":"pricing","route":"es/premium/","brief":true}"""u8.ToArray():
            """{"domain":"orbtile.com","intent":"pricing"}"""u8.ToArray();
        await LensPipe.Write(host.StandardInput.BaseStream,signal,t);
        using var result=await ReadBrowserReply(host.StandardOutput.BaseStream,t);
        if(trial)
        {
            var details=result.RootElement.GetProperty("result").GetProperty("Public");
            Assert.InRange(details.GetProperty("Evidence").GetString()!.Length,1,167);
            Assert.InRange(details.GetProperty("RenewalEvidence").GetString()!.Length,1,167);
        }
        Assert.Equal(advisory?"note":trial?"brief":"verified",result.RootElement.GetProperty("status").GetString());
        await LensPipe.Write(host.StandardInput.BaseStream,Encoding.UTF8.GetBytes(confirmation),t);
        await connected;
        var quote=LensPipe.Parse(await LensPipe.Read(receiver,t));
        if(vendor!=null)
        {
            Assert.Equal(vendor,quote.Host);
            Assert.Equal(topic,quote.Topic);
        }
        var card=Companion.LensCard(quote);
        var renewal=result.RootElement.GetProperty("result").GetProperty("Renewal").GetInt32();
        if(advisory)Assert.Null(quote.Year);
        else Assert.Contains(Ui.Money(renewal),card.First);
        await receiver.WriteAsync(new byte[]{1},t);
        using var ack=JsonDocument.Parse(await LensPipe.Read(host.StandardOutput.BaseStream,t));
        Assert.Equal("shown",ack.RootElement.GetProperty("status").GetString());
        await host.WaitForExitAsync(t);
        Assert.Equal(0,host.ExitCode);
        Assert.Equal(expected,await File.ReadAllTextAsync(probe,t));
        var lines=await File.ReadAllLinesAsync(log,t);
        if(vendor!=null)Assert.DoesNotContain(vendor,string.Join("",lines));
        if(advisory)
        {
            Assert.Equal(3,lines.Length);
            Assert.EndsWith("connector research advisory",lines[1]);
            Assert.EndsWith("connector automatic shown activate -",lines[2]);
            return;
        }
        if(trial)
        {
            Assert.Equal(3,lines.Length);
            Assert.EndsWith("connector research trial",lines[1]);
            Assert.EndsWith("connector automatic shown activate -",lines[2]);
            Assert.DoesNotContain("spotify",string.Join("",lines));
            Assert.DoesNotContain(renewal.ToString(),string.Join("",lines.Select(l=>l.Split("connector ").Last())));
            return;
        }
        Assert.Equal(2,lines.Length);
        Assert.EndsWith("connector requested",lines[0]);
        Assert.Contains(expected,lines[1]);
        if(confirmation.Contains(":load:"))Assert.EndsWith("load partial,different",lines[1]);
        Assert.DoesNotContain("orbtile",string.Join("",lines));
    }
}
