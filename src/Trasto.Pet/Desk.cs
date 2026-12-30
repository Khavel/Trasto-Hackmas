using System.Xml;
using Trasto.Decisions;
using Trasto.Engine;
using Trasto.Local;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    static string DeskFolder => Path.Combine(AppContext.BaseDirectory, "Recibos");
    readonly DeskMailbox desk = new(DeskFolder);
    readonly PetItem secondLook = new(PetRow.Lookout, Ui.SecondLook+" · 0");
    readonly System.Windows.Forms.Timer deskSettle = new() { Interval=225 };
    FileSystemWatcher? deskWatcher;
    DeskRecord[] deskItems = [];
    DeskRecord? currentDesk;
    bool deskIncomplete, choosingRuns;
    bool DeskWaiting => !discreet.Checked && deskItems.Any(entry =>
        entry.Pending && !entry.Announced && Confirmed(entry) && entry.Fresh(DateTimeOffset.UtcNow));

    void SetupDesk()
    {
        menu.Items.Insert(3, secondLook);
        secondLook.DropDownItems.Add(new BranchItem(Ui.StillHere, Mark.Empty) { Enabled=false });
        secondLook.DropDownOpening += (_,_) => FillDesk();
        deskSettle.Tick += (_,_) =>
        {
            deskSettle.Stop();
            if (locked) return;
            ReadDesk();
            NextNotice();
        };
    }

    void StartDesk()
    {
        void Changed(object? sender, FileSystemEventArgs e)
        {
            if (e.Name == null || !DeskMailbox.Names.Contains(e.Name, StringComparer.OrdinalIgnoreCase)) return;
            Post(() => { deskSettle.Stop(); deskSettle.Start(); });
        }
        try
        {
            desk.Ensure();
            deskWatcher = new FileSystemWatcher(DeskFolder,"*.local.json")
            {
                IncludeSubdirectories=false, NotifyFilter=NotifyFilters.FileName | NotifyFilters.LastWrite
            };
            deskWatcher.Created += Changed;
            deskWatcher.Renamed += Changed;
            deskWatcher.Deleted += Changed;
            deskWatcher.Changed += Changed;
            deskWatcher.Error += (_,_) => Post(DeskWatchError);
            deskWatcher.EnableRaisingEvents=true;
            ReadDesk();
        }
        catch (Exception e) when (DeskMailbox.StorageFault(e)) { DeskWatchError(); }
    }

    void DeskWatchError()
    {
        deskWatcher?.Dispose();
        deskWatcher=null;
        ReadDesk();
    }

    void ReadDesk()
    {
        if (closed || locked) return;
        var now=DateTimeOffset.UtcNow;
        var incoming=desk.List(now, out deskIncomplete);
        if(AllowShift && !deskIncomplete)bin.Mail(deskItems,incoming,now);
        // A temporary read error is not proof of recovery.
        deskItems=deskIncomplete ? incoming.Concat(deskItems.Where(old=>old.Fresh(now) &&
            !incoming.Any(current=>current.FileName==old.FileName))).ToArray() : incoming;
        UpdateDeskCounter();
        EvidenceChanged();
        if (scene==Scene.Verified && currentDesk is { } visible &&
            (!Confirmed(visible) || !deskItems.Any(x=>x.Pending && x.FileName==visible.FileName && x.Ticket==visible.Ticket)))
            EndBubble(Confirmed(visible) && Resolved(visible,deskItems,now));
    }

    internal static bool Resolved(DeskRecord shown, DeskRecord[] latest, DateTimeOffset now)
    {
        if (shown.Ticket==null || !shown.Fresh(now)) return false;
        var replacement=latest.FirstOrDefault(x=>x.FileName==shown.FileName);
        if (replacement is not {Ticket:null}) return false;
        try { return replacement.Merge(shown,now).Ticket==null; }
        catch (InvalidDataException) { return false; }
    }

    void UpdateDeskCounter()=>secondLook.Text=Ui.SecondLook+" · "+(deskItems.Count(x=>x.Pending)+FollowCount);

    void FillDesk()
    {
        ReadDesk();
        var rows=secondLook.DropDownItems;
        while (rows.Count>0) rows[0].Dispose();
        rows.Add(new BranchItem(Ui.Tour,Mark.Action,
            Ui.TourDetail, () => Play(Scene.Tour)));
        rows.Add(new BranchItem(Ui.Puzzle,Mark.Action,
            Ui.PuzzleDetail, () => Play(Scene.Switch)));
        rows.Add(new BranchItem(Ui.Compare,Mark.Action,
            Ui.CompareDetail, () => Post(ChooseRuns)));
        FillTestCommand(rows);
        FillBox(rows);
        FillFollow(rows);
        if (deskIncomplete || deskWatcher==null)
            rows.Add(new BranchItem(Ui.Incomplete,Mark.Empty,
                deskWatcher==null ? Ui.RestartReceipts : Ui.UnreadableReceipt) { Enabled=false });
        else if (deskItems.Length==0)
            rows.Add(new BranchItem(Ui.NoRecent, Mark.Empty,Ui.RecentHint) { Enabled=false });
        foreach (var item in deskItems)
        {
            var summary = DeskText.Note(item,discreet.Checked);
            string kind = item.Guard!=null ? Ui.TestLabel : Ui.Renewal;
            string source = item.Source=="box" ? "Box" : "Local";
            string state = !Confirmed(item) ? Ui.Pick("Previous","Anterior") : item.Pending ? Ui.Unread : item.Seen ? Ui.Seen : Ui.Resolved;
            rows.Add(new BranchItem(kind+" · "+source+" · "+state,item.Pending ? Mark.Action : Mark.Seen,
                summary.First, () => DisplayDesk(item,true),
                acknowledge:item.Pending ? () => MarkDesk(item) : null));
        }
        BranchItem.LayoutBranch(secondLook,menuZoom,Area,352);
    }

    void MarkDesk(DeskRecord expected)
    {
        if (locked || closed) return;
        bool saved=desk.TryMark(expected,true,DateTimeOffset.UtcNow);
        ReadDesk();
        if (!saved) Play(Scene.Verified,DeskText.Unconfirmed);
    }

    void DisplayDesk(DeskRecord expected, bool requested)
    {
        if (locked || closed || !requested && hide.Checked) return;
        ReadDesk();
        var active=deskItems.FirstOrDefault(x=>x.FileName==expected.FileName && x.Ticket==expected.Ticket &&
            x.ObservedUtc==expected.ObservedUtc);
        if (active==null || !Confirmed(active) || active.Pending && !desk.TryMark(active, requested,DateTimeOffset.UtcNow))
        {
            if (requested) Play(Scene.Verified,DeskText.Unconfirmed);
            return;
        }
        ReadDesk();
        currentDesk=requested ? null : active;
        Play(active.Ticket==null ? Scene.GoodNews : Scene.Verified,DeskText.Note(active,discreet.Checked));
    }

    bool Confirmed(DeskRecord entry)=>!(boxUnconfirmed && entry is {Source:"box",Topic:"guard"});

    void OfferDesk()
    {
        if (!DeskWaiting || hide.Checked || locked || discreet.Checked || !automatic.Checked) return;
        var offer=deskItems.FirstOrDefault(entry=>Confirmed(entry) && entry is { Pending:true, Announced:false } &&
            entry.Fresh(DateTimeOffset.UtcNow));
        if (offer!=null) DisplayDesk(offer,false);
    }

    async void ChooseRuns()
    {
        if (closed || locked || choosingRuns) return;
        choosingRuns=true;
        try
        {
            using var select = new OpenFileDialog
            {
                Title=Ui.CompareDialog,
                Filter=Ui.TrxFilter+"|*.trx",
                RestoreDirectory=true, Multiselect=true, CheckFileExists=true,
                DereferenceLinks=false, AddToRecent=false
            };
            if (select.ShowDialog()!=DialogResult.OK || locked || closed) return;
            string[] paths=select.FileNames;
            var result = await Task.Run(()=>CompareFiles(paths));
            if (closed || locked || hide.Checked) return;
            Play(result.Fine ? Scene.GoodNews : Scene.Verified,result.Note);
        }
        catch (Exception ex) when (DeskMailbox.StorageFault(ex) || ex is XmlException or
            InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            if (!locked && !closed && !hide.Checked) Play(Scene.Verified,DeskText.CannotCompare);
        }
        finally
        {
            choosingRuns=false;
            if (!closed) NextNotice();
        }
    }

    internal static (Card Note,bool Fine) CompareFiles(string[] paths)
    {
        // Only a pair chosen by the user. Nothing is copied, persisted or delivered.
        if (paths.Length!=2 || string.Equals(paths[0],paths[1],StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        using var a=TrxExporter.OpenLocal(paths[0]);
        using var b=TrxExporter.OpenLocal(paths[1]);
        var now=DateTimeOffset.UtcNow;
        var pair=TrxReader.CompareDetailed(a,b,now,sortByTime:true);
        if (now - pair.First.Finished >= TimeSpan.FromDays(1)) throw new InvalidDataException();
        return (DeskText.Pair(pair),pair.Retry.Total==pair.Retry.Passed);
    }
}
