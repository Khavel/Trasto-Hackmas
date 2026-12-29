using System.Text.Json;
using Trasto.Lens;

// Console verification uses the production researcher with no desktop dispatch.
if(args is ["--public-offer",var domain,var route])
{
    using var deadline=new CancellationTokenSource(10000);
    try
    {
        var report=await PublicResearch.Run(PublicIntent.Create(domain,route),deadline.Token);
        Console.WriteLine(JsonSerializer.Serialize(new{report,delivery=false}));
        return 0;
    }
    catch(Exception e) when (LensPipe.InputError(e)||LensPipe.Unavailable(e)||e is HttpRequestException)
    {
        var reason=e is InvalidDataException?e.Message:e.GetType().Name;
        Console.WriteLine("No verified public response ("+reason+").");
        return 1;
    }
}
if(args is ["--research-orbtile"])
{
    using var deadline=new CancellationTokenSource(10000);
    var offer=await Orbtile.Research(deadline.Token);
    Console.WriteLine(JsonSerializer.Serialize(new{offer,total=offer.First+11*offer.Renewal,
        pricing=Orbtile.Pricing,terms=Orbtile.Terms,delivery=false}));
    return 0;
}

// Chrome passes the caller origin first and an optional parent-window argument.
// The local packaging step pins the sole allowed extension to its unpacked path.
if (args.Length is <1 or >2 || args.Length==2 && !args[1].StartsWith("--parent-window=",StringComparison.Ordinal))
    return 2;
var manifest=Path.Combine(AppContext.BaseDirectory,"io.trasto.lens.json");
using var config=JsonDocument.Parse(File.ReadAllBytes(manifest));
var allowed=config.RootElement.GetProperty("allowed_origins");
if(allowed.GetArrayLength()!=1 || allowed[0].GetString()!=args[0] ||
   !System.Text.RegularExpressions.Regex.IsMatch(args[0],@"\Achrome-extension://[a-p]{32}/\z"))return 2;
#if ISOLATED_LENS_TEST
var receiver=Environment.GetEnvironmentVariable("TRASTO_TEST_PIPE");
if(receiver==null||!System.Text.RegularExpressions.Regex.IsMatch(receiver,@"\Atrasto-test-[a-f0-9]{32}\z"))return 2;
#else
const string receiver=LensPipe.Name;
#endif
using var timeout=new CancellationTokenSource(12000);
var input=Console.OpenStandardInput();
var output=Console.OpenStandardOutput();
Task Reply(object value)=>LensPipe.Write(output,JsonSerializer.SerializeToUtf8Bytes(value),timeout.Token);
string status;
string trigger="unconfirmed";
string detail="";
bool request=false;
try
{
    var packet=await LensPipe.Read(input,timeout.Token);
    if(Diagnostics.TryTrace(packet,out var entry))
    {
        var saved=await Diagnostics.Record(entry);
        await Reply(new{status=saved?"logged":"skipped"});
        return 0;
    }
    var general=PublicIntent.Read(packet);
    if(general==null)Orbtile.RequireIntent(packet);
    request=true;
    await Diagnostics.Record("connector requested");
    try
    {
        var result=general==null?await Orbtile.Research(timeout.Token):await PublicResearch.Run(general,timeout.Token);
        bool brief=result.Public is {Reason:"trial"}&&general?.Brief==true;
        bool note=general?.Detail==true&&result.Advisory!=null;
        if(!note&&!brief&&result.Public is {Reason:not "verified"})
        {
            // Previous clients cannot present a plan-specific information card.
            if(result.Public.Reason=="trial")result=result with {First=0,Renewal=0,Public=new("multiple",0,result.Public.Terms)};
            await Diagnostics.Record("connector review "+result.Public.Reason);
            await Reply(new{status="review",result});
            return 0;
        }
        if(note)await Diagnostics.Record("connector research advisory");
        else if(brief)await Diagnostics.Record("connector research trial");
        await Reply(new{status=note?"note":brief?"brief":"verified",result});
        // A renewed active-tab check must precede display. Version 0.4.0
        // acknowledges with true. Newer clients name the trigger for diagnostics.
        var confirm=await LensPipe.Read(input,timeout.Token);
        (trigger,detail)=Diagnostics.Confirmation(confirm);
        if(trigger=="invalid"||(brief||note)&&trigger=="legacy")status="cancelled";
        else if(!note&&result.Renewal<=result.First)status="flat";
        else
        {
#if ISOLATED_LENS_TEST
            status=await LensPipe.Send(receiver,general?.Detail==true?result.DetailForPet(general,note):result.ForPet(),timeout.Token);
#else
            // Retry only when *connecting* to v2 timed out, never after writing.
            try { status=await LensPipe.Send(LensPipe.DetailName,result.DetailForPet(general,note),timeout.Token,180); }
            catch(TimeoutException) { status=note?"review":await LensPipe.Send(receiver,result.ForPet(),timeout.Token); }
#endif
        }
    }
    catch(Exception e) when (LensPipe.InputError(e)||e is HttpRequestException or System.Text.RegularExpressions.RegexMatchTimeoutException)
    { status="unverified"; }
}
catch(Exception e) when (LensPipe.InputError(e)) { status="rejected"; }
catch(Exception e) when (LensPipe.Unavailable(e))
{
    // A closed Chrome input stream before confirmation says nothing about
    // desktop availability. The pet pipe has not been opened yet.
    status=trigger=="unconfirmed" ? (e is OperationCanceledException?"timeout":"disconnected") : "offline";
}
if(request)await Diagnostics.Record($"connector {trigger} {status}{detail}");
// The optional one-shot receipt remains independent of the rolling log.
try
{
    var file=Path.Combine(AppContext.BaseDirectory,"delivery-probe.local");
    if(File.Exists(file) && (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0 &&
        (DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalMinutes is >=0 and <20)
    {
        using var probe=new FileStream(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        var marker=new byte[7];
        if(probe.Length==7 && probe.Read(marker)==7 && marker.AsSpan().SequenceEqual("pending"u8))
        {
            probe.Position=0;
            var receipt=trigger is "automatic" or "manual" ? trigger+" "+status : status;
            probe.Write(System.Text.Encoding.ASCII.GetBytes(receipt));
            probe.SetLength(probe.Position);
        }
    }
}
catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
try
{
    await LensPipe.Write(output,JsonSerializer.SerializeToUtf8Bytes(new { status }),CancellationToken.None);
}
catch(IOException){return 1;}
return 0;
