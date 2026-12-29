using Trasto.Local;
using Trasto.Engine;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    readonly SmartBin bin=new();
    DateTimeOffset? lastReturn;
    bool returnVisible;
    ShiftReport[] shownFailures=[];
    static SlipSource SourceOf(Agent agent)=>agent==Agent.Codex?SlipSource.Codex:SlipSource.Claude;
    Homecoming Brief(Shift view)=>new(view,view.Watching(watchFrom)?watchFrom!.Value:
        view.Watching(lastReturn)?lastReturn!.Value:view.Now.AddDays(-1));

    void EvidenceChanged()
    {
        if(!AllowShift)return;
        expectBox|=deskItems.Any(r=>r.Source=="box" && r.Topic=="guard");
        expectLocal|=briefing.Current.Status==ReportStatus.Valid;
        var view=Snapshot();
        foreach(var report in view.Reports)bin.Observe(report,view.Now);
        if(returnVisible)RefreshReturn(true);
        refreshNeeds?.Invoke();
    }

    bool TryReturn()
    {
        if(!returned || !AllowShift)return false;
        var view=Snapshot();
        var box=deskItems.FirstOrDefault(e=>e is {Source:"box",Topic:"guard",Pending:true,Announced:false} && e.Fresh(view.Now));
        bool includeBox=box!=null && !deskIncomplete && view.Reports.Any(r=>r.Source==SlipSource.Box && r.Failed);
        var report=briefing.Pending(view.Now);
        var watch=follow?.Current;
        bool includeWatch=watch?.Waiting(view.Now)==true;
        var events=pending.Values.Where(s=>s.At<=view.Now && view.Now-s.At<TimeSpan.FromDays(1) &&
            ledger.Unread(Note.From(s))).ToArray();
        // Keep legacy notifications for anonymous input and the separate price inbox.
        if(events.Any(s=>s.Session==null) || events.Length==0 && !includeBox && report==null && !includeWatch)return false;
        lastReturn=awaySince??(events.Length>0?events.Min(s=>s.At).AddTicks(-1):view.Now.AddDays(-1));
        var home=Brief(view);
        bool show=includeBox || report!=null || includeWatch ||
            view.NeedsYou.Any(t=>events.Any(s=>s.Session==t.Last.Session && s.Agent==t.Last.Agent && s.At==t.Last.At));
        if(events.Length>0)ledger.Announced(events.Max(s=>s.At),view.Now);
        pending.Clear();
        returned=false;
        awaySince=null;
        batch.Stop();
        // Ordinary replies stay unread in Night watch. They do not wake the pet.
        if(!show)return false;
        if(includeBox)
        {
            bool offered=desk.TryMark(box!,false,view.Now);
            ReadDesk();
            if(!offered && report==null && !includeWatch && view.NeedsYou.Length==0)return false;
        }
        if(report!=null)briefing.Acknowledge(report);
        if(includeWatch)follow!.Mark(watch!.Last!.Run.Finished,false);
        UpdateDeskCounter();
        home=Brief(Snapshot());
        if(!home.Actionable)return false;
        ApplyReturn(home);
        Play(Scene.AgentEvent);
        return true;
    }

    void ApplyReturn(Homecoming home)
    {
        returnVisible=isDigest=true;
        shownFailures=home.Failures;
        displayed=null;
        displayedRows=home.View.NeedsYou.Select(t=>new DigestRow(t.Last,1)).ToArray();
        displayedAgent=displayedRows.FirstOrDefault()?.Last.Agent;
        card=home.Bubble();
    }

    void RefreshReturn(bool confirmed)
    {
        if(!returnVisible || scene!=Scene.AgentEvent || frame==Story.Sleep)return;
        var home=Brief(Snapshot());
        if(!AllowShift || !home.Actionable)
        {
            bool complete=!home.View.Incomplete && !home.View.Reports.Any(r=>r.Unknown);
            bool repaired=shownFailures.Length>0 && shownFailures.All(f=>home.View.Reports.Any(r=>
                r.Source==f.Source && r.At>f.At && r.Recovered>0 && !r.Failed));
            EndBubble(confirmed && complete && repaired);
            return;
        }
        ApplyReturn(home);
        Refresh();
    }
}

internal enum SlipSource { Local, Watch, Box, Codex, Claude }
internal enum Filed { Recovered, Reviewed, Answered, Replaced, Repeat }
internal sealed record Slip(SlipSource Source, Filed Why, DateTimeOffset At, int Count)
{
    internal string Line()
    {
        string source=Source switch {
            SlipSource.Local=>Pick("Local report","Informe local"),
            SlipSource.Watch=>Pick("Watched file","Archivo vigilado"),
            _=>Source.ToString()
        };
        string why=Why switch {
            Filed.Recovered=>Pick($"Tests recovered · {Count}",$"Pruebas recuperadas · {Count}"),
            Filed.Reviewed=>Pick("Notice reviewed","Aviso revisado"),
            Filed.Answered=>Pick("Permission answered","Permiso respondido"),
            Filed.Repeat=>Pick("Same failures · repeat skipped","Mismos fallos · aviso omitido"),
            _=>Pick("Newer signal replaced this notice","Una señal nueva sustituyó el aviso")
        };
        return $"{At.ToLocalTime():HH:mm}   {source}   ·   {why}";
    }
}

// One slip per observed transition. No thread keys, titles, paths or test names.
// Only a comparison with matched test identities can establish recovery.
internal sealed class SmartBin
{
    internal static string Title=>Pick("What’s in the bin?","¿Qué hay en el cubo?");
    readonly Queue<Slip> slips=new();
    readonly Dictionary<SlipSource,DateTimeOffset> through=[];
    readonly Dictionary<SlipSource,(DateTimeOffset Baseline,int Count)> recovered=[];
    DateTimeOffset clearedAt;
    internal void Clear(){slips.Clear();through.Clear();recovered.Clear();clearedAt=DateTimeOffset.UtcNow;}
    internal void Mail(DeskRecord[] previous,DeskRecord[] incoming,DateTimeOffset now)
    {
        var old=previous.SingleOrDefault(r=>r is {Source:"box",Topic:"guard"});
        var next=incoming.SingleOrDefault(r=>r is {Source:"box",Topic:"guard"});
        if(old is not {Guard:{} prior,Ticket:not null} || next is not {Guard:{} guard,Ticket:not null} ||
            !old.Valid() || !next.Valid() || !old.Fresh(now) || !next.Fresh(now) ||
            !prior.Lanes.SequenceEqual(guard.Lanes) || prior.BatchNumber!=guard.BatchNumber)return;
        if(!old.Seen && next.Seen)Add(SlipSource.Box,Filed.Reviewed,now);
        else if(string.CompareOrdinal(next.ObservedUtc,old.ObservedUtc)>0 && next.Announced)
            Add(SlipSource.Box,Filed.Repeat,now);
    }
    internal void Add(SlipSource source,Filed why,DateTimeOffset at,int count=1)
    {
        if(count<=0)return;
        if(slips.Count==8)slips.Dequeue();
        slips.Enqueue(new(source,why,at,count));
    }
    internal void Observe(ShiftReport report,DateTimeOffset now)
    {
        if(report.At is not {} at || at>now || now-at>=TimeSpan.FromDays(1))return;
        var stamp=report.Completed??at;
        if(stamp<=clearedAt || stamp>now || stamp<=through.GetValueOrDefault(report.Source))return;
        if(report.Recovered<0)return;
        through[report.Source]=stamp;
        if(report.Recovered>0)
        {
            // Several retries of the same baseline may each show the same tests
            // recovered. Count only the additional recoveries we can establish.
            int count=report.Recovered;
            if(report.Baseline is {} baseline)
            {
                if(recovered.TryGetValue(report.Source,out var prior) && prior.Baseline==baseline)
                    count-=prior.Count;
                if(count>0)recovered[report.Source]=(baseline,report.Recovered);
            }
            Add(report.Source,Filed.Recovered,stamp,count);
        }
        else if(report.Failed && report.Regressions==0 && report.Repeat)
            Add(report.Source,Filed.Repeat,stamp);
    }
    internal Slip[] Recent(DateTimeOffset now)=>slips.Where(s=>s.At<=now && now-s.At<TimeSpan.FromDays(1))
        .Reverse().OrderByDescending(s=>s.At).ToArray();
    internal string Explain(Shift view)
    {
        var lines=view.Reports.Where(r=>r.Unknown).Select(r=>r.Name+" · "+r.Score).ToArray();
        var prefix=lines.Length==0?"":Pick("Unconfirmed · outside the bin","Sin confirmar · fuera del cubo")+
            Environment.NewLine+string.Join(Environment.NewLine,lines)+Environment.NewLine+Environment.NewLine;
        return prefix+Explain(view.Now);
    }
    internal string Explain(DateTimeOffset now)
    {
        var items=Recent(now);
        if(items.Length==0)return Pick("Just crumbs. I’ll keep a slip here when I put something away.",
            "Solo hay migas. Guardaré una nota cuando retire un aviso.");
        return string.Join(Environment.NewLine+Environment.NewLine,items.Select(i=>i.Line()));
    }
}

internal sealed record Homecoming(Shift View,DateTimeOffset Since)
{
    internal static string Title=>Pick("Return briefing","Resumen de vuelta");
    internal ShiftThread[] Updates=>View.Threads.Where(t=>t.Last.At>Since).ToArray();
    internal int Requests=>View.NeedsYou.Count(t=>t.Last.State==Activity.Waiting);
    internal int Flagged=>View.NeedsYou.Length-Requests;
    internal ShiftReport[] Failures=>View.Reports.Where(r=>r.Failed)
        .OrderByDescending(r=>r.Regressions).ThenByDescending(r=>r.At).ToArray();
    internal bool Actionable=>View.NeedsYou.Length>0 || Failures.Length>0;
    internal string Lead
    {
        get
        {
            if(Requests>0)return Requests==1?Pick("One permission needs a look.","Hay un permiso por revisar."):
                Pick($"{Requests} permission requests to check.",$"Hay {Requests} permisos por revisar.");
            if(Failures.FirstOrDefault() is {} r)
            {
                if(r is {Recovered:1,Regressions:1})
                    return Pick("One test recovered. A different one failed.","Una prueba se recuperó. Otra ha fallado.");
                if(r.Regressions>0)return Pick($"New test failures · {r.Regressions}",$"Nuevos fallos · {r.Regressions}");
                return Pick("A test report still needs a look.","Queda un informe de pruebas por revisar.");
            }
            if(Flagged>0)return Pick("I saved the flagged replies for you.","Te guardé las respuestas destacadas.");
            return View.Headline;
        }
    }
    internal string Heading=>Pick($"Since {Since.ToLocalTime():HH:mm} · {Updates.Length} updated threads",
        $"Desde las {Since.ToLocalTime():HH:mm} · {Updates.Length} hilos actualizados");
    internal Card Bubble()
    {
        var r=Failures.FirstOrDefault();
        var first=Requests>0?Pick($"Permission requests · {Requests}",$"Peticiones de permiso · {Requests}"):
            r is {Regressions:>0}?Pick($"New test failures · {r.Regressions}",$"Fallos nuevos · {r.Regressions}"):
            r!=null?Pick($"Tests failing · {r.Total-r.Passed}",$"Pruebas fallidas · {r.Total-r.Passed}"):
            Pick($"Flagged threads · {Flagged}",$"Hilos destacados · {Flagged}");
        var last=Requests>0 && r!=null?Pick("Tests failed too · Tap me","También hay fallos · Tócame"):
            Pick("Tap me for your briefing","Tócame para el resumen");
        return new(Pick("WELCOME BACK","YA ESTÁS AQUÍ"),first,last);
    }
    internal string Read(Func<ShiftThread,string> title,int filed)
    {
        var lines=new List<string>();
        var requests=View.NeedsYou.Where(t=>t.Last.State==Activity.Waiting).ToArray();
        void Threads(ShiftThread[] rows)
        {
            foreach(var t in rows.Take(3))
                lines.Add($"  {title(t)} · {t.Detail(View.Now)}");
            if(rows.Length>3)lines.Add(Pick($"  + {rows.Length-3} more",$"  + {rows.Length-3} más"));
        }
        if(requests.Length>0)
        {
            lines.Add(Pick("Check permissions first","Revisa primero los permisos"));
            Threads(requests);
        }
        foreach(var r in View.Reports.OrderByDescending(r=>r.Failed).ThenByDescending(r=>r.Regressions))
        {
            lines.Add(r.Name+" · "+r.Score+(r.At is {} a?$" · {a.ToLocalTime():HH:mm}":""));
            if(r.Before>=0)lines.Add(Pick($"  Failures · {r.Before} → {r.Total-r.Passed}",
                $"  Fallos · {r.Before} → {r.Total-r.Passed}"));
            else if(r.Failed)lines.Add(Pick($"  Still failing · {r.Total-r.Passed}",$"  Siguen fallando · {r.Total-r.Passed}"));
            if(r.Recovered>=0 && r.Regressions>=0)
                lines.Add(Pick($"  Recovered · {r.Recovered}     New failures · {r.Regressions}",
                    $"  Recuperadas · {r.Recovered}     Fallos nuevos · {r.Regressions}"));
        }
        if(Flagged>0)
        {
            lines.Add(Pick("Other flagged threads · check the source","Otros hilos destacados · comprueba el origen"));
            Threads(View.NeedsYou.Where(t=>t.Last.State!=Activity.Waiting).ToArray());
        }
        if(lines.Count==0 && Updates.Length==0)lines.Add(Pick("No new thread activity.","Sin actividad nueva en los hilos."));
        var routine=Updates.Where(t=>t.Unread && !t.Attention && t.Last.State==Activity.Finished).ToArray();
        lines.Add("");
        lines.Add(Pick($"Other unread replies · {routine.Length}    Filed · {filed}",
            $"Otras respuestas sin leer · {routine.Length}    Archivados · {filed}"));
        Threads(routine);
        int starts=View.Threads.Count(t=>t.Last.State==Activity.Started);
        if(starts>0)lines.Add(Pick($"Starts without a result · {starts}",$"Inicios sin resultado · {starts}"));
        if(View.Incomplete || View.Threads.Length>=SessionInbox.Limit || View.Reports.Any(r=>r.Unknown))
            lines.Add(Pick("Some evidence is missing.","Faltan datos."));
        return string.Join(Environment.NewLine,lines);
    }
}
