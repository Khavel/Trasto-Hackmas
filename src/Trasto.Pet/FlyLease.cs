using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Trasto.Pet;

internal delegate Task<byte[]> SetupCall(string[] args,string? folder,CancellationToken cancel);
internal sealed record BoxRoute(string Prefix,string Pin)
{
    internal static BoxRoute Parse(byte[] data)
    {
        using var doc=JsonDocument.Parse(data,new JsonDocumentOptions { MaxDepth=24,AllowDuplicateProperties=false });
        var list=doc.RootElement.GetProperty("connections");
        if(list.GetArrayLength()!=1)throw new InvalidDataException();
        var box=list[0];
        var policy=box.GetProperty("access_policy");
        string prefix=policy.GetProperty("name_prefix").GetString()??"";
        var labels=policy.GetProperty("sprite_labels").EnumerateArray().Select(x=>x.GetString()).ToArray();
        string id=box.GetProperty("id").GetString()??"";
        string gateway="http://sprite.internal/v1/gateway/box/"+id;
        if(box.GetProperty("provider").GetString()!="box" || box.GetProperty("sprite_count").GetInt32()!=0 ||
           !Regex.IsMatch(prefix,@"\Atrasto-[a-z0-9][a-z0-9-]{0,33}\z") ||
           !Regex.IsMatch(id,@"\A[a-zA-Z0-9_-]{1,128}\z") || policy.EnumerateObject().Count()!=2 ||
           !(labels.Length==2 && labels.Contains("env:demo") && labels.Contains("project:trasto")) ||
           box.GetProperty("usage_snippet").GetString()?.Contains(gateway,StringComparison.Ordinal)!=true)
            throw new InvalidDataException();
        return new(prefix,Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(gateway))));
    }
}

// Each start creates one private, randomly named machine. A manually configured
// BoxTarget cannot enter this ownership path. The file is for manual recovery
// only. A stale record never authorizes destroying a machine from disk.
internal sealed class FlyLease(SetupCall call,string root)
{
    internal const string Version="Sprites-Api-Version: 2026-12-01";
    internal const string Marker="fly-session.local.txt";
    internal static bool Bundled=>typeof(FlyLease).Assembly.GetManifestResourceInfo("Trasto.Agent.linux")!=null;
    internal static readonly TimeSpan DemoDuration=TimeSpan.FromSeconds(430);
    internal string? Name{get;private set;}
    internal bool Removed{get;private set;}
    internal bool Reserved{get;private set;}
    internal string Stage{get;private set;}="connector";
    readonly string marker=Path.Combine(root,Marker);
    async Task<byte[]> Invoke(string[] args,int seconds,CancellationToken stop,string? folder=null)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        return await call(args,folder,deadline.Token).ConfigureAwait(false);
    }
    static string[] Api(string path)=>["sprites","api","--org","personal",path,"-H",Version,"--max-time","12"];
    async Task<bool> Empty(string prefix,CancellationToken token)
    {
        var list=await Invoke(["sprites","list","--org","personal","--quiet","--prefix",prefix],12,token);
        return string.IsNullOrWhiteSpace(Encoding.UTF8.GetString(list));
    }
    internal async Task<BoxRoute> Discover(CancellationToken token)
    {
        if(File.Exists(marker))throw new InvalidOperationException();
        var route=BoxRoute.Parse(await Invoke(Api("/v1/oauth/connections"),15,token));
        if(!await Empty(route.Prefix,token))throw new InvalidDataException();
        return route;
    }
    static string Export(string folder,string resource,string name,long max)
    {
        using var input=typeof(FlyLease).Assembly.GetManifestResourceStream(resource)??throw new InvalidDataException();
        if(input.Length<1 || input.Length>max)throw new InvalidDataException();
        using var file=new FileStream(Path.Combine(folder,name),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
        input.CopyTo(file);
        file.Position=0;
        return Convert.ToHexStringLower(SHA256.HashData(file));
    }
    // Never open a billing window until the complete local bundle is ready.
    internal static (string Agent,string Wrapper) StageFiles(string folder)
    {
        string agent=Export(folder,"Trasto.Agent.linux","Trasto.Agent",48*1024*1024);
        string script=Export(folder,"box-watch.sh","box-watch.sh",16384);
        Export(folder,"box-install.sh","box-install.sh",8192);
        return(agent,script);
    }
    internal async Task<BoxTarget> Open(BoxRoute expected,string folder,string agent,string wrapper,CancellationToken token)
    {
        if(Reserved || expected!=await Discover(token))throw new InvalidDataException();
        string name=expected.Prefix+"-"+Guid.NewGuid().ToString("N")[..16];
        var target=new BoxTarget("personal",name,agent,expected.Pin);
        if(!target.Valid || !Regex.IsMatch(wrapper,@"\A[a-f0-9]{64}\z"))throw new InvalidDataException();
        var body=JsonSerializer.Serialize(new {name,labels=new[]{"project:trasto","env:demo"},start=false,
            config=new {max_cpus=1,max_ram_gb=1,auto_idle=true,idle_timeout_ms=30000},url_settings=new {auth="sprite"}});
        token.ThrowIfCancellationRequested();
        using(var file=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            file.Write(Encoding.ASCII.GetBytes(name));
            file.Flush(true);
        }
        Stage="create";
        Reserved=true;
        Name=name;
        var raw=await Invoke(["sprites","api","--org","personal","/v1/sprites","-H",Version,"-H","Content-Type: application/json",
            "--max-time","32","-X","POST","-d",body],38,token);
        using var info=JsonDocument.Parse(raw);
        if(info.RootElement.GetProperty("name").GetString()!=name)throw new InvalidDataException();
        Stage="limit";
        await Invoke(["sprites","spend-limit","--org","personal","set",name,"0.09","--json"],21,token);
        var actual=await Invoke(target.Inspect,15,token);
        using var limits=JsonDocument.Parse(actual);
        if(!target.Accepts(actual) || limits.RootElement.GetProperty("spend_limit").GetProperty("amount_cents").GetInt32()!=9)
            throw new InvalidDataException();
        Stage="upload";
        await Invoke(["sprites","file","--org","personal","push","--sprite",name,"Trasto.Agent","box-install.sh",
            "box-watch.sh","/home/sprite/"],72,token,folder);
        Stage="install";
        var reply=await Invoke(["sprites","exec","--org","personal","--sprite",name,"--no-stdin","--no-port-forward",
            "--timeout","25s","--","sh","/home/sprite/box-install.sh",agent,expected.Pin,wrapper],33,token);
        if(Encoding.ASCII.GetString(reply).Trim()!="READY")throw new InvalidDataException();
        Stage="watch";
        return target;
    }
    internal async Task<bool> Remove()
    {
        if(!Reserved || Removed)return true;
        string name=Name!;
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(116));
        var token=deadline.Token;
        for(int i=0;i<3 && !token.IsCancellationRequested;i++)
        {
            try
            {
                if(File.ReadAllText(marker)!=name)return false;
                if(!await Empty(name,token))
                {
                    using var doc=JsonDocument.Parse(await Invoke(Api("/v1/sprites/"+name),15,token));
                    var item=doc.RootElement;
                    var tags=item.GetProperty("labels").EnumerateArray().Select(t=>t.GetString()).ToArray();
                    if(item.GetProperty("name").GetString()!=name || tags.Length!=2 ||
                        !tags.Contains("project:trasto") || !tags.Contains("env:demo"))return false;
                    await Invoke(["sprites","destroy","--org","personal","--yes","--wait",name],i==0?38:16,token);
                }
                else if(i==0){await Task.Delay(1500,token);continue;}
                if(!await Empty(name,token))continue;
                Removed=true;
                File.Delete(marker);
                return true;
            }
            catch(Exception e) when(Expected(e)){ }
        }
        return false;
    }
    internal static bool Expected(Exception e)=> e is IOException or InvalidOperationException or JsonException or
        UnauthorizedAccessException or KeyNotFoundException or ArgumentException or FormatException or OverflowException or
        InvalidDataException or OperationCanceledException or System.ComponentModel.Win32Exception or NotSupportedException;
}
