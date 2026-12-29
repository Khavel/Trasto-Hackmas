using System.Xml;
using Trasto.Local;
using Trasto.Decisions;
using Trasto.Engine;

namespace Trasto.Pet;

internal static class FollowText
{
    internal static string Choose => Ui.Follow;
    internal static string Scope => Ui.Scope;
    internal static string Done => Ui.Stop;
    internal static string Reveal => Ui.Reveal;
    internal static string RevealScope => Ui.RevealScope;
    internal static Card Hint(string? name,int count)
    {
        if (string.IsNullOrEmpty(name))
            return new(Ui.OnlyHere,Ui.NoName,Ui.SeeOriginal);
        // Long identifiers are allowed to ellipsize. They never become a clickable link.
        return new(count==1 ? Ui.FailedTitle : Ui.OneOf,name,Ui.NoArgs);
    }
    internal static string StopDetail(FollowReading r)=>Ui.Pick($"Until {Hour(r.Until)} or quit · In memory only",$"Hasta las {Hour(r.Until)} o al salir · Solo en memoria");
    internal static Card CantStart => new(Ui.Tests,Ui.NotStarted,Ui.LocalTrx);
    internal static Card Stopped => new(Ui.Tests,Ui.Over,Ui.Released);
    internal static string Hour(DateTimeOffset t)=>t.ToLocalTime().ToString("HH:mm");
    internal static bool Resolved(TrxCounts shown,FollowReading next,DateTimeOffset now) =>
        shown.Passed<shown.Total && next.IsCurrent(now) && next.Last is { Run:var run } &&
        run.Total==shown.Total && run.Finished>shown.Finished && run.Passed==run.Total;

    internal static string Title(FollowReading r,bool discreet)
    {
        if (r.Status==ReportStatus.Waiting) return Ui.WatchChecking;
        if (!r.IsCurrent(DateTimeOffset.UtcNow)) return Ui.WatchUnclear;
        if (discreet) return Ui.Watching;
        if (r.Last!.Pending>0) return Ui.WatchPending;
        return r.Last.Run.Passed==r.Last.Run.Total ? Ui.WatchClear : Ui.WatchQuiet;
    }

    internal static Card Note(FollowReading r,bool discreet,bool initial=false)
    {
        string name=Ui.Tests;
        if (discreet) return new(name,Ui.OnWatch,Ui.ShowMore);
        if (!r.IsCurrent(DateTimeOffset.UtcNow) || r.Last is not { } latest)
        {
            string note=r.Status switch
            {
                ReportStatus.Missing => Ui.FileGone,
                ReportStatus.Mismatch => Ui.Changed,
                ReportStatus.WatchFailed => Ui.Retry,
                ReportStatus.Conflict => Ui.Concurrent,
                ReportStatus.Waiting => Ui.Checking,
                ReportStatus.Outdated => Ui.Stale,
                _ => Ui.BadFile
            };
            return new(name,note,r.Status==ReportStatus.WatchFailed ? Ui.Reselect :
                r.Last?.Pending>0 ? Ui.Kept : Ui.Uncertain);
        }
        var run=latest.Run;
        string time=Hour(run.Finished);
        string title=Ui.Pick($"ON WATCH   ·   {time}",$"MI RONDA   ·   {time}");
        string total=Ui.Pick($"{run.Passed} of {run.Total} passed.",$"{run.Passed} de {run.Total} en verde.");
        if (initial) return new(name,Ui.WatchingNow,total);
        if (run.Passed==run.Total) return new(title,Ui.AllGreen,total);
        if (latest.Change is { Changes.Regressions:>0 } change && latest.Pending>0)
            return DeskText.Regression(title,run.Total,change.Changes);
        int failed=run.Total-run.Passed;
        return new(title,failed==1 ? Ui.FailingOne : Ui.Pick($"{failed} tests are failing.",$"Fallan {failed} pruebas."),total);
    }
}

internal sealed partial class Companion
{
    ReportFollow? follow;
    TrxCounts? showingFollow;
    bool FollowWaiting=> !discreet.Checked && follow?.Current.Waiting(DateTimeOffset.UtcNow)==true;
    int FollowCount=>follow?.Current.Last is { Pending:>0 } ? 1:0;

    void FillFollow(ToolStripItemCollection rows)
    {
        var current=follow;
        var info=current?.Current;
        if (current==null || info?.Last==null)
        {
            rows.Add(new BranchItem(FollowText.Choose,Mark.Action,FollowText.Scope,()=>Post(ChooseFollow)));
            return;
        }
        bool canShow=info.IsCurrent(DateTimeOffset.UtcNow) && !discreet.Checked;
        var card=FollowText.Note(info,discreet.Checked);
        var label=FollowText.Title(info,discreet.Checked);
        string detail=canShow ? card.First+" · "+FollowText.Hour(info.Last!.Run.Finished) : card.First;
        rows.Add(new BranchItem(label,Mark.Action,detail,()=>DisplayFollow(current,info,true),
            acknowledge:canShow && info.Last!.Pending>0 ? ()=>SeeFollow(current,info) : null)
            {Enabled=canShow});
        if (canShow && info.Last is { Run:var run } && run.Passed<run.Total)
            rows.Add(new BranchItem(FollowText.Reveal,Mark.Action,FollowText.RevealScope,
                ()=>Post(()=>ShowMethod(current,run))));
        rows.Add(new BranchItem(FollowText.Done,Mark.Exit,
            FollowText.StopDetail(info),
            ()=>StopFollow(current)));
    }

    async void ChooseFollow()
    {
        if (closed || locked || choosingRuns || follow?.Current.Last!=null) return;
        choosingRuns=true;
        try
        {
            using var select=new OpenFileDialog
            {
                Title=Ui.WatchDialog,
                Filter=Ui.TrxFilter+"|*.trx",
                RestoreDirectory=true, Multiselect=false, CheckFileExists=true,
                DereferenceLinks=false, AddToRecent=false
            };
            if (select.ShowDialog()!=DialogResult.OK || locked || closed) return;
            string path=select.FileName;
            if (IsPartOfInbox(path,AppContext.BaseDirectory))
            {
                Play(Scene.Verified,new(Ui.Tests,Ui.HaveIt,Ui.SeeReport));
                return;
            }
            var item=await Task.Run(()=>new ReportFollow(path,f=>Post(()=>FollowChanged(f))));
            if (closed || locked || hide.Checked) {item.Dispose();return;}
            follow?.Dispose();
            follow=item;
            var state=item.Current;
            DisplayFollow(item,state,true,initial:true);
        }
        catch (Exception ex) when (DeskMailbox.StorageFault(ex) || ex is XmlException or InvalidDataException
            or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            if (!locked && !closed && !hide.Checked) Play(Scene.Verified,FollowText.CantStart);
        }
        finally { choosingRuns=false; if (!closed) NextNotice(); }
    }

    internal static bool IsPartOfInbox(string path,string app)
    {
        string absolute=Path.GetFullPath(path);
        foreach (var file in new[]{Inbox.Name,Inbox.Baseline})
            if (string.Equals(absolute,Path.GetFullPath(Path.Combine(app,"Partes",file)),StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    void FollowChanged(ReportFollow item)
    {
        if (closed || follow!=item) return;
        var read=item.Current;
        if (read.Last==null) {follow=null; item.Dispose();}
        if (locked) return;
        var now=DateTimeOffset.UtcNow;
        if (showingFollow is { } shown && (!read.IsCurrent(now) || read.Last!.Run!=shown))
            EndBubble(FollowText.Resolved(shown,read,now));
        UpdateDeskCounter();
        EvidenceChanged();
        NextNotice();
    }

    void StopFollow(ReportFollow item)
    {
        if (follow!=item) return;
        follow=null;
        item.Dispose();
        UpdateDeskCounter();
        if (!closed && !locked && !hide.Checked) Play(Scene.GoodNews,FollowText.Stopped);
    }

    async void ShowMethod(ReportFollow item,TrxCounts expected)
    {
        if (closed || locked || discreet.Checked || hide.Checked || choosingRuns || item!=follow) return;
        choosingRuns=true;
        try
        {
            string? hint=await Task.Run(()=>item.ReadHint(expected.Finished));
            if (closed || locked || discreet.Checked || hide.Checked || item!=follow || menu.Visible) return;
            var current=item.Current;
            if (current.Last?.Run!=expected || !current.IsCurrent(DateTimeOffset.UtcNow))
            {
                Play(Scene.Verified,DeskText.Unconfirmed);
                return;
            }
            Play(Scene.Verified,FollowText.Hint(hint,expected.Total-expected.Passed));
            showingFollow=expected;
        }
        finally { choosingRuns=false; if (!closed) NextNotice(); }
    }

    void SeeFollow(ReportFollow item,FollowReading expected)
    {
        if (closed || locked || discreet.Checked) return;
        if (item!=follow || expected.Last==null || !item.Mark(expected.Last.Run.Finished,true))
            Play(Scene.Verified,DeskText.Unconfirmed);
        UpdateDeskCounter();
    }

    void DisplayFollow(ReportFollow item,FollowReading expected,bool requested,bool initial=false)
    {
        if (closed || locked || item!=follow || hide.Checked || (!initial && discreet.Checked)) return;
        if (expected.Last is not { } state || (!initial && !item.Mark(state.Run.Finished,requested)))
        {
            if (requested) Play(Scene.Verified,DeskText.Unconfirmed);
            return;
        }
        UpdateDeskCounter();
        var note=FollowText.Note(expected,discreet.Checked,initial);
        bool celebrate=initial || (state.Run.Total==state.Run.Passed && expected.Status==ReportStatus.Valid);
        Play(celebrate ? Scene.GoodNews : Scene.Verified,note);
        showingFollow=state.Run;
    }

    void OfferFollow()
    {
        if (follow is not { } item || !automatic.Checked) return;
        var info=item.Current;
        if (info.Waiting(DateTimeOffset.UtcNow)) DisplayFollow(item,info,false);
    }
}
