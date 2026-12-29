using Trasto.Engine;
using Trasto.Local;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

// Projection of the signals we actually received. A provider reply, a read
// marker and a verified report are three separate facts.
internal sealed record ShiftThread(Note Last, Note[] Timeline, bool Unread)
{
    internal bool Attention => Unread && Last.State != Activity.Started && Last.Priority < 4;
    internal bool OpenEnded => Last.State is Activity.Started or Activity.Waiting or Activity.Approved or Activity.Declined;
    internal string Next => Last.State switch
    {
        Activity.Waiting => Pick("Check whether the permission prompt is still open. No approval was sent.",
            "Comprueba si aún pide permiso. No se ha aprobado nada."),
        Activity.Approved => Pick("Permission approved. Check the command result separately.", "Permiso concedido. Comprueba el resultado aparte."),
        Activity.Declined => Pick("Permission declined. Check the next step with the agent.", "Permiso denegado. Revisa el siguiente paso con el agente."),
        Activity.Started => Pick("Check the original session. No later event was received.",
            "Comprueba la sesión original. No llegó ningún evento posterior."),
        Activity.Failed => Pick("Inspect the failed turn before retrying.", "Revisa el turno fallido antes de reintentar."),
        Activity.Interrupted => Pick("Check partial work before resuming.", "Revisa los cambios parciales antes de continuar."),
        _ => Last.Hint switch
        {
            Hint.Decision => Pick("Find the unanswered question in the original thread.", "Busca la pregunta pendiente en el hilo original."),
            Hint.Blocked => Pick("Confirm what is still blocking the task.", "Confirma qué sigue bloqueando la tarea."),
            Hint.Failures => Pick("Check the latest test report before diagnosing.", "Revisa el último informe antes del diagnóstico."),
            Hint.Tests or Hint.Changes => Pick("Verify the change against the requested outcome.", "Verifica el cambio frente al objetivo."),
            _ => Pick("Review the last reply and confirm the next step.", "Revisa la última respuesta y confirma el siguiente paso.")
        }
    };

    internal string Detail(DateTimeOffset now)
    {
        int minutes=(int)Math.Max(0,(now-Last.At).TotalMinutes);
        var age=minutes==0?Pick("just now","ahora"):Pick($"{minutes}m ago",$"hace {minutes} min");
        return $"{Last.Agent} · {Summary(Last)} · {age}";
    }

    // Only closed vocabulary and timestamps. Even a malicious title or folder
    // cannot insert an instruction into another agent's context.
    internal string Handoff()
    {
        var lines=new List<string> { Last.Agent+" · "+Pick("Session handoff","Relevo de sesión"),
            Pick("Recent signals in UTC, oldest first","Señales recientes en UTC, en orden") };
        foreach(var n in Timeline.TakeLast(6))
            lines.Add($"{n.At.UtcDateTime:yyyy-MM-dd HH:mm:ss} · {Summary(n)}");
        lines.Add("");
        lines.Add(Pick("Reply labels are hints. No build or test result is inferred.",
            "Las etiquetas son pistas. No confirman la compilación ni las pruebas."));
        lines.Add(Pick("Next step — ","Siguiente paso — ")+Next);
        return string.Join(Environment.NewLine,lines);
    }
}

internal sealed record ShiftReport(string Name,DateTimeOffset? At,int Passed,int Total,int Before=-1,int Regressions=-1,
    int Recovered=-1,SlipSource Source=SlipSource.Local,DateTimeOffset? Completed=null,bool Repeat=false,DateTimeOffset? Baseline=null)
{
    internal bool Unknown => At==null;
    internal bool Failed => !Unknown && Passed<Total;
    internal string Score => Unknown?Pick("Unconfirmed","Sin confirmar"):
        Pick($"{Passed}/{Total} passed",$"{Passed}/{Total} superadas");
    internal string Handoff()
    {
        if(At is not {} stamp)
            return Name+" · "+Pick("No current result. Check the source before retrying.","Sin resultado actual. Comprueba el origen.");
        var lines=new List<string>{$"{Name} · {stamp.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC",Score};
        if(Before>=0) lines.Add(Pick($"Failed tests before and after · {Before} → {Total-Passed}",
            $"Fallos antes y después · {Before} → {Total-Passed}"));
        if(Regressions>=0) lines.Add(Pick($"New failures · {Regressions}",$"Fallos nuevos · {Regressions}"));
        lines.Add(Failed?Pick("Next step — Inspect the failures and rerun the same suite.",
            "Siguiente paso — Revisa los fallos y repite la misma batería."):
            Pick("Next step — Confirm this report covers the intended change.",
            "Siguiente paso — Confirma que el informe cubre el cambio previsto."));
        return string.Join(Environment.NewLine,lines);
    }
}

internal sealed record Shift(DateTimeOffset Now,ShiftThread[] Threads,ShiftReport[] Reports,bool Incomplete)
{
    internal static string Needs => Pick("Needs you","Te necesitan");
    internal static string Bed => Pick("Can I go to bed?","¿Me puedo ir a dormir?");
    internal static string Transfer => Pick("Prepare handoff","Preparar relevo");
    internal static string Watch => Pick("Keep watch","Hacer guardia");
    internal static string Refresh => Pick("Refresh","Actualizar");
    internal static string Copy => Pick("Copy handoff","Copiar relevo");
    internal ShiftThread[] NeedsYou => Threads.Where(t=>t.Attention).ToArray();
    internal static bool Available(bool locked,bool hidden,bool privateMode,bool closing) =>
        !locked && !hidden && !privateMode && !closing;

    internal static ShiftThread[] Group(DateTimeOffset now,IEnumerable<Note> journal,IEnumerable<AgentSignal> inbox,
        Func<Note,bool> unread)
    {
        // Reduce before filtering by read state. A newer start or already seen
        // reply supersedes an old permission prompt, even without a new alert.
        return journal.Concat(inbox.Select(s=>Note.From(s)))
            .Where(n=>n.Session!=Guid.Empty && n.At<=now && now-n.At<TimeSpan.FromDays(1))
            .GroupBy(n=>(n.Agent,n.Session))
            .Select(g=>{
                var history=g.DistinctBy(n=>n.At).OrderBy(n=>n.At).ToArray();
                return new ShiftThread(history[^1],history,unread(history[^1]));
            })
            .OrderByDescending(t=>t.Attention).ThenBy(t=>t.Attention?t.Last.Priority:4)
            .ThenByDescending(t=>t.Last.At).Take(SessionInbox.Limit).ToArray();
    }

    internal static ShiftReport[] Evidence(DateTimeOffset now,Trasto.Local.Reading inbox,FollowReading? follow,
        IEnumerable<DeskRecord> records,bool deskIncomplete,bool expectBox=false,bool expectLocal=false)
    {
        var result=new List<ShiftReport>();
        ShiftReport Missing(string name)=>new(name,null,0,0);
        string file=Pick("Local report","Informe local"),watch=Pick("Watched file","Archivo vigilado");
        if(inbox is {Status:ReportStatus.Valid,Run:{} run} && run.Finished<=now && now-run.Finished<TimeSpan.FromDays(1))
            result.Add(new(file,run.Finished,run.Passed,run.Total,Regressions:run.Pair?.Changes.Regressions??-1,Recovered:run.Pair?.Changes.Recovered??-1,Baseline:run.Pair?.First.Finished));
        else if(expectLocal || inbox.Status!=ReportStatus.Missing)result.Add(Missing(file));
        if(follow!=null)
        {
            if(follow.IsCurrent(now) && follow.Last is {} item)
            {
                // TrxSeries preserves the last meaningful delta across quiet reruns.
                bool repeat=item.Runs>1 && item.Change?.Retry.Finished!=item.Run.Finished;
                result.Add(new(watch,item.Run.Finished,item.Run.Passed,item.Run.Total,
                    Regressions:repeat?0:item.Change?.Changes.Regressions??-1,
                    Recovered:repeat?0:item.Change?.Changes.Recovered??-1,Source:SlipSource.Watch,Repeat:repeat && !item.ShouldNotify));
            }
            else result.Add(Missing(watch));
        }
        // Never mix the sample mailbox, prices, or old data into a real shift.
        var box=records.FirstOrDefault(r=>r.Source=="box" && r.Topic=="guard");
        string source=Pick("Box · reported tests","Box · pruebas recibidas");
        if(deskIncomplete)result.Add(Missing(Pick("Receipt inbox","Buzón de recibos")));
        else if(box!=null)
        {
            if(box.Valid() && box.Fresh(now) && Wire.Time(box.ObservedUtc,out var at) && box.Guard is {} guard)
            {
                var lanes=guard.Lanes;
                var delta=NightMemory.Changes(lanes);
                Wire.Time(lanes.Max(l=>l.First.CompletedUtc),out var baseline);
                Wire.Time(lanes.Max(l=>l.Current.CompletedUtc),out var completed);
                result.Add(new(source,at,lanes.Sum(l=>l.Current.Passed),lanes.Sum(l=>l.Current.Total),
                    lanes.Sum(l=>l.First.Total-l.First.Passed),delta?.Regressions??-1,delta?.Recovered??-1,SlipSource.Box,completed,Baseline:baseline));
            }
            else result.Add(Missing(source) with {Source=SlipSource.Box});
        }
        else if(expectBox)result.Add(Missing(source) with {Source=SlipSource.Box});
        return result.ToArray();
    }

    internal string FirstRequest => NeedsYou.FirstOrDefault()?.Detail(Now)??Pick("No flagged replies","Sin respuestas destacadas");
    internal string NeedsLabel => $"{Needs} · {NeedsYou.Length}";

    internal string Headline => NeedsYou.Length>0?Pick("Check these first","Revisa esto primero"):
        Reports.Any(r=>r.Failed)?Pick("Tests need a look","Hay pruebas que revisar"):
        Threads.Any(t=>t.OpenEnded)||Incomplete||Reports.Any(r=>r.Unknown)||Threads.Length>=SessionInbox.Limit?Pick("I’m missing updates","Me faltan datos"):
        Threads.Length==0 && Reports.Length==0?Pick("No recent evidence","Sin datos recientes"):
        Pick("No known blockers","Sin bloqueos conocidos");

    internal bool Watching(DateTimeOffset? since)=>since is {} start && Now>=start && Now-start<TimeSpan.FromDays(1);

    internal static Card ReturnCard(DigestRow[] rows,DateTimeOffset since)
    {
        int count=rows.Length;
        int needs=rows.Count(r=>r.Last.Priority<4);
        return new(Pick($"SINCE {since.ToLocalTime():HH:mm}",$"DESDE LAS {since.ToLocalTime():HH:mm}"),
            Pick($"Updated threads · {count}",$"Hilos actualizados · {count}"),
            Pick($"Needs you · {needs}   /   Tap Trasto",$"Te necesitan · {needs}   /   Tócame"));
    }

    internal string Bedtime(DateTimeOffset? since)
    {
        int waiting=Threads.Count(t=>t.Last.State==Activity.Waiting);
        int started=Threads.Count(t=>t.OpenEnded && t.Last.State!=Activity.Waiting);
        int ordinary=Threads.Count(t=>t.Unread && t.Last.State==Activity.Finished && !t.Attention);
        var lines=new List<string>();
        if(since is {} start && Now>=start && Now-start<TimeSpan.FromDays(1))
        {
            int changed=Threads.Count(t=>t.Last.At>start);
            lines.Add(Pick($"Since {start.ToLocalTime():HH:mm} · Updated threads · {changed}",
                $"Desde las {start.ToLocalTime():HH:mm} · Hilos actualizados · {changed}"));
        }
        lines.Add(Pick($"Needs you · {NeedsYou.Length}    Other unread replies · {ordinary}",
            $"Te necesitan · {NeedsYou.Length}    Otras respuestas · {ordinary}"));
        lines.Add(Pick($"Last signal was a request · {waiting}",$"Última señal de permiso · {waiting}"));
        lines.Add(Pick($"Starts without a later signal · {started}",$"Inicios sin señal posterior · {started}"));
        foreach(var t in Threads.Where(t=>t.OpenEnded).Take(4))
            lines.Add("  "+t.Detail(Now));
        if(Reports.Length>0)lines.Add("");
        foreach(var r in Reports)
            lines.Add($"{r.Name} · {r.Score}"+(r.At is {} a?$" · {a.ToLocalTime():HH:mm}":""));
        if(Incomplete || Threads.Length>=SessionInbox.Limit)lines.Add(Pick("Some inputs may be missing.","Pueden faltar datos."));
        lines.Add("");
        lines.Add(Pick("Only observed signals · up to 32 threads in 24 h. Stop-only hooks miss starts and requests. Check the agents before shutting down.",
            "Solo señales recibidas · hasta 32 hilos en 24 h. Stop no detecta inicios ni permisos. Revisa los agentes antes de apagar."));
        return string.Join(Environment.NewLine,lines);
    }
}

