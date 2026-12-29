using System.Text;
using System.Text.Json;
using Trasto.Pet;
using Xunit;

namespace Trasto.Pet.Tests;

public sealed class FlyLeaseTests:IDisposable
{
    readonly string folder=Directory.CreateTempSubdirectory("trasto-lease-test-").FullName;
    public void Dispose()=>Directory.Delete(folder,true);
    static readonly byte[] route=Encoding.UTF8.GetBytes("""
        {"connections":[{"provider":"box","id":"lab","sprite_count":0,"usage_snippet":"http://sprite.internal/v1/gateway/box/lab",
        "access_policy":{"name_prefix":"trasto-example","sprite_labels":["project:trasto","env:demo"]}}]}
        """);
    static readonly string hash=new('a',64);
    readonly List<string[]> calls=[];
    string? name;
    int creates,destroys,centLimit=9;
    bool exists,wrongLabel,ambiguous;
    Task<byte[]> Call(string[] args,string? working,CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        calls.Add(args);
        Assert.Equal("sprites",args[0]);
        Assert.Equal("personal",args[3]);
        byte[] response=[];
        switch(args[1])
        {
            case "api" when args[4]=="/v1/oauth/connections": response=route; break;
            case "list": if(exists)response=Encoding.UTF8.GetBytes(name!); break;
            case "api" when args[4]=="/v1/sprites":
                using(var doc=JsonDocument.Parse(args[^1]))
                {
                    Assert.False(doc.RootElement.GetProperty("start").GetBoolean());
                    Assert.Equal("sprite",doc.RootElement.GetProperty("url_settings").GetProperty("auth").GetString());
                    name=doc.RootElement.GetProperty("name").GetString();
                    Assert.Matches(@"^trasto-example-[0-9a-f]{16}$",name!);
                    creates++;exists=true;
                    if(ambiguous)throw new IOException();
                    response=JsonSerializer.SerializeToUtf8Bytes(new {name});
                }
                break;
            case "api":
                Assert.Equal("/v1/sprites/"+name,args[4]);
                string data=BoxLinkTests.Info.Replace("trasto-test",name).Replace("cents\":9","cents\":"+centLimit);
                if(wrongLabel)data=data.Replace("env:demo","env:other");
                response=Encoding.UTF8.GetBytes(data);break;
            case "spend-limit": Assert.Equal(name,args[5]);Assert.Equal("0.09",args[6]);break;
            case "file":
                Assert.Equal(folder,working);
                Assert.Equal(new[]{"Trasto.Agent","box-install.sh","box-watch.sh","/home/sprite/"},args[^4..]);
                break;
            case "exec":Assert.Equal(name,args[5]);response="READY\n"u8.ToArray();break;
            case "destroy":Assert.Equal(name,args[^1]);exists=false;destroys++;break;
            default:throw new InvalidOperationException();
        }
        return Task.FromResult(response);
    }

    [Theory]
    [InlineData("trasto-example","example")]
    [InlineData("project:trasto","project:other")]
    [InlineData("env:demo","env:prod")]
    [InlineData("\"box\"","\"other\"")]
    [InlineData("sprite_count\":0","sprite_count\":1")]
    [InlineData("box/lab","box/wrong")]
    [InlineData("connections\":[","connections\":[{},")]
    public void AmbiguousOrBroadPolicyIsRefused(string before,string after)
    {
        var changed=Encoding.UTF8.GetString(route).Replace(before,after);
        Assert.Throws<InvalidDataException>(()=>BoxRoute.Parse(Encoding.UTF8.GetBytes(changed)));
    }

    [Fact]
    public void DemoCleanupRemovesItsLockFilesAndLeavesUnrelatedFilesAlone()
    {
        string work=Directory.CreateDirectory(Path.Combine(folder,"staging")).FullName;
        string demo=Directory.CreateDirectory(Path.Combine(work,"inbox")).FullName;
        string other=Path.Combine(work,"unrelated.txt");
        File.WriteAllText(other,"preserve");
        foreach(var file in Trasto.Engine.DeskMailbox.Names)
        {
            File.WriteAllText(Path.Combine(demo,file),"{}");
            File.WriteAllText(Path.Combine(demo,file)+".lock","");
        }
        AutomaticBox.ClearTemp(work);
        Assert.False(Directory.Exists(demo));
        Assert.Equal("preserve",File.ReadAllText(other));
        File.Delete(other);
        AutomaticBox.ClearTemp(work);
        Assert.False(Directory.Exists(work));
    }

    [Fact]
    public async Task DiscoverIsReadOnlyAndChangingConnectorCancelsBeforeCreate()
    {
        var lease=new FlyLease(Call,folder);
        var plan=await lease.Discover(default);
        Assert.Equal("trasto-example",plan.Prefix);
        await Assert.ThrowsAsync<InvalidDataException>(()=>lease.Open(plan with{Pin=hash},folder,hash,hash,default));
        Assert.False(lease.Reserved);Assert.Equal(0,creates);
        Assert.True(await lease.Remove());
        Assert.DoesNotContain(calls,c=>c[1]=="destroy");
    }

    [Fact]
    public async Task PinsTargetsAndConfirmsDeletionOnlyOnce()
    {
        var lease=new FlyLease(Call,folder);
        var target=await lease.Open(BoxRoute.Parse(route),folder,hash,hash,default);
        Assert.Equal(name,target.Sprite);
        Assert.Equal("api,list,api,spend-limit,api,file,exec",string.Join(",",calls.Select(c=>c[1])));
        Assert.Equal(name,File.ReadAllText(Path.Combine(folder,FlyLease.Marker)));
        await Assert.ThrowsAsync<InvalidOperationException>(()=>new FlyLease(Call,folder).Discover(default));
        Assert.True(await lease.Remove());Assert.True(await lease.Remove());
        Assert.Equal(1,creates);Assert.Equal(1,destroys);
        Assert.False(File.Exists(Path.Combine(folder,FlyLease.Marker)));
    }

    [Fact]
    public async Task MissingCreateResponseStillCleansUpOwnedMachine()
    {
        var lease=new FlyLease(Call,folder);
        ambiguous=true;
        await Assert.ThrowsAsync<IOException>(()=>lease.Open(BoxRoute.Parse(route),folder,hash,hash,default));
        Assert.True(await lease.Remove());
        Assert.Equal(1,destroys);
    }

    [Fact]
    public async Task LimitMismatchBlocksUploadAndWrongLabelBlocksDeletion()
    {
        var lease=new FlyLease(Call,folder);
        centLimit=10;
        await Assert.ThrowsAsync<InvalidDataException>(()=>lease.Open(BoxRoute.Parse(route),folder,hash,hash,default));
        Assert.DoesNotContain(calls,c=>c[1]=="file");
        wrongLabel=true;
        Assert.False(await lease.Remove());Assert.Equal(0,destroys);
        Assert.True(File.Exists(Path.Combine(folder,FlyLease.Marker)));
    }

    [Fact]
    public async Task CancellationDoesNotApplyToRemovalAndMarkerCannotRetargetIt()
    {
        using var cts=new CancellationTokenSource();
        var lease=new FlyLease(Call,folder);
        await lease.Open(BoxRoute.Parse(route),folder,hash,hash,cts.Token);
        cts.Cancel();
        File.WriteAllText(Path.Combine(folder,FlyLease.Marker),"somebody-else");
        Assert.False(await lease.Remove());Assert.Equal(0,destroys);
        File.WriteAllText(Path.Combine(folder,FlyLease.Marker),name);
        Assert.True(await lease.Remove());Assert.Equal(1,destroys);
    }
}
