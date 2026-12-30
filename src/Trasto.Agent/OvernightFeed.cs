using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Trasto.Box;

namespace Trasto.Agent;

// One append-only Box file per changed result. The stream directory is private
// to this watch. Old selected-pair watches and their memory stay untouched.
internal sealed class OvernightFeed(string root,HttpClient client,string? gateway,TimeProvider clock)
{
    internal sealed record Stored(string Id,string Digest,int Number);
    internal sealed record Cursor(Stored? Previous,Stored Last);
    internal sealed record Result(string? Error,Receipt? Receipt=null);
    static string Digest(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static string FileName(NightFrame f)=>$"Trasto-{f.Series}-{f.Number:D2}.json";

    // A repeated POST for the same path can be a lost acknowledgement.
    // Accept that conflict only after verifying the exact original bytes via GET.
    async Task<(string? Id,string? Error)> Upload(NightFrame frame,byte[] data,string parent,CancellationToken ct)
    {
        string name=frame.Journal?$"Shift-{frame.Number:D2}.txt":FileName(frame);
        using var form=new MultipartFormDataContent();
        var attributes=JsonSerializer.SerializeToUtf8Bytes(new {name,parent=new {id=parent}});
        form.Add(new ByteArrayContent(attributes),"attributes");
        var file=new ByteArrayContent(data);
        file.Headers.ContentType=new(frame.Journal?"text/plain":"application/json");
        form.Add(file,"file",name);
        using var request=new HttpRequestMessage(HttpMethod.Post,gateway!.TrimEnd('/')+"/upload/files/content"){Content=form};
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        int status=(int)response.StatusCode;
        if(status is 401 or 403)return(null,"access-denied");
        if(status is 429 or 202 || response.Headers.Contains("Retry-After"))return(null,"retry-later");
        if(status is 408 or 500 or 502 or 503 or 504)return(null,$"http-{status}");
        if(status is not (201 or 409))return(null,"upload-rejected");
        using var input=await response.Content.ReadAsStreamAsync(ct);
        byte[] buffer=new byte[32769];
        int n=await input.ReadAtLeastAsync(buffer,buffer.Length,false,ct);
        if(n==buffer.Length)return(null,"invalid-response");
        using var doc=JsonDocument.Parse(buffer.AsMemory(0,n),new JsonDocumentOptions{MaxDepth=20,AllowDuplicateProperties=false});
        var json=doc.RootElement;
        var item=status==201?json.GetProperty("entries"):json.GetProperty("context_info").GetProperty("conflicts");
        if(item.ValueKind==JsonValueKind.Array)
        {
            if(item.GetArrayLength()!=1)return(null,"invalid-response");
            item=item[0];
        }
        var id=item.GetProperty("id").GetString();
        return item.GetProperty("type").GetString()=="file" && item.GetProperty("name").GetString()==name &&
            BoxTransport.ValidId(id)?(id,null):(null,"invalid-response");
    }

    internal async Task<Result> Append(NightFrame input,CancellationToken ct)
    {
        if(!input.Valid(clock.GetUtcNow()) || !BoxTransport.ValidGateway(gateway))return new("invalid-config");
        string folder=Path.Combine(root,"stream-"+input.Series);
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"cursor.json");
        using var lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        Cursor? cursor;
        try{cursor=Wire.Read<Cursor>(await Wire.ReadFile(path,ct));}
        catch(FileNotFoundException){cursor=null;}
        bool repeat=cursor?.Last.Number==input.Number;
        if(!repeat && input.Number!=(cursor?.Last.Number??0)+1)
            return new("conflicting-night");
        Stored? previous=repeat?cursor!.Previous:cursor?.Last;
        if((input.Number==1)!=(previous==null))return new("invalid-memory");
        var box=new BoxTransport(client,gateway);
        NightFrame? prior=null;
        string history="";
        int reads=0;
        if(previous!=null)
        {
            var old=await box.GetAsync(previous.Id,ct);
            if(old.Bytes==null)return new(old.Error??"transport-error");
            if(Digest(old.Bytes)!=previous.Digest)return new("conflicting-night");
            (prior,history)=ShiftBook.Read(old.Bytes,input.Journal);
            if(!prior.Valid(clock.GetUtcNow()) || !input.Follows(prior))return new("inconclusive-recheck");
            reads=old.Calls;
        }
        var bytes=ShiftBook.Write(input,prior,history,previous?.Id);
        string hash=Digest(bytes);
        if(repeat && cursor!.Last.Digest!=hash)return new("conflicting-night");
        Stored current;
        if(repeat)current=cursor!.Last;
        else
        {
            string parent="0";
            if(input.Journal)
            {
                var location=await ShiftBook.Folder(client,gateway!,folder,input,ct);
                if(location.Id==null)return new(location.Error??"upload-rejected");
                parent=location.Id;
            }
            var put=await Upload(input,bytes,parent,ct);
            if(put.Id==null)return new(put.Error??"upload-rejected");
            current=new(put.Id,hash,input.Number);
        }
        var latest=await box.GetAsync(current.Id,ct);
        if(latest.Bytes==null)return new(latest.Error??"transport-error");
        if(Digest(latest.Bytes)!=hash)return new("conflicting-night");
        var verified=ShiftBook.Read(latest.Bytes,input.Journal).Frame;
        if(!repeat)
        {
            string pending=path+".new";
            await File.WriteAllBytesAsync(pending,JsonSerializer.SerializeToUtf8Bytes(new Cursor(previous,current),Wire.Strict),ct);
            File.Move(pending,path,true);
        }
        if(prior==null)return new(null);
        var shelf=new VerifiedPair(prior,verified,reads,latest.Calls);
        var answer=await new Session(folder,shelf,clock).RunAsync(new Request("guard"),ct);
        return new(answer.State=="unknown"?answer.Reason:null,answer);
    }

    sealed class VerifiedPair(NightFrame first,NightFrame next,int firstCalls,int nextCalls):IShelf
    {
        public string Source=>"box";
        public bool PairedTrx=>true;
        public Task<Document> ReadAsync(Slot slot,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if(slot is not (Slot.Night or Slot.Again))throw new InvalidDataException();
            bool latest=slot==Slot.Again;
            var frame=latest?next:first;
            var check=frame.ToCheck(latest ? first : null);
            var batch=new Batch(1,Wire.ReportNumber(first.Finished),[check]);
            return Task.FromResult(new Document(JsonSerializer.SerializeToUtf8Bytes(batch,Wire.Evidence.Batch),
                Calls:latest?nextCalls:firstCalls));
        }
    }

    internal static async Task<int> Receive(TimeProvider clock,CancellationToken ct)
    {
        static int Fail(string reason)
        {
            Console.WriteLine(JsonSerializer.Serialize(Session.Failure("box","guard",reason,DateTimeOffset.UtcNow),Wire.Strict));
            return 1;
        }
        try
        {
            byte[] data=new byte[Wire.DocumentLimit+1];
            using var input=Console.OpenStandardInput();
            int n=await input.ReadAtLeastAsync(data,data.Length,false,ct);
            if(n==0 || n>=data.Length)return Fail("invalid-config");
            var frame=Wire.Read<NightFrame>(data.AsSpan(0,n));
            using var client=BoxTransport.NewClient();
            var app=new OvernightFeed(Directory.GetCurrentDirectory(),client,Environment.GetEnvironmentVariable("TRASTO_BOX_GATEWAY"),clock);
            var result=await app.Append(frame,ct);
            if(result.Error!=null)return Fail(result.Error);
            Console.WriteLine(result.Receipt==null?"{\"state\":\"baseline\"}":JsonSerializer.Serialize(result.Receipt,Wire.Strict));
            return 0;
        }
        catch(OperationCanceledException){return Fail("interrupted");}
        catch(HttpRequestException){return Fail("transport-error");}
        catch(Exception ex) when(ex is IOException or InvalidOperationException or JsonException or UnauthorizedAccessException
            or ArgumentException or KeyNotFoundException or InvalidDataException or NotSupportedException)
        {return Fail("invalid-response");}
    }
}
