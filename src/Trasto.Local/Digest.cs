using System.Text.Json;
using System.Text.RegularExpressions;

namespace Trasto.Local;

internal enum Hint { None, Decision, Blocked, Failures, Tests, Changes, Review }

internal sealed record Note(Agent Agent, Guid Session, DateTimeOffset At, Activity State, Hint Hint)
{
    internal static Note From(AgentSignal s, Hint hint = Hint.None) =>
        new(s.Agent,s.Session ?? Guid.Empty,s.At,s.State,hint);

    internal static Hint Classify(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 32768) return Hint.None;
        // Only positive, bounded sentence patterns. No commands, paths or captured text leave this method.
        var text = message.ToLowerInvariant().Replace("**","").Replace("__","");
        bool Has(string pattern) => Regex.IsMatch(text,pattern,RegexOptions.NonBacktracking,
            TimeSpan.FromMilliseconds(80));
        try
        {
            if (Has(@"\b(necesito (tu (confirmación|aprobación|permiso)|que (elijas|confirmes|apruebes))|pendiente de tu (aprobación|decisión)|i need your (approval|confirmation))\b")) return Hint.Decision;
            if (Has(@"\b(no (he podido|pude|puedo) (completar|continuar|ejecutar|acceder|terminar|compilar)|sigo bloquead[oa]|i (am blocked|could not complete))\b")) return Hint.Blocked;
            if (Has(@"\b(cero (errores|fallos)|sin (errores|fallos)|0 (fallos|failed|errores)|no (han )?fall[aó]|no (tests )?failed|ninguna prueba (ha )?fallado)\b"))
                return Hint.None;
            if (Has(@"\b([1-9]\d* (pruebas? (fallidas?|fallaron|ha fallado)|tests? failed|failed tests?)|fallaron [1-9]\d* pruebas|la compilación (ha fallado|falló)|build failed)\b"))
                return Hint.Failures;
            if (Has(@"\b(han pasado (las )?\d+ pruebas|todas las pruebas (han pasado|pasaron)|\d+ tests? passed|all tests passed|pruebas superadas)\b")) return Hint.Tests;
            if (Has(@"\b(he (implementado|corregido|actualizado|añadido|modificado|arreglado)|i (implemented|fixed|updated))\b")) return Hint.Changes;
            if (Has(@"\b(he (revisado|analizado|investigado)|i (reviewed|analyzed))\b")) return Hint.Review;
        }
        catch (RegexMatchTimeoutException) { }
        return Hint.None;
    }

    internal int Priority => State switch
    {
        Activity.Waiting => 0,
        Activity.Failed => 1,
        Activity.Interrupted => 2,
        _ when Hint is Hint.Decision or Hint.Blocked or Hint.Failures => 3,
        _ => 4
    };

    internal string Description => State switch
    {
        Activity.Approved => "Permiso concedido",
        Activity.Declined => "Permiso denegado",
        Activity.Waiting => "Pidió permiso",
        Activity.Failed => "Error del agente",
        Activity.Interrupted => "Turno interrumpido",
        Activity.Started => "Empezó un turno",
        _ => Hint switch
        {
            Hint.Decision => "Parece pedirte una decisión",
            Hint.Blocked => "Menciona un bloqueo",
            Hint.Failures => "Menciona fallos",
            Hint.Tests => "Dice que pasó las pruebas",
            Hint.Changes => "Menciona cambios",
            Hint.Review => "Menciona una revisión",
            _ => "Respondió"
        }
    };
}

internal sealed record DigestRow(Note Last, int Count);
internal static class Digest
{
    internal static DigestRow[] Build(IEnumerable<Note> notes, IEnumerable<AgentSignal> latest,
        DateTimeOffset now, DateTimeOffset? since = null, bool discreet = false)
    {
        // The journal and the live inbox carry the same timestamp for the same event.
        var floor = now.AddDays(-1);
        return notes.Concat(latest.Select(s => Note.From(s)))
            .Where(n => n.At >= floor && n.At <= now && (since == null || n.At >= since))
            .DistinctBy(n => (n.Agent,n.Session,n.At))
            .GroupBy(n => (n.Agent,n.Session))
            .Select(g => new DigestRow(g.MaxBy(n=>n.At)!,g.Count()))
            .Where(r=>r.Last.State != Activity.Started)
            .Select(r=>discreet ? r with { Last = r.Last with { Hint=Hint.None } } : r)
            .OrderBy(r=>r.Last.Priority).ThenByDescending(r=>r.Last.At).Take(SessionInbox.Limit).ToArray();
    }
}

internal static class NoteStore
{
    internal const int Limit = 256;
    static readonly JsonSerializerOptions Options = new(AgentSignal.Options)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter<Hint>(allowIntegerValues:false) },
        IgnoreReadOnlyProperties = true
    };

    internal static void Record(string folder, Note note)
    {
        try
        {
            if (Directory.CreateDirectory(folder).LinkTarget != null) return;
            string file = Path.Combine(folder,Guid.NewGuid().ToString("N")+".evt");
            using (var stream = new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(stream,note,Options);
            _ = Files(folder,note.At,true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static FileInfo[] Files(string folder,DateTimeOffset now,bool prune)
    {
        var dir = new DirectoryInfo(folder);
        if (!dir.Exists || dir.LinkTarget != null) return [];
        var files=dir.EnumerateFiles("*.evt").Where(f=>f.LinkTarget==null &&
            Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name),"N",out _))
            .OrderByDescending(f=>f.LastWriteTimeUtc).Take(1024).ToArray();
        if (prune)
            foreach (var f in files.Where((f,i)=>i>=Limit || f.LastWriteTimeUtc<now.UtcDateTime.AddDays(-1)))
                try { f.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return files.Take(Limit).ToArray();
    }

    internal static Note[] Read(string folder, DateTimeOffset now, bool prune=false)
    {
        var result=new List<Note>();
        try
        {
            foreach(var file in Files(folder,now,prune))
            {
                try
                {
                    if (file.Length is <=0 or >512) continue;
                    using var stream=file.OpenRead();
                    var n=JsonSerializer.Deserialize<Note>(stream,Options);
                    if (n != null && n.At <= now && n.At >= now.AddDays(-1) && n.Session!=Guid.Empty &&
                        Enum.IsDefined(n.Agent) && Enum.IsDefined(n.State) && n.State is not (Activity.Approved or Activity.Declined) && Enum.IsDefined(n.Hint)) result.Add(n);
                }
                catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
            }
        }
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return result.ToArray();
    }
}
