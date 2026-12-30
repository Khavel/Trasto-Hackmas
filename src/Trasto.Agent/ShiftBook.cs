using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Trasto.Box;

namespace Trasto.Agent;

// The readable document is itself the verified evidence. The latest one
// contains the whole timeline even after the private Sprite is destroyed.
internal static class ShiftBook
{
    const string Heading="TRASTO   /   NIGHT WATCH\nTimes are UTC. Numbers identify shuffled tests within this watch only.\n";
    const string Divider="\n--- Verified input format / anonymous outcomes ---\n";
    internal static (NightFrame Frame,string History) Read(byte[] data,bool journal)
    {
        if(!journal)return(Wire.Read<NightFrame>(data),"");
        var text=Encoding.UTF8.GetString(data);
        int end=text.IndexOf(Divider,StringComparison.Ordinal);
        if(!text.StartsWith(Heading,StringComparison.Ordinal) || end<Heading.Length)throw new InvalidDataException();
        var report=Wire.Read<NightFrame>(Encoding.UTF8.GetBytes(text[(end+Divider.Length)..]));
        if(!report.Journal)throw new InvalidDataException();
        return(report,text[Heading.Length..end]);
    }

    internal static byte[] Write(NightFrame now,NightFrame? prior,string history,string? previousId)
    {
        var raw=JsonSerializer.SerializeToUtf8Bytes(now,Wire.Strict);
        if(!now.Journal)return raw;
        var line=$"\n{now.Number:D2}   {now.Finished}   {now.Passed}/{now.Results.Length} passed\n";
        if(prior==null)line+="Baseline recorded. Future checks compare against this run.\n";
        else
        {
            if(!now.Follows(prior) || !BoxTransport.ValidId(previousId))throw new InvalidDataException();
            var broken=new List<int>();
            var fixedTests=new List<int>();
            for(int i=0;i<now.Results.Length;i++)
                if(prior.Results[i]!=now.Results[i])
                    (now.Results[i]=='1'?fixedTests:broken).Add(i+1);
            static string Slots(List<int> slots)=>string.Join(", ",slots.Take(6))+(slots.Count>6?" ...":"");
            line+=broken.Count>0?"New failure. Check the latest test run.\n":
                now.Passed==now.Results.Length?"All tests passed. Nothing left to fix.\n":"Some failures remain.\n";
            if(broken.Count>0)line+=$"New failures ({broken.Count})   {Slots(broken)}\n";
            if(fixedTests.Count>0)line+=$"Recovered ({fixedTests.Count})   {Slots(fixedTests)}\n";
            line+=$"Compared with Shift-{prior.Number:D2}.txt (Box file {previousId})\n";
        }
        byte[] data=Encoding.UTF8.GetBytes(Heading+history+line+Divider+Encoding.UTF8.GetString(raw));
        if(data.Length>Wire.DocumentLimit)throw new InvalidDataException();
        return data;
    }

    internal static async Task<(string? Id,string? Error)> Folder(HttpClient client,string gateway,string local,
        NightFrame frame,CancellationToken ct)
    {
        string path=Path.Combine(local,"box-folder.id");
        if(File.Exists(path))
        {
            var known=await File.ReadAllTextAsync(path,ct);
            return BoxTransport.ValidId(known)?(known,null):(null,"invalid-memory");
        }
        if(frame.Number!=1)return(null,"invalid-memory");
        string name="Trasto-"+frame.Series;
        using var request=new HttpRequestMessage(HttpMethod.Post,gateway.TrimEnd('/')+"/2.0/folders")
            {Content=JsonContent.Create(new{name,parent=new{id="0"}})};
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        int status=(int)response.StatusCode;
        if(status is 401 or 403)return(null,"access-denied");
        if(status is 429 or 202)return(null,"retry-later");
        if(status is 408 or 500 or 502 or 503 or 504)return(null,$"http-{status}");
        // Never attach a journal to an unverified existing folder.
        if(status!=201)return(null,"upload-rejected");
        using var body=await response.Content.ReadAsStreamAsync(ct);
        var buffer=new byte[32769];
        int n=await body.ReadAtLeastAsync(buffer,buffer.Length,false,ct);
        if(n==buffer.Length)return(null,"invalid-response");
        using var doc=JsonDocument.Parse(buffer.AsMemory(0,n),new JsonDocumentOptions{MaxDepth=20,AllowDuplicateProperties=false});
        var folder=doc.RootElement;
        var id=folder.GetProperty("id").GetString();
        if(!BoxTransport.ValidId(id) || folder.GetProperty("type").GetString()!="folder" ||
            folder.GetProperty("name").GetString()!=name || folder.GetProperty("parent").GetProperty("id").GetString()!="0")
            return(null,"invalid-response");
        await File.WriteAllTextAsync(path,id,ct);
        return(id,null);
    }
}
