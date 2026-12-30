using System.Diagnostics;
using Microsoft.Win32;
using Trasto.Local;
using Activity = Trasto.Local.Activity;

namespace Trasto.Pet;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--check-reads",var output])
        {
            Proof.CheckReads(output).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--reactions",var outputDir])
        {
            ReactionReel.Render(outputDir);
            return;
        }
        if (args is ["--icon", var target])
        {
            Proof.WriteIcon(target);
            return;
        }
        if (args is ["--verify" or "--verify-es" or "--reel" or "--menu-reel", var directory])
        {
            Ui.Spanish=args[0]=="--verify-es";
            Proof.Run(directory, args[0] == "--reel", args[0] == "--menu-reel");
            return;
        }
        if (args.Length != 0) return;
        ApplicationConfiguration.Initialize();
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Trasto.Felt.2026", out bool first);
        if (!first) { wake.Set(); return; }
        var place=PetPlace.Read(Path.Combine(AppContext.BaseDirectory,"posicion.local.json"));
        Ui.Spanish=place.Spanish;
        using var pet = new Companion(wake,place);
        Application.Run(pet);
    }
}

internal sealed partial class Companion : ApplicationContext
{
    readonly Overlay overlay = new();
    readonly NotifyIcon tray;
    readonly Icon icon;
    readonly ContextMenuStrip menu = new() { AutoSize = false, ShowImageMargin = false, ShowCheckMargin = false,
        AutoClose = true, Renderer = new PaperRenderer(), BackColor = MenuSkin.Paper, Padding = new Padding(1) };
    readonly PetItem settings = new(PetRow.Options, Ui.Settings);
    Pin wakingPin;
    readonly System.Windows.Forms.Timer timer = new();
    readonly Stopwatch clock = new();
    readonly RegisteredWaitHandle? replay;
    readonly bool offscreen;
    readonly ToolStripMenuItem hide;
    readonly ToolStripMenuItem reduced;
    readonly SynchronizationContext ui;
    readonly ToolStripMenuItem reportItem;
    readonly Briefing briefing;
    readonly Inbox? inbox;
    readonly string agentFolder = Path.Combine(AppContext.BaseDirectory, "Agentes");
    readonly FileSystemWatcher? agentWatcher;
    readonly System.Windows.Forms.Timer settling = new() { Interval = 180 };
    readonly BranchItem automatic = new(Ui.Alerts,Mark.Toggle) { Checked = true };
    readonly string placeFile = Path.Combine(AppContext.BaseDirectory,"posicion.local.json");
    PetPlace place;
    float menuZoom;
    readonly BranchItem corners = new(Ui.ResetPosition,Mark.Branch);
    Rectangle Area => (place.Centre is Point point ? Screen.FromPoint(point) : Screen.PrimaryScreen!).WorkingArea;
    bool autoPin = true;
    Agent? displayedAgent;
    LocalRun? showing;
    bool locked, closed;
    float factor = 1;
    Pin pin = Pin.None;
    Scene scene;
    Card card;
    Frame frame = Story.Sleep;

    internal Companion(EventWaitHandle wake,PetPlace initial,string? isolatedDirectory=null,Func<uint?>? isolatedIdle=null)
    {
        offscreen=isolatedDirectory!=null;
        idleTime=offscreen ? isolatedIdle??(()=>0u) : WindowsIdle;
        var root=isolatedDirectory??AppContext.BaseDirectory;
        ledger=new(Path.Combine(root,"guardia.local.json"),DateTimeOffset.UtcNow);
        if(offscreen)
        {
            agentFolder=Path.Combine(root,"Agentes");
            history=Path.Combine(root,"Historial");
            desk=new(Path.Combine(root,"Recibos"));
            desk.Ensure();
            probeEnabled=false;
        }
        ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? (Icon)SystemIcons.Application.Clone();
        tray = new NotifyIcon { Text = Ui.TrayHint, Icon = icon, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => Play(Scene.Hello);
        menu.Items.Add(Localize(new PetItem(PetRow.Greeting, Ui.Greeting, () => Post(StartSample)),()=>Ui.Greeting));
        place = initial;
        factor = place.Scale;
        autoPin = place.PinIndex == 0;
        pin = place.Badge;
        automatic.Checked = place.Alerts;
        overlay.Fixed = place.Fixed;
        overlay.SetAbove(place.AlwaysAbove);
        overlay.PetRequested += () => Post(ShowPetMenu);
        overlay.Moved += MovePet;
        overlay.Deactivated += () =>
        {
            if (menu.Visible) Post(() => { if (menu.Visible) menu.Close(ToolStripDropDownCloseReason.AppFocusChange); });
        };
        var directory = Path.Combine(root, "Partes");
        briefing = new Briefing(directory);
        reportItem = new PetItem(PetRow.Report,Ui.Report);
        reportItem.Click += (_, _) =>
        {
            if (inbox == null || briefing.Current.Status == ReportStatus.WatchFailed) ShowReport();
            else { manual = true; inbox.Check(); }
        };
        SetupSessions();
        SetupDesk();
        menu.Items.Insert(4, reportItem);
        automatic.Click += (_, _) =>
        {
            ClearGroup();
            place=place with { Alerts=automatic.Checked };
            SavePlace();
            if (!automatic.Checked) { watchFrom=null; StopBox(); }
            decisionGeneration++;
            ScheduleDecision();
            if (!automatic.Checked && scene is Scene.AgentEvent or Scene.Verified or Scene.Report or Scene.Sniff or Scene.Dig or Scene.Pounce or Scene.Nudge) Rest();
        };
        var above = Localize(new BranchItem(Ui.OnTop,Mark.Toggle) { Checked = place.AlwaysAbove },()=>Ui.OnTop);
        above.Click += (_,_) =>
        {
            place = place with { AlwaysAbove = above.Checked };
            overlay.SetAbove(above.Checked);
            SavePlace();
        };
        var freeze = Localize(new BranchItem(Ui.LockPosition,Mark.Toggle) { Checked = place.Fixed },()=>Ui.LockPosition);
        freeze.Click += (_,_) =>
        {
            place = place with { Fixed = freeze.Checked };
            overlay.Fixed = freeze.Checked;
            SavePlace();
        };
        settings.DropDownItems.Add(above);
        settings.DropDownItems.Add(freeze);
        settings.DropDownItems.Add(automatic);
        SetupCodex();
        SetupDecisions();
        menu.Opening += (_, e) =>
        {
            if (locked) { e.Cancel = true; return; }
            ReadAgents(false, defer: true);
            ReadDesk();
            SizeMenu();
        };
        menu.Closed += (_, _) => Post(() =>
        {
            if (menu.Visible) return;
            if (scene == Scene.Wake) Rest();
            NextNotice();
        });
        menu.Items.Add(Localize(new PetItem(PetRow.Bin, SmartBin.Title, () => Post(()=>{if(AllowShift)ShowShift(ShiftPage.Bin);else Play(Scene.Hello);})),()=>SmartBin.Title));
        menu.Items.Add(settings);
        menu.Items.Add(Localize(new PetItem(PetRow.Sleep, Ui.Rest, () => { ClearGroup(); Play(Scene.Nap); }),()=>Ui.Rest));
        Choices(()=>Ui.Language,()=>["English","Español"],initial.Spanish?1:0,i=>SetLanguage(i==1));
        Choices(()=>Ui.Size, ()=>[Ui.Small, "Normal", Ui.Large], place.SizeIndex,
            i => { place=place with { SizeIndex=i }; factor=place.Scale; SavePlace(); Refresh(); });
        settings.DropDownItems.Add(corners);
        corners.DropDownItems.Add(Localize(new BranchItem(Ui.Right,click: () => Dock(false)),()=>Ui.Right));
        corners.DropDownItems.Add(Localize(new BranchItem(Ui.Left,click: () => Dock(true)),()=>Ui.Left));
        Choices(()=>Ui.Accessory, ()=>[Ui.ByAgent, Ui.NoBadge, Painter.PersonalPins ? Ui.ClaudeBadge : Ui.OrangeBadge,
            Painter.PersonalPins ? Ui.GptBadge : Ui.BlueBadge], place.PinIndex,
            i => { place=place with { PinIndex=i }; autoPin=i==0; pin=place.Badge; SavePlace(); Play(Scene.Hello); });
        reduced = new BranchItem(Ui.Reduce,Mark.Toggle) {
            Checked = place.ReducedMotion ?? !SystemInformation.IsMenuAnimationEnabled };
        reduced.Click += (_, _) =>
        {
            place=place with { ReducedMotion=reduced.Checked };
            SavePlace();
            Play(Scene.Nap);
        };
        settings.DropDownItems.Add(reduced);
        settings.DropDownItems.Add(Localize(new BranchItem(Ui.NightDemo,click: () => Play(Scene.Night)),()=>Ui.NightDemo));
        settings.DropDownItems.Add(Localize(new BranchItem(Ui.PriceDemo,click: () => Play(Scene.Pounce,Story.Caption(Scene.Coffee))),()=>Ui.PriceDemo));
        hide = new BranchItem(Ui.Hide) { CheckOnClick = true };
        hide.Click += (_, _) =>
        {
            hide.Text = hide.Checked ? Ui.Show : Ui.Hide;
            if (hide.Checked) { StopBox(); ResetLookup(); }
            manual = false;
            Rest();
            if (!hide.Checked) { inbox?.Check(); ReadAgents(false); }
        };
        settings.DropDownItems.Add(Localize(new BranchItem(Ui.Pick("Offers & reminders","Ofertas y avisos"),
            click:()=>Post(()=>ShowReceipt(lastQuote?.Details==true?lastQuote:null))),()=>Ui.Pick("Offers & reminders","Ofertas y avisos")));
        settings.DropDownItems.Add(hide);
        settings.DropDownItems.Add(Localize(new BranchItem(Ui.Exit,Mark.Exit,click:ExitThread),()=>Ui.Exit));
        SizeMenu();
        timer.Tick += (_, _) => Advance();
        // In-process integration tests have private mailbox files, no tray, no
        // overlay presentation, network, OS subscriptions or Codex lookups.
        if(offscreen)return;
        SystemEvents.DisplaySettingsChanged += LayoutChanged;
        SystemEvents.SessionSwitch += SessionChanged;
        replay = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => Post(() => Play(Scene.Hello)),
            null, Timeout.Infinite, false);
        tray.Visible = true;
        settling.Tick += (_, _) => { settling.Stop(); ReadAgents(false); };
        try
        {
            agentWatcher = AgentSignal.Watch(agentFolder,
                () => Post(() => { settling.Stop(); settling.Start(); }), () => Post(AgentWatchError));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or NotSupportedException) { AgentWatchError(); }
        ReadAgents(true);
        StartDesk();
        StartLens();
        ResumeGuard();
        try { inbox = new Inbox(directory, reading => Post(() => Receive(reading))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or NotSupportedException)
        {
            Receive(new(ReportStatus.WatchFailed));
        }
    }

    // Never wake a sleeping pet for cleanup. A queued nudge can interrupt the
    // short silent gesture. No animation if the confirmation is unavailable.
    void EndBubble(bool confirmed)
    {
        if (!confirmed || frame.Alpha<=0 || closed || locked || hide.Checked || discreet.Checked ||
            !automatic.Checked || reduced.Checked || menu.Visible || choosingRuns || !NoNoticeWaiting)
            Rest();
        else Play(Scene.Tidy,default(Card));
    }

    void SavePlace()
    {
        tray.Text = place.Save(placeFile) ? Ui.TrayHint :
            Ui.SaveFailed;
    }

    void MovePet(Point centre,bool final)
    {
        if (closed || locked || hide.Checked || place.Fixed) return;
        if (menu.Visible) menu.Close();
        place = place with { X = centre.X, Y = centre.Y };
        Refresh();
        if (!final) return;
        place = place with { X = overlay.Centre.X, Y = overlay.Centre.Y };
        SavePlace();
    }

    void Dock(bool left)
    {
        place = place with { X = null, Y = null, Left = left };
        SavePlace();
        Refresh();
    }

    void SizeMenu()
    {
        var area = Area;
        float zoom = Math.Min(Math.Clamp(GetDpiForSystem()/96f,.8f,3f),
            Math.Min((area.Height-8)/(MenuSkin.SizeFor(1).Height+5f),(area.Width-8)/256f));
        menuZoom = zoom;
        BranchItem.LayoutBranch(settings,zoom,area,265);
        menu.SuspendLayout();
        foreach (PetItem row in menu.Items) row.ResizeFor(zoom);
        menu.Size = MenuSkin.SizeFor(zoom) + menu.Padding.Size;
        menu.ResumeLayout(true);
    }

    void ShowPetMenu()
    {
        if (locked || hide.Checked || closed || menu.Visible) return;
        wakingPin = autoPin && displayedAgent.HasValue && frame != Story.Sleep
            ? Story.AgentPin(displayedAgent.Value) : pin;
        if(returnVisible && scene==Scene.AgentEvent && frame!=Story.Sleep && AllowShift)
        { ShowShift(ShiftPage.Return);return; }
        bool openBrief = isDigest && scene==Scene.AgentEvent && frame!=Story.Sleep;
        bool openDesk = (scene==Scene.Sample && card.Link || showingFollow!=null || scene==Scene.Verified && currentDesk!=null) && frame!=Story.Sleep;
        Play(Scene.Wake);
        SizeMenu();
        var location = PetPlace.MenuAt(overlay.Centre,Area,overlay.Scale,menu.Size);
        menu.Show(location,ToolStripDropDownDirection.BelowRight);
        if (!menu.Visible) Rest();
        else if (openBrief) guard.ShowDropDown();
        else if (openDesk) secondLook.ShowDropDown();
    }

    void AgentWatchError()
    {
        automatic.Enabled = automatic.Checked = false;
        automatic.Text = Ui.AlertFailure;
        pending.Clear();
    }

    void Choices(Func<string> label, Func<string[]> labels, int selected, Action<int> choose)
    {
        var group = Localize(new BranchItem(label(),Mark.Branch),label);
        settings.DropDownItems.Add(group);
        foreach (var option in labels())
        {
            int index = group.DropDownItems.Count;
            var choice = new BranchItem(option,Mark.Choice) { Checked = selected == index };
            group.DropDownItems.Add(Localize(choice,()=>labels()[index]));
            choice.Click += (_, _) =>
            {
                foreach (ToolStripMenuItem item in group.DropDownItems) item.Checked = item == choice;
                choose(index);
            };
        }
    }

    void Post(Action work) => ui.Post(_ => { if (!closed) work(); }, null);
    void LayoutChanged(object? sender, EventArgs e) => Post(Refresh);
    void SessionChanged(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
            Post(() =>
            {
                locked = e.Reason == SessionSwitchReason.SessionLock;
                manual = false;
                Rest();
                if (locked)
                {
                    receiptWindow?.Close();
                    lastQuote=null;
                    bin.Clear();
                    expectBox=expectLocal=false;
                    shownFailures=[];
                    lastReturn=null;
                    awaySince=DateTimeOffset.UtcNow;
                    RequeueMissed();
                    returnCheck.Stop();
                    waitingForReturn=false;
                    menu.Close();
                    batch.Stop();
                    ResetLookup();
                    notes=[];
                }
                else
                {
                    inbox?.Check();
                    follow?.Recheck();
                    ReadAgents(false,defer:true);
                    ReadDesk();
                    returned=automatic.Checked && !hide.Checked && !NoNoticeWaiting;
                    NextNotice();
                }
            });
    }

    bool manual;

    void Receive(Reading reading)
    {
        if (reading.Status == ReportStatus.WatchFailed) manual = false;
        briefing.Update(reading);
        EvidenceChanged();
        var current = briefing.Current;
        RefreshReportLabel();
        if (scene == Scene.Report && showing != current.Run) Rest();
        bool requested = manual;
        manual = false;
        if (locked || (hide.Checked && !requested)) return;
        if (requested) ShowReport();
        else NextNotice();
    }

    void ShowReport()
    {
        if (locked) return;
        showing = briefing.Current.Run;
        Play(Scene.Report);
        if (showing != null) briefing.Acknowledge(showing);
        if (!briefing.Saved) RefreshReportLabel();
    }

    void Rest()
    {
        currentDesk=null;
        showingFollow=null;
        returnVisible=false;
        card=default;
        timer.Stop();
        displayedRows=[];
        isDigest=false;
        displayed=null;
        displayedAgent=null;
        clock.Reset();
        frame = Story.Sleep;
        Refresh();
    }

    void Play(Scene next,Card? custom=null)
    {
        if (locked) return;
        hide.Checked = false;
        hide.Text = Ui.Hide;
        scene = next;
        showingFollow=null;
        if (next != Scene.Verified) currentDesk=null;
        if (scene != Scene.AgentEvent)
        {
            returnVisible=false;
            isDigest=false;
            displayedRows=[];
            displayed = null;
            displayedAgent = null;
            card = custom ?? (scene == Scene.Report ? Story.LocalCard(briefing.Current) : Story.Caption(scene));
        }
        clock.Restart();
        Advance();
    }

    void Advance()
    {
        timer.Stop();
        int elapsed=(int)Math.Min(int.MaxValue,clock.ElapsedMilliseconds);
        if (scene is Scene.Intro or Scene.Sample) (frame,card)=FirstLook.At(scene,elapsed,reduced.Checked);
        else if (scene is Scene.Tour or Scene.Switch) (frame,card)=DeskTour.At(elapsed,reduced.Checked,scene==Scene.Switch);
        else frame = PermissionShowing ? Story.PermissionFrame(elapsed,reduced.Checked)
            : Story.At(scene,elapsed,reduced.Checked);
        Refresh();
        if (frame.Delay == 0)
        {
            clock.Stop();
            if (showingFollow!=null) {card=default;showingFollow=null;}
            if (scene != Scene.Wake) NextNotice();
            return;
        }
        timer.Interval = frame.Delay;
        timer.Start();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForSystem();

    void Refresh()
    {
        if(offscreen)return;
        if (locked || hide.Checked) { overlay.Hide(); return; }
        var area = Area;
        float scale = Math.Clamp(factor * GetDpiForSystem() / 96f,
            .5f, Math.Max(.5f, Math.Min(2.5f, Math.Min(area.Width / 330f, area.Height / 420f))));
        var accessory = autoPin && displayedAgent.HasValue && frame != Story.Sleep
            ? Story.AgentPin(displayedAgent.Value) : pin;
        if (scene == Scene.Wake && frame != Story.Sleep) accessory = wakingPin;
        bool badge=permissionBadge && AllowLookup && automatic.Checked;
        overlay.Render(frame with {PermissionBadge=badge}, card, accessory, scale, area, place, (scene is Scene.AgentEvent or Scene.Intro or Scene.Sample || IsOffer(scene)) && !discreet.Checked);
        if(probeEnabled)ObservePermission(badge);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !closed)
        {
            closed = true;
            localRun?.Cancel();
            StopBox();
            bin.Clear();
            reminderTimer.Dispose();
            receiptWindow?.Close();
            lensStop.Cancel();
            lensStop.Dispose();
            queries.Cancel();
            queries.Dispose();
            lookupTimer.Dispose();
            decisionTimer.Dispose();
            agentWatcher?.Dispose();
            settling.Dispose();
            titleGrace.Dispose();
            deskWatcher?.Dispose();
            deskSettle.Dispose();
            batch.Dispose();
            returnCheck.Dispose();
            departureCheck.Dispose();
            follow?.Dispose();
            inbox?.Dispose();
            SystemEvents.DisplaySettingsChanged -= LayoutChanged;
            SystemEvents.SessionSwitch -= SessionChanged;
            replay?.Unregister(null);
            timer.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            overlay.Dispose();
        }
        base.Dispose(disposing);
    }
}
