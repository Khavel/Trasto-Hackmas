using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace Trasto.Local;

// One short-lived server per batch. Only read IDs already present in the local inbox.
internal static class CodexLookup
{
    static string? Command()
    {
        if (!OperatingSystem.IsWindows()) return null;
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
        string path = Path.GetFullPath(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"codex.path")).Trim());
        var package = Directory.GetParent(path)?.Parent?.Parent;
        if (package?.Parent == null || !package.Parent.FullName.Equals(root,StringComparison.OrdinalIgnoreCase)
            || !package.Name.StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)
            || !package.Name.EndsWith("__2p2nqsd0c76g0",StringComparison.OrdinalIgnoreCase)
            || !Path.Combine(package.FullName,"app","resources","codex.exe").Equals(path,StringComparison.OrdinalIgnoreCase)
            || !File.Exists(path)) return null;
        return path;
    }

    internal static async Task<IReadOnlyDictionary<Guid,CodexReceipt>> Read(
        IEnumerable<Guid> requested, CancellationToken token)
    {
        Dictionary<Guid,CodexReceipt> replies=[];
        var ids=requested.Where(id=>id!=Guid.Empty).Distinct().Take(SessionInbox.Limit).ToArray();
        if (ids.Length==0 || token.IsCancellationRequested) return replies;
        try
        {
            if (Command() is not string path) return replies;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var ct=timeout.Token;
            using var process=new Process
            {
                StartInfo=new ProcessStartInfo(path,"app-server --listen stdio://")
                {
                    WorkingDirectory=AppContext.BaseDirectory,
                    UseShellExecute=false, CreateNoWindow=true,
                    RedirectStandardInput=true, RedirectStandardOutput=true, RedirectStandardError=true,
                    StandardOutputEncoding=System.Text.Encoding.UTF8
                }
            };
            if (!process.Start()) return replies;
            try
            {
                _=process.StandardError.BaseStream.CopyToAsync(Stream.Null,ct);
                await Exchange(process.StandardInput,process.StandardOutput,ids,replies,ct);
            }
            finally
            {
                try { process.StandardInput.Close(); } catch(IOException) { }
                if (!process.HasExited && !process.WaitForExit(350)) process.Kill();
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException
            or InvalidOperationException or Win32Exception or InvalidDataException or JsonException or KeyNotFoundException
            or ArgumentException or NotSupportedException) { }
        return replies;
    }

    internal static async Task Exchange(TextWriter input,TextReader output,IEnumerable<Guid> ids,
        Dictionary<Guid,CodexReceipt> replies,CancellationToken ct)
    {
        async Task<JsonDocument?> Request(int seq,string method,object args)
        {
            var line=JsonSerializer.Serialize(new { method,id=seq,@params=args });
            await input.WriteLineAsync(line.AsMemory(),ct);
            await input.FlushAsync(ct);
            for (int i=0;i<60;i++)
            {
                var response=await output.ReadLineAsync(ct);
                if (response==null || response.Length>1024*1024) throw new InvalidDataException();
                var doc=JsonDocument.Parse(response,new JsonDocumentOptions { AllowDuplicateProperties=false });
                var root=doc.RootElement;
                if (root.ValueKind==JsonValueKind.Object && root.TryGetProperty("id",out var number) &&
                    number.ValueKind==JsonValueKind.Number && number.TryGetInt32(out int id) && id==seq)
                {
                    if (root.TryGetProperty("result",out _) && !root.TryGetProperty("error",out _)) return doc;
                    doc.Dispose();
                    return null;
                }
                doc.Dispose();
            }
            throw new InvalidDataException();
        }
        using var hello=await Request(1,"initialize",new {clientInfo=new {name="Trasto",title="Trasto",version="0.5.3"}});
        if (hello==null) return;
        await input.WriteLineAsync("""{"method":"initialized","params":{}}""".AsMemory(),ct);
        int seq=1;
        foreach (var id in ids.Where(x=>x!=Guid.Empty).Distinct().Take(SessionInbox.Limit))
        {
            ct.ThrowIfCancellationRequested();
            using var reply=await Request(++seq,"thread/read",new {threadId=id.ToString("D"),includeTurns=false});
            if (reply==null) continue;
            try { replies[id]=CodexReceipt.Parse(reply.RootElement.GetProperty("result"),id); }
            catch(Exception e) when (e is InvalidDataException or InvalidOperationException or KeyNotFoundException
                or ArgumentException or JsonException) { }
        }
    }
}
