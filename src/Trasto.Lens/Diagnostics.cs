using System.Text;
using System.Text.Json;

namespace Trasto.Lens;

// Only fixed codes can cross this boundary. In particular a browser diagnostic
// cannot claim that the desktop displayed anything or initiate research.
internal static class Diagnostics
{
    const int Capacity=64;
    static bool Trigger(string s) => s is "install" or "startup" or "permission" or
        "activate" or "load" or "focus" or "manual";

    static bool Flags(string s) => s=="-" || s.Split(',') is {Length: <=4} flags &&
        flags.All(f=>f is "partial" or "different" or "badge" or "storage");

    public static bool TryTrace(byte[] packet,out string entry)
    {
        entry="";
        // Chrome's one-shot sendNativeMessage expects an object. Accept the
        // older string frame for clients already connected via a Port.
        string? value;
        if(packet[0]=='"')value=JsonSerializer.Deserialize<string>(packet);
        else
        {
            using var doc=JsonDocument.Parse(packet,new JsonDocumentOptions{MaxDepth=1});
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("diagnostic",out var field))
                return false;
            if(root.EnumerateObject().Count()!=1 || field.ValueKind!=JsonValueKind.String)
                throw new InvalidDataException();
            value=field.GetString();
        }
        var parts=value?.Split(':');
        if(parts is ["trace","worker","enabled" or "disabled","-"])
        {
            entry=$"extension worker {parts[2]} -";
            return true;
        }
        if(parts is not ["trace",var via,var reason,var flags] || !Trigger(via) || !Flags(flags) ||
            reason is not ("cooldown" or "changed" or "minimized" or "inactive" or "error" or
                "cancelled" or "timeout" or "disconnected" or "enabled" or "disabled" or
                "cancel-focus" or "cancel-tab" or "cancel-window" or "cancel-missing" or
                "cancel-navigation" or "cancel-loading" or "cancel-permission" or
                "previous-missing" or "previous-origin"))throw new InvalidDataException();
        entry=$"extension {via} {reason} {flags}";
        return true;
    }

    public static (string Mode,string Detail) Confirmation(byte[] data)
    {
        if(data.AsSpan().SequenceEqual("true"u8))return ("legacy","");
        if(data[0]!='"')return ("invalid","");
        var label=JsonSerializer.Deserialize<string>(data);
        if(label is "manual" or "automatic")return (label,"");
        if(label?.Split(':') is ["automatic",var via,var flags] && via!="manual" && Trigger(via) && Flags(flags))
            return ("automatic",$" {via} {flags}");
        return ("invalid","");
    }

    // Only a pre-created, local development log enables persistence. Deleting
    // it disables writes. Keep the last 64 entries, even across host restarts.
    public static async Task<bool> Record(string entry)
    {
        string path=Path.Combine(AppContext.BaseDirectory,"fine-print.log");
        for(int attempt=0;attempt<4;attempt++)
        {
            try
            {
                if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
                using var file=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
                if(file.Length>16384)return false;
                byte[] buf=new byte[file.Length];
                file.ReadExactly(buf);
                var rows=Encoding.ASCII.GetString(buf).Split('\n',StringSplitOptions.RemoveEmptyEntries);
                if(rows.Any(row=>!row.StartsWith("trasto ",StringComparison.Ordinal)||row.Length>180))return false;
                string line=$"trasto {DateTimeOffset.Now:O} {entry}";
                var output=Encoding.ASCII.GetBytes(string.Join("\n",rows.TakeLast(Capacity-1).Append(line))+"\n");
                file.Position=0;
                file.Write(output);
                file.SetLength(output.Length);
                return true;
            }
            catch(IOException) when(attempt<3){await Task.Delay(12);}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
        }
        return false;
    }
}
