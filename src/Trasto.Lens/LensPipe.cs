using System.IO.Pipes;
using System.Text.Json;

namespace Trasto.Lens;

internal sealed record Quote(int First, int Renewal, int Duration, bool UpTo, string Plan,
    string? Host=null,string? Route=null,string? Terms=null,string? Topic=null)
{
    internal long? Year=>Topic is "annual" or "commit" or "extra" or "seat" or "checkout" or "cancel"||UpTo||Duration<1
        ? null : (long)Duration*First+(12L-Duration)*Renewal;
    internal bool Details=>Host!=null;
}

internal static class LensPipe
{
    internal const string Name = "Trasto.Lens.v1";
    internal const string DetailName="Trasto.Lens.v2";
    static readonly string[] RichFields=["currency","duration","first","host","plan","renewal","route","terms","topic","upTo","v"];
    const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    static readonly string[] Fields = ["currency","duration","first","plan","renewal","upTo","v"];

    internal static Quote Parse(byte[] bytes)
    {
        using var doc = JsonDocument.Parse(bytes,new JsonDocumentOptions { MaxDepth=2 });
        var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("v",out var version))throw new InvalidDataException();
        bool detail=version.GetInt32()==2;
        if (
            !root.EnumerateObject().Select(x=>x.Name).Order(StringComparer.Ordinal).SequenceEqual(detail?RichFields:Fields) ||
            version.GetInt32() is not (1 or 2) || root.GetProperty("currency").GetString()!="EUR")
            throw new InvalidDataException();
        var offer=new Quote(root.GetProperty("first").GetInt32(),root.GetProperty("renewal").GetInt32(),
            root.GetProperty("duration").GetInt32(),root.GetProperty("upTo").GetBoolean(),
            root.GetProperty("plan").GetString()??"");
        if(detail)
        {
            var host=root.GetProperty("host").GetString()??"";
            var route=root.GetProperty("route").GetString()??"";
            PublicIntent.Create(host,route);
            var terms=root.GetProperty("terms").GetString();
            if(terms!=null&&!PublicIntent.ValidTerms(terms))throw new InvalidDataException();
            var topic=root.GetProperty("topic").GetString();
            if(topic is not ("away" or "trial" or "verified" or "checkout" or "annual" or "seat" or "extra" or "cancel" or "commit"))
                throw new InvalidDataException();
            offer=offer with {Host=host,Route=route,Terms=terms,Topic=topic};
            if(topic is "checkout" or "annual" or "seat" or "extra" or "cancel" or "commit")
            {
                if(offer.First!=0||offer.Renewal!=0||offer.Duration!=0||offer.UpTo||offer.Plan!="note")
                    throw new InvalidDataException();
                return offer;
            }
            if(offer.UpTo||terms==null||!(topic switch {
                "trial"=>(offer.Plan is "solo" or "duo" or "monthly")&&offer.First==0,
                "away"=>offer.Plan=="away"&&host=="orbtile.com"&&route=="pricing"&&terms=="/terms",
                _=>offer.Plan=="monthly"
            }))throw new InvalidDataException();
        }
        if (offer.First<0 || offer.Renewal<=offer.First || offer.Renewal>99999999 ||
            offer.Duration is <1 or >12 || offer.Plan is not ("away" or "solo" or "duo" or "monthly") ||
            offer.Plan=="away" && (offer.Duration!=1 || offer.UpTo)) throw new InvalidDataException();
        return offer;
    }

    internal static async Task<byte[]> Read(Stream stream,CancellationToken cancel)
    {
        var prefix=new byte[4];
        await stream.ReadExactlyAsync(prefix,cancel);
        int size=BitConverter.ToInt32(prefix);
        if (size is <2 or >512) throw new InvalidDataException();
        var body=new byte[size];
        await stream.ReadExactlyAsync(body,cancel);
        return body;
    }

    internal static async Task Write(Stream stream,byte[] body,CancellationToken cancel)
    {
        await stream.WriteAsync(BitConverter.GetBytes(body.Length),cancel);
        await stream.WriteAsync(body,cancel);
        await stream.FlushAsync(cancel);
    }

    internal static async Task<string> Send(string name,byte[] data,CancellationToken token,int connectMs=750)
    {
        Parse(data);
        using var client=new NamedPipeClientStream(".",name,PipeDirection.InOut,Options);
        await client.ConnectAsync(connectMs,token);
        await Write(client,data,token);
        byte[] ack=new byte[1];
        await client.ReadExactlyAsync(ack,token);
        return ack[0] switch { 1=>"shown", 2=>"quiet", _=>"rejected" };
    }

    internal static bool InputError(Exception e) => e is InvalidDataException or FormatException or
        InvalidOperationException or JsonException or ArgumentException;
    internal static bool Unavailable(Exception e) => e is IOException or TimeoutException or
        UnauthorizedAccessException or OperationCanceledException;

    internal static async Task Listen(string name,Func<Quote,CancellationToken,Task<bool>> accept,CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var server=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,Options);
                await server.WaitForConnectionAsync(stop);
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(1500);
                var token=timeout.Token;
                var offer=Parse(await Read(server,token));
                var shown=await accept(offer,token).WaitAsync(token);
                await server.WriteAsync(new byte[]{shown?(byte)1:(byte)2},token);
            }
            catch(Exception e) when(InputError(e)||Unavailable(e))
            {
                if(stop.IsCancellationRequested)return;
                await Task.Delay(250);
            }
        }
    }
}
