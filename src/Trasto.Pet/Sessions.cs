using System.ComponentModel;
using System.Diagnostics;
using Trasto.Local;
using Activity = Trasto.Local.Activity;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    readonly Dictionary<string, AgentSignal> known = [];
    readonly Dictionary<string, AgentSignal> pending = [];
    readonly Dictionary<Guid, SessionLabel> labels = [];
    readonly PetItem sessions = new(PetRow.Chats,Ui.Conversations);
    readonly System.Windows.Forms.Timer titleGrace = new();
    readonly PetItem discreet = new(PetRow.Privacy,Ui.Discreet) { CheckOnClick = true };
    readonly string privacyMarker = Path.Combine(AppContext.BaseDirectory, "discreto.local");
    AgentSignal? displayed;

    void SetupSessions()
    {
        titleGrace.Tick += (_, _) => { titleGrace.Stop(); NextNotice(); };
        SetupGuard();
        menu.Items.Add(sessions);
        sessions.DropDownItems.Add(new BranchItem(Ui.Empty,Mark.Empty) { Enabled = false });
        sessions.DropDownOpening += (_, _) => FillSessions();
        menu.Items.Add(discreet);
        discreet.Checked = File.Exists(privacyMarker);
        discreet.Click += (_, _) =>
        {
            if(discreet.Checked) StopBox();
            try
            {
                if (discreet.Checked && !File.Exists(privacyMarker))
                {
                    using var marker = File.Open(privacyMarker, FileMode.CreateNew, FileAccess.Write);
                }
                if (!discreet.Checked) File.Delete(privacyMarker);
                privacyNotSaved=false;
                discreet.Text = Ui.Discreet;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { privacyNotSaved=true; discreet.Text = Ui.PrivacyError; }
            ResetLookup();
            ClearGroup();
            notes=[];
            if (discreet.Checked) {bin.Clear();expectBox=expectLocal=false;shownFailures=[];lastReturn=null;watchFrom=null;lastQuote=null;receiptWindow?.Close();}
            if (IsOffer(scene)||scene is Scene.AgentEvent or Scene.Verified or Scene.GoodNews or Scene.Report) Rest();
            ReadDesk();
            ReadAgents(true);
        };
        overlay.OpenRequested += () => {
            var origin=scene;
            if(origin is Scene.Intro or Scene.Sample) Post(()=>OpenFirstLook(origin));
            else if(IsOffer(scene)&&frame.Alpha==1&&card.Link)Post(()=>ShowReceipt(lastQuote));
            else OpenDisplayed();
        };
    }

    SessionLabel? Label(AgentSignal signal) => !discreet.Checked && signal.Agent == Agent.Codex && signal.Session is Guid id
        ? labels.GetValueOrDefault(id) : null;

    void FillSessions()
    {
        while (sessions.DropDownItems.Count > 0) sessions.DropDownItems[0].Dispose();
        if (known.Count == 0) sessions.DropDownItems.Add(new BranchItem(Ui.Empty,Mark.Empty) { Enabled = false });
        if (!discreet.Checked && notes.Length>0)
        {
            var historyMenu=new BranchItem(Ui.History,Mark.Branch);
            sessions.DropDownItems.Add(historyMenu);
            AddRows(historyMenu,notes.OrderByDescending(n=>n.At).Take(32).Select(n=>new DigestRow(n,1)),true);
        }
        var latest = known.Values.Where(s => s.Agent == Agent.Codex).MaxBy(s => s.At);
        if (latest != null && Label(latest) is { } currentLabel)
        {
            var latestCard = Story.AgentCard(Agent.Codex, latest, currentLabel);
            if (latestCard.Link)
            {
                var open = new BranchItem(Ui.OpenCodex,Mark.Link,latestCard.First);
                open.Click += (_, _) =>
                {
                    if (locked || discreet.Checked || !known.ContainsKey(latest.FileName)) return;
                    if (!TryOpen(latest, latestCard))
                    {
                        ShowAgent(latest);
                        Unavailable();
                    }
                };
                sessions.DropDownItems.Add(open);
            }
        }
        ToolStripMenuItem page = sessions;
        int n = 0;
        foreach (var signal in known.Values.OrderByDescending(s => s.At))
        {
            n++;
            string state = signal.State switch
            {
                Activity.Approved or Activity.Declined => Ui.Summary(Note.From(signal)),
                Activity.Waiting => Ui.Permission, Activity.Failed => "Error",
                Activity.Interrupted => Ui.Interrupted, Activity.Started => Ui.Started, _ => Ui.Responded
            };
            var label = Label(signal);
            string title = discreet.Checked ? Ui.Pick($"Thread {n}",$"Sesión {n}") : Story.Name(signal,label);
            if (!discreet.Checked && (label?.Group ?? signal.Group) is string group) title = group + " / " + title;
            if (page.DropDownItems.Count >= 7)
            {
                var more = new BranchItem(Ui.More,Mark.Branch);
                page.DropDownItems.Add(more);
                page = more;
            }
            var detail = $"{signal.Agent} · {state} · {signal.At.ToLocalTime():HH:mm}";
            var item = new BranchItem(title, signal.Agent == Agent.Codex ? Mark.Codex : Mark.Claude,detail,badge:overlay.Badge);
            item.Click += (_, _) =>
            {
                ShowAgent(signal);
                Acknowledge(Note.From(signal));
            };
            page.DropDownItems.Add(item);
        }
        BranchItem.LayoutBranch(sessions,menuZoom,Area,328);
    }

    internal void ReadAgents(bool initial, bool defer = false)
    {
        var now = DateTimeOffset.UtcNow;
        var current = SessionInbox.Recent(agentFolder,now);
        notes = discreet.Checked || locked ? [] : NoteStore.Read(history,now,prune:true);
        bool added=false;
        foreach (var key in known.Keys.Where(k => !current.Any(s => s.FileName == k)).ToArray())
        {
            if (known[key].Agent == Agent.Codex && known[key].Session is Guid id) { labels.Remove(id); plan.Remove(id); }
            known.Remove(key);
            pending.Remove(key);
        }
        foreach (var signal in current)
        {
            var key = signal.FileName;
            if (known.TryGetValue(key,out var last) && last.At >= signal.At) continue;
            if(!initial && AllowShift && last!=null && last.State is not (Activity.Started or Activity.Approved or Activity.Declined)
                && ledger.Unread(Note.From(last)))
                bin.Add(SourceOf(last.Agent),Filed.Replaced,now);
            known[key] = signal;
            pending.Remove(key);
            if (displayed?.FileName == key && scene == Scene.AgentEvent) Rest();
            if (!initial && automatic.Checked && !hide.Checked && signal.State != Activity.Started && ledger.Unread(Note.From(signal)))
            {
                pending[key] = signal;
                added=true;
            }
        }
        ProjectDecisions();
        if (added && !locked && !batch.Enabled) batch.Start();
        if (pending.Values.Any(s=>s.State==Activity.Waiting) && timer.Enabled &&
            scene==Scene.AgentEvent && !PermissionShowing) Rest();
        if (added || isDigest) RefreshDigest();
        if(displayed is {State:Activity.Waiting} old && !isDigest && !known.ContainsKey(old.FileName))Rest();
        if (pending.Values.Any(s=>s.State is Activity.Waiting or Activity.Failed)) batch.Stop();
        sessions.Text = Ui.Pick($"Conversations · {known.Count}",$"Conversaciones · {known.Count}");
        UpdateBadge();
        if (!defer) refreshNeeds?.Invoke();
        if (automatic.Checked || defer) RequestMetadata(current,force:defer || added);
        if (!initial && !defer) NextNotice();
    }

    void NextNotice()
    {
        titleGrace.Stop();
        if (locked || hide.Checked || !automatic.Checked || menu.Visible || choosingRuns || shiftOpen ||
            (timer.Enabled && scene is Scene.Report or Scene.AgentEvent or Scene.Verified or Scene.GoodNews or Scene.Tour or Scene.Switch)) return;
        if (WaitForReturn() || WaitForReadState() || TryReturn() || TryBatch()) return;
        foreach (var signal in pending.Values.OrderByDescending(s => s.State == Activity.Waiting)
            .ThenBy(s => s.At).ToArray())
        {
            // Give a cold metadata lookup a brief chance to finish before showing a raw ID.
            // Permission requests and manual actions remain immediate.
            double age = (DateTimeOffset.UtcNow - signal.At).TotalMilliseconds;
            if (signal.Agent == Agent.Codex && signal.State == Activity.Finished &&
                signal.Session.HasValue && !discreet.Checked && Label(signal) == null && age is >= 0 and < 900)
            {
                RequestMetadata([signal],false);
                titleGrace.Interval = (int)Math.Ceiling(900 - age);
                titleGrace.Start();
                return;
            }
            pending.Remove(signal.FileName);
            if (DateTimeOffset.UtcNow - signal.At > TimeSpan.FromMinutes(10)) continue;
            Delivered(signal);
            ShowAgent(signal);
            return;
        }
        if (ReportWaiting) ShowReport();
        else if (FollowWaiting) OfferFollow();
        else OfferDesk();
    }

    void ShowAgent(AgentSignal signal)
    {
        if (locked) return;
        returnVisible=false;
        isDigest=false;
        displayedRows=[];
        displayed = signal;
        displayedAgent = signal.Agent;
        card = Individual(signal);
        Play(Scene.AgentEvent);
        RequestMetadata([signal],false);
    }

    void OpenDisplayed()
    {
        if (locked || hide.Checked || discreet.Checked || displayed == null || !card.Link ||
            scene != Scene.AgentEvent || frame.Alpha != 1) return;
        if (!TryOpen(displayed, card)) { Unavailable(); return; }
        Rest();
        NextNotice();
    }

    bool TryOpen(AgentSignal signal, Card source)
    {
        if (locked || Story.OpenTarget(signal, source, discreet.Checked) is not string link) return false;
        try
        {
            // Generated exclusively from a validated UUID. Only an explicit user click reaches here.
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
            Acknowledge(Note.From(signal));
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        { return false; }
    }

    void Unavailable()
    {
        card = card with { Last = Ui.CannotOpen, Link = false };
        Refresh();
    }
}
