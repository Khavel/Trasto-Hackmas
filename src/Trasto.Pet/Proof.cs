using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text.Json;
using Trasto.Local;

namespace Trasto.Pet;

// Exercise exactly the same artwork and clock without creating a window, tray icon or message loop.
internal static class Proof
{
    // Package a frame already used by the desktop as a multi-size application icon.
    // This is a build step. It never registers an icon, shortcut or startup entry.
    internal static void WriteIcon(string target)
    {
        using var painter=new Painter(2);
        using var surface=new Bitmap(painter.Size.Width,painter.Size.Height,PixelFormat.Format32bppPArgb);
        using (var g=Graphics.FromImage(surface))
            painter.PaintPet(g,new Frame(3,0,0,0,0,0,0),Pin.None);
        int[] sizes=[16,24,32,48,64,128,256];
        var images=new List<byte[]>();
        foreach (int side in sizes)
        {
            using var image=new Bitmap(side,side,PixelFormat.Format32bppArgb);
            using (var g=Graphics.FromImage(image))
            {
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(surface,new Rectangle(0,0,side,side),new Rectangle(122,262,318,318),GraphicsUnit.Pixel);
            }
            using var data=new MemoryStream();
            image.Save(data,ImageFormat.Png);
            images.Add(data.ToArray());
        }
        using var file=new BinaryWriter(new FileStream(target,FileMode.CreateNew,FileAccess.Write));
        file.Write((ushort)0);
        file.Write((ushort)1);
        file.Write((ushort)sizes.Length);
        int offset=6+sizes.Length*16;
        for (int i=0;i<sizes.Length;i++)
        {
            file.Write((byte)(sizes[i]%256));
            file.Write((byte)(sizes[i]%256));
            file.Write((ushort)0);
            file.Write((ushort)1);
            file.Write((ushort)32);
            file.Write(images[i].Length);
            file.Write(offset);
            offset+=images[i].Length;
        }
        foreach (var image in images) file.Write(image);
    }

    // Dry run only. Never call Mark, Announced or prune. No IDs or text in the report.
    internal static async Task CheckReads(string directory)
    {
        Directory.CreateDirectory(directory);
        string destination=Path.Combine(directory,"lecturas.json");
        var root=AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(root,"discreto.local")) || File.Exists(Path.Combine(root,"solo-manual.local")))
        {
            await File.WriteAllTextAsync(destination,"""{"disabled":true}""");
            return;
        }
        var now=DateTimeOffset.UtcNow;
        var ledger=new ReadLedger(Path.Combine(root,"guardia.local.json"),now,initialize:false);
        var current=SessionInbox.Recent(Path.Combine(root,"Agentes"),now);
        var signals=current.Where(ReceiptPlan.Eligible).ToArray();
        var plan=new ReceiptPlan();
        foreach (var s in signals) plan.Enqueue(s,now,true,false);
        var jobs=plan.Start(now);
        var clock=Stopwatch.StartNew();
        var results=await CodexLookup.Read(jobs.Select(j=>j.Signal.Session!.Value),CancellationToken.None);
        clock.Stop();
        var end=DateTimeOffset.UtcNow;
        var fresh=SessionInbox.Recent(Path.Combine(root,"Agentes"),end).ToDictionary(s=>s.FileName);
        int pending=0, wouldDismiss=0, unconfirmed=0;
        foreach (var job in jobs)
        {
            var s=job.Signal;
            if (!ledger.Unread(Note.From(s))) continue;
            pending++;
            if (plan.Complete(job,results.GetValueOrDefault(s.Session!.Value),fresh.GetValueOrDefault(s.FileName),end))
                wouldDismiss++;
            else if (plan.Unconfirmed(Note.From(s))) unconfirmed++;
        }
        int read=results.Values.Count(r=>r.Flag==ReadFlag.Read);
        int unread=results.Values.Count(r=>r.Flag==ReadFlag.Unread);
        await File.WriteAllTextAsync(destination,JsonSerializer.Serialize(new {
            requested=jobs.Length,read,unread,unknown=jobs.Length-read-unread,
            pending,wouldDismiss,keep=pending-wouldDismiss,unconfirmed,elapsedMs=clock.ElapsedMilliseconds
        }));
    }

    internal static void Run(string directory, bool reelRequested, bool menuReel)
    {
        Directory.CreateDirectory(directory);
        using var painter = new Painter(2f);
        using var picture = new Bitmap(painter.Size.Width, painter.Size.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(picture);
        VerifyPet(painter, directory);
        int placements = CheckPlacement(directory);
        DrawBranches(painter,directory);
        if (menuReel) MenuMovie(painter,directory);
        using (var rest = new Bitmap(740,284))
        using (var pair = Graphics.FromImage(rest))
        {
            pair.Clear(Color.FromArgb(21,46,57));
            for (int i=0;i<2;i++)
            {
                painter.Paint(graphics,new(i,0,0,0,0,0,0),default,Pin.Spiral);
                pair.DrawImage(picture, new Rectangle(i*370,0,370,284),
                    new Rectangle(115,308,370,284), GraphicsUnit.Pixel);
            }
            rest.Save(Path.Combine(directory,"descanso.png"),ImageFormat.Png);
        }
        using (var sheet = new Bitmap(1200,240))
        using (var grid = Graphics.FromImage(sheet))
        using (var small = new Painter(1.25f))
        using (var cell = new Bitmap(375,370))
        using (var cg = Graphics.FromImage(cell))
        {
            grid.Clear(Color.FromArgb(21,46,57));
            int[] stamps=[0,390,875,1060];
            for(int i=0;i<stamps.Length;i++)
            {
                var f=Story.At(Scene.Tidy,stamps[i],false);
                if (f.Alpha!=0) throw new InvalidDataException();
                small.Paint(cg,f,default,Pin.None);
                grid.DrawImage(cell,new Rectangle(i*300,0,300,240),new Rectangle(38,130,300,240),GraphicsUnit.Pixel);
            }
            sheet.Save(Path.Combine(directory,"alcubo.png"),ImageFormat.Png);
        }
        using (var sheet = new Bitmap(900,600))
        using (var grid = Graphics.FromImage(sheet))
        using (var small = new Painter(1f))
        using (var cell = new Bitmap(300,296))
        using (var cg = Graphics.FromImage(cell))
        {
            for (int i=0;i<9;i++)
            {
                var x = i%3*300;
                var y = i/3*200;
                using var bg = new SolidBrush(i%2==0? Color.FromArgb(21,46,57): Color.FromArgb(246,236,215));
                grid.FillRectangle(bg,x,y,300,200);
                small.Paint(cg,new(i,0,0,0,0,0,0),default, i % 2 == 0 ? Pin.Spiral : Pin.Star);
                grid.DrawImage(cell, new Rectangle(x,y,300,200),new Rectangle(0,96,300,200),GraphicsUnit.Pixel);
            }
            sheet.Save(Path.Combine(directory,"poses.png"),ImageFormat.Png);
        }
        // Off-screen verification uses synthetic material only, even next to an active inbox.
        var stamp=new DateTimeOffset(2026,12,27,8,0,0,TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026,12,27)));
        var totals=new { language = Ui.Pick("en","es"), synthetic = true, frames=DeskTour.Cues.Length, personalPins=Painter.PersonalPins };
        VerifyTour(directory);
        VerifyFollow(directory);
        VerifyGuard(painter,directory);
        int checkedLinks = 0;
        foreach (var provider in Enum.GetValues<Agent>())
        {
            // No actual session names or replies in the generated images.
            var signal = new AgentSignal(provider,Trasto.Local.Activity.Finished,stamp,Guid.NewGuid(),Ui.ReviewMenu,"Trasto");
            var label = provider==Agent.Codex ? new SessionLabel(Ui.ReviewMenu,"Trasto") : null;
            var normalCard = Story.AgentCard(provider, signal, label);
            var privateCard = Story.AgentCard(provider, signal, label, true);
            var targetLink = Story.OpenTarget(signal, normalCard, false);
            if (Story.OpenTarget(signal, normalCard, true) != null ||
                Story.OpenTarget(signal, privateCard, false) != null) throw new InvalidDataException();
            if (label != null)
            {
                if (targetLink != $"codex://threads/{signal.Session:D}") throw new InvalidDataException();
                checkedLinks++;
            }
            else if (targetLink != null) throw new InvalidDataException();
            painter.Paint(graphics, Story.At(Scene.AgentEvent, 1200, false),
                normalCard, Story.AgentPin(provider));
            picture.Save(Path.Combine(directory, provider + ".png"), ImageFormat.Png);
            if(provider==Agent.Codex)
            {
                var question=Story.AgentCard(provider,signal with {State=Trasto.Local.Activity.Waiting},
                    new SessionLabel("Trasto · Night watch","Trasto"));
                painter.Paint(graphics,Story.PermissionFrame(215,false) with {PermissionBadge=true},question,Pin.Spiral);
                picture.Save(Path.Combine(directory,"permission.png"),ImageFormat.Png);
                painter.Paint(graphics,Story.Sleep with {PermissionBadge=true},default,Pin.None);
                picture.Save(Path.Combine(directory,"permission-idle.png"),ImageFormat.Png);
            }
            painter.Paint(graphics, Story.At(Scene.AgentEvent, 1200, false),
                privateCard, Story.AgentPin(provider));
            picture.Save(Path.Combine(directory,provider+"-discreto.png"),ImageFormat.Png);
        }
        painter.Paint(graphics, Story.At(Scene.Report, 1200, false),new Card(Ui.Sample,Ui.SampleFails,Ui.SamplePass),Pin.None);
        picture.Save(Path.Combine(directory, "parte.png"), ImageFormat.Png);
        foreach(var q in new[]{
            new Trasto.Lens.Quote(0,1199,3,false,"solo","www.spotify.com","es/premium/","/terms","trial"),
            new Trasto.Lens.Quote(0,0,0,false,"note","www.notion.com","pricing",null,"annual"),
            new Trasto.Lens.Quote(0,0,0,false,"note","example.org","plans","/terms","cancel")})
        {
            painter.Paint(graphics,Story.At(Offers.Animation(q),1650,false),Offers.Caption(q),Pin.None);
            picture.Save(Path.Combine(directory,"offer-"+q.Topic+".png"),ImageFormat.Png);
        }
        var hello = Story.Caption(Scene.Hello);
        var night = Story.Caption(Scene.Night);
        var coffee = Story.Caption(Scene.Coffee);
        if (!coffee.First.Contains(Ui.Money(2000)) || !night.First.Contains("38")) throw new InvalidDataException();
        foreach (var scene in Enum.GetValues<Scene>())
        foreach (bool reduced in new[] { true, false })
        {
            int ms = 0;
            while (true)
            {
                Frame f = Story.At(scene, ms, reduced);
                if (f.Delay == 0)
                {
                    if (scene == Scene.Wake ? f.Pose != 2 : f != Story.Sleep) throw new InvalidDataException();
                    break;
                }
                if (f.Delay < 0 || ms > (scene == Scene.Tour ? 32000 : 12000)) throw new InvalidDataException();
                ms += f.Delay;
            }
        }
        foreach (var (card, name) in new[] { (night,"night"), (coffee,"coffee"), (hello,"hello") })
        {
            painter.Paint(graphics, Story.At(Scene.Hello, 6900, false), card, Pin.Spiral);
            picture.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        }
        if (reelRequested)
        using (var reel = File.Create(Path.Combine(directory,"intro.bgra")))
        {
            using var background = new Bitmap(640,640,PixelFormat.Format32bppPArgb);
            using var backdrop = Graphics.FromImage(background);
            using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,640,640),
                Color.FromArgb(21,46,57), Color.FromArgb(42,82,79), 55f);
            using var dots = new SolidBrush(Color.FromArgb(25,239,231,206));
            backdrop.FillRectangle(gradient,0,0,640,640);
            for (int x=16; x<640; x+=32)
                for (int y=16; y<640; y+=32) backdrop.FillEllipse(dots,x,y,3,3);
            using var canvas = new Bitmap(640,640,PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(canvas);
            var buffer = new byte[640*640*4];
            for (int index=0; index<360; index++)
            {
                painter.Paint(graphics, Story.At(Scene.Hello, index*1000/30, false), hello, Pin.None);
                g.DrawImageUnscaled(background,0,0);
                g.DrawImageUnscaled(picture,20,24);
                g.Flush();
                var locked = canvas.LockBits(new Rectangle(0,0,640,640),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                System.Runtime.InteropServices.Marshal.Copy(locked.Scan0, buffer, 0, buffer.Length);
                canvas.UnlockBits(locked);
                reel.Write(buffer);
            }
        }
        using var normal = new Painter(1);
        using var bitmap = new Bitmap(normal.Size.Width, normal.Size.Height, PixelFormat.Format32bppPArgb);
        using var target = Graphics.FromImage(bitmap);
        List<double> timings = [];
        int elapsed = 0;
        while (true)
        {
            var f = Story.At(Scene.Hello, elapsed, false);
            var start = Stopwatch.GetTimestamp();
            normal.Paint(target, f, hello, Pin.None);
            timings.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (f.Delay == 0) break;
            elapsed += f.Delay;
        }
        if (bitmap.GetPixel(0,0).A != 0 || bitmap.GetPixel(150,225).A == 0) throw new InvalidDataException();
        timings.Sort();
        using var process = Process.GetCurrentProcess();
        var idleStart = process.TotalProcessorTime;
        Thread.Sleep(3000);
        process.Refresh();
        double idleCpuMs = (process.TotalProcessorTime - idleStart).TotalMilliseconds;
        File.WriteAllText(Path.Combine(directory, "check.json"),JsonSerializer.Serialize(new
        {
            totals, placements, checkedLinks, draws = timings.Count, durationMs = elapsed, renderTotalMs = timings.Sum(),
            renderP95Ms = timings[(int)(timings.Count * .95)], finalDelay = Story.Sleep.Delay,
            idleCpuMs, privateBytes = process.PrivateMemorySize64,
            surfaceBytes = normal.Size.Width * normal.Size.Height * 4
        }));
    }

    static void VerifyTour(string directory)
    {
        using var painter=new Painter(1.25f);
        using var scene=new Bitmap(painter.Size.Width,painter.Size.Height,PixelFormat.Format32bppPArgb);
        using var graphics=Graphics.FromImage(scene);
        using var sheet=new Bitmap(scene.Width*3,scene.Height*3);
        using var g=Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(24,56,62));
        int[] times=[700,3520,5700,9400,13200,17400,20900,24800,28010];
        for (int i=0;i<times.Length;i++)
        {
            var (frame,words)=DeskTour.At(times[i],false);
            if (string.IsNullOrEmpty(words.Title) || frame.Delay <= 0 ||
                DeskTour.At(times[i],true).Card!=words) throw new InvalidDataException("Tour");
            painter.Paint(graphics,frame,words,Pin.None);
            g.DrawImageUnscaled(scene,i%3*scene.Width,i/3*scene.Height);
        }
        sheet.Save(Path.Combine(directory,"turno.png"),ImageFormat.Png);
        using var sample=new Bitmap(scene.Width*3,scene.Height);
        using var plate=Graphics.FromImage(sample);
        plate.Clear(Color.FromArgb(24,56,62));
        int[] checks=[1800,6800,10600];
        for (int i=0;i<checks.Length;i++)
        {
            var ( frame, words )=DeskTour.At(checks[i],false,true);
            if (string.IsNullOrEmpty(words.Title) || frame.Delay <= 0 ||
                DeskTour.At(checks[i],true,true).Card!=words) throw new InvalidDataException("Sample");
            painter.Paint(graphics,frame,words,Pin.None);
            plate.DrawImageUnscaled(scene,i*scene.Width,0);
        }
        sample.Save(Path.Combine(directory,"regresion.png"),ImageFormat.Png);
        if (!DeskTour.At(20900,true).Card.Last.Contains(Ui.Money(22500)) ||
            !DeskTour.At(24800,true).Card.Last.Contains(Ui.Money(6000)) ||
            DeskTour.At(30400,true).Frame!=Story.Sleep) throw new InvalidDataException("Amounts");
    }

    static void VerifyFollow(string directory)
    {
        // Use the live menu painter and decision types. This does not start a watcher.
        var now=DateTimeOffset.UtcNow;
        var pair=Trasto.Decisions.TrxExample.Compare(now);
        var first=new FollowReading(ReportStatus.Valid,new(pair.First,null,1,0,false),now.AddHours(21));
        var last=first with { Last=new(pair.Retry,pair,2,1,true) };
        var cleared=last with { Last=new(pair.Retry with { Passed=3 },null,3,0,false) };
        var newAlert=FollowText.Note(last,false);
        if (newAlert.First!=Ui.Different || !last.Waiting(now) || cleared.Waiting(now))
            throw new InvalidDataException("Watch");

        using var painter=new Painter(1.45f);
        using var sample=new Bitmap(painter.Size.Width*3,painter.Size.Height+367);
        using var board=Graphics.FromImage(sample);
        board.Clear(Color.FromArgb(21,51,57));
        using var scene=new Bitmap(painter.Size.Width,painter.Size.Height,PixelFormat.Format32bppPArgb);
        using var graphics=Graphics.FromImage(scene);
        var cards=new[]{FollowText.Note(first,false,true),newAlert,FollowText.Note(cleared,false)};
        for(int i=0;i<cards.Length;i++)
        {
            painter.Paint(graphics,Story.At(i==1?Scene.Verified:Scene.GoodNews,1380,false),cards[i],Pin.None);
            board.DrawImageUnscaled(scene,i*scene.Width,18);
        }
        void Row(int column,int top,string name,string detail,Mark mark,bool focus=false,bool check=false)
        {
            var state=board.Save();
            board.TranslateTransform(35+column*scene.Width,scene.Height+top);
            BranchItem.Draw(board,new(scene.Width-70,55),name,mark,detail,focus,false,
                mark!=Mark.Empty,null,check);
            board.Restore(state);
        }
        for(int i=0;i<3;i++)
        {
            Row(i,22,Ui.Tour,Ui.TourDetail,Mark.Action);
            Row(i,77,Ui.Puzzle,Ui.PuzzleDetail,Mark.Action);
            Row(i,132,Ui.Compare,Ui.CompareDetail,Mark.Action);
            if(i==0){ Row(i,187,FollowText.Choose,FollowText.Scope,Mark.Action,true); continue; }
            var item=i==1 ? last : cleared;
            Row(i,187,FollowText.Title(item,false),cards[i].First+" · "+FollowText.Hour(item.Last!.Run.Finished),
                Mark.Action,i==1,i==1);
            if (i==1) Row(i,242,FollowText.Reveal,FollowText.RevealScope,Mark.Action);
            Row(i,i==1?297:242,FollowText.Done,FollowText.StopDetail(item),Mark.Exit);
        }
        sample.Save(Path.Combine(directory,"ronda.png"),ImageFormat.Png);
    }

    static void VerifyGuard(Painter painter,string directory)
    {
        var now = new DateTimeOffset(2026,12,26,8,15,0,TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026,12,26)));
        var first=new Note(Agent.Codex,Guid.NewGuid(),now.AddMinutes(-38),Trasto.Local.Activity.Finished,Hint.Decision);
        var second=first with { Session=Guid.NewGuid(),Agent=Agent.Claude,At=now.AddMinutes(-15),Hint=Hint.Tests };
        var third=first with { Session=Guid.NewGuid(),At=now,Hint=Hint.Changes };
        var rows=Digest.Build([first,second,third,third with { At=now.AddMinutes(-26) }],[],now);
        if (rows.Length!=3 || rows[0].Last!=first || rows[1].Count!=2) throw new InvalidDataException("Night watch");
        using var sample=new Bitmap(1250,678);
        using var canvas=Graphics.FromImage(sample);
        canvas.Clear(Color.FromArgb(36,75,78));
        using var image=new Bitmap(painter.Size.Width,painter.Size.Height);
        using var pet=Graphics.FromImage(image);
        var selected=new AgentSignal(first.Agent,first.State,first.At,first.Session,Group:"Trasto");
        var label=new SessionLabel(Ui.PermissionDemo,"Trasto");
        var focus=GuardText.Focus(rows,selected,label,true,false);
        if(focus.Link || focus.First!=label.Title || !focus.Title.Contains(Ui.Pick("3 THREADS","3 HILOS"))) throw new InvalidDataException();
        painter.Paint(pet,Story.At(Scene.AgentEvent,1000,false),focus,Pin.None);
        canvas.DrawImageUnscaled(image,622,38);
        int y=112;
        void Draw(string title,string? detail,Mark mark,bool focus=false,bool active=false)
        {
            var state=canvas.Save();
            canvas.TranslateTransform(38,y);
            BranchItem.Draw(canvas,new(586,detail==null?58:83),title,mark,detail,focus,false,active || mark!=Mark.Action,painter.Badge,
                mark is Mark.Codex or Mark.Claude);
            canvas.Restore(state);
            y+=detail==null?58:83;
        }
        var card=GuardText.CardFor(rows,false);
        Draw(card.First,card.Last,Mark.Action);
        var saved=canvas.Save();
        canvas.TranslateTransform(38,y);
        BranchItem.Draw(canvas,new(586,58),Ui.MarkAll,Mark.Seen,null,false,false);
        canvas.Restore(saved);
        y+=58;
        string[] titles=[Ui.PublishLabel,Ui.PetMenu,Ui.Integration];
        for(int i=0;i<rows.Length;i++) Draw(titles[i],GuardText.Detail(rows[i]),
            rows[i].Last.Agent==Agent.Codex ? Mark.Codex : Mark.Claude,i==0);
        sample.Save(Path.Combine(directory,"guardia.png"),ImageFormat.Png);
        // Synthetic only. Exercise the new menu text and return bubble inside
        // both published languages without touching a clipboard or user inbox.
        var request=second with {State=Trasto.Local.Activity.Waiting,Hint=Hint.None};
        var shift=new Shift(now,Shift.Group(now,[first,request,third],[],_=>true),
            [new(Ui.Tests,now,17,18,3)],false);
        var handoff=new ShiftChoice("Private example",shift.NeedsYou.First(),shift.Reports[0]);
        if(shift.NeedsYou.Length!=2 || handoff.Preview.Contains("Private example") ||
            !handoff.Preview.Contains("17/18") || !shift.Bedtime(now.AddHours(-2)).Contains("17/18"))
            throw new InvalidDataException("Shift evidence");
        canvas.Clear(Color.FromArgb(36,75,78));
        y=105;
        Draw(shift.NeedsLabel,shift.FirstRequest,Mark.Action,true,true);
        Draw(Shift.Transfer,null,Mark.Action,active:true);
        Draw(Shift.Bed,shift.Headline,Mark.Action,active:true);
        var welcome=Shift.ReturnCard(Digest.Build([first,request,third],[],now),now.AddHours(-2));
        painter.Paint(pet,Story.At(Scene.AgentEvent,1000,false),welcome,Pin.None);
        canvas.DrawImageUnscaled(image,622,38);
        sample.Save(Path.Combine(directory,"shift.png"),ImageFormat.Png);
        painter.Paint(pet,Story.At(Scene.AgentEvent,1000,false),focus,Pin.None);
        var single=GuardText.Focus([rows[0]],selected,label,true,false);
        if(!single.Link || single.First!=label.Title) throw new InvalidDataException();
        using(var cards=new Bitmap(image.Width*2,image.Height))
        using(var draw=Graphics.FromImage(cards))
        {
            draw.Clear(Color.FromArgb(21,46,57));
            draw.DrawImageUnscaled(image,0,0);
            painter.Paint(pet,Story.At(Scene.AgentEvent,1000,false),single,Pin.Spiral);
            draw.DrawImageUnscaled(image,image.Width,0);
            cards.Save(Path.Combine(directory,"vuelta.png"),ImageFormat.Png);
        }
        var unknown=GuardText.Heading(rows,n=>n==third);
        if (unknown.Last!=Ui.Unknown || GuardText.Heading([],n=>true).First!=Ui.UpToDate)
            throw new InvalidDataException("Read status");
        y=112;
        Draw(unknown.First,unknown.Last,Mark.Action);
        y+=58+83;
        Draw(titles[1],GuardText.Detail(rows[1],true),Mark.Codex);
        sample.Save(Path.Combine(directory,"sin-confirmar.png"),ImageFormat.Png);
    }

    static int CheckPlacement(string directory)
    {
        var path = Path.Combine(directory,$"place-{Guid.NewGuid():N}.json");
        try
        {
            if (PetPlace.Read(path) != new PetPlace() || !PetPlace.Read(path).AlwaysAbove)
                throw new InvalidDataException("Start without preferences.");
            var custom = new PetPlace(-610,300,false,false,true);
            if (!custom.Save(path) || PetPlace.Read(path)!=custom ||
                !new PetPlace().Save(path) || PetPlace.Read(path)!=new PetPlace())
                throw new InvalidDataException("Persist and restore position.");
            File.WriteAllText(path,"{");
            if (PetPlace.Read(path)!=new PetPlace()) throw new InvalidDataException("Damaged preferences.");
        }
        finally { File.Delete(path); }
        if (PetPlace.PastThreshold(new(20,30),new(21,29),new(4,4)) ||
            !PetPlace.PastThreshold(new(20,30),new(15,35),new(4,4)))
            throw new InvalidDataException("Drag threshold.");
        int tested = 0;
        foreach (var area in new[]{new Rectangle(0,0,1920,1040),new Rectangle(-1280,-100,1280,960),
            new Rectangle(80,-900,1440,900),new Rectangle(0,0,800,540)})
        foreach (float factor in new[]{.75f,1,1.25f,1.5f,2,2.5f})
        foreach (int x in new[]{area.Left-3000,area.Left,area.Left+area.Width/2,area.Right,area.Right+500})
        foreach (int y in new[]{area.Top-3000,area.Top,area.Top+area.Height/2,area.Bottom,area.Bottom+500})
        {
            float scale=Math.Min(factor,Math.Min(area.Width/330f,area.Height/420f));
            var origin = new PetPlace(x,y).Origin(area,scale);
            var centre = PetPlace.CentreAt(origin,scale);
            var zoom = Math.Min(factor,Math.Min((area.Height-8)/(MenuSkin.SizeFor(1).Height+5f),(area.Width-8)/256f));
            var menu = MenuSkin.SizeFor(zoom)+new Size(2,2);
            var card = new Rectangle(PetPlace.Balloon(origin,area,scale),
                new Size((int)Math.Ceiling(300*scale),(int)Math.Ceiling(121*scale)));
            var body = new Rectangle(origin.X+PetPlace.Px(63,scale),origin.Y+PetPlace.Px(123,scale),
                PetPlace.Px(174,scale),PetPlace.Px(165,scale));
            if (!area.Contains(card) || !area.Contains(body) || card.IntersectsWith(body) ||
                !area.Contains(new Rectangle(PetPlace.MenuAt(centre,area,scale,menu),menu)) ||
                new PetPlace(centre.X,centre.Y).Origin(area,scale)!=origin)
                throw new InvalidDataException($"Invalid position {origin}, {scale}, {area}.");
            tested++;
        }
        return tested;
    }

    static void DrawBranches(Painter painter,string directory)
    {
        using var bitmap = new Bitmap(1170,784);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.FromArgb(36,75,78));
        const float zoom=1.5f;
        void Row(int x,ref int y,int width,string name,Mark mark,bool check=false,bool selected=false,string? detail=null)
        {
            var state=g.Save();
            g.TranslateTransform(x,y);
            Size size=new(PetPlace.Px(width,zoom),PetPlace.Px(detail==null?36:52,zoom));
            BranchItem.Draw(g,size,name,mark,detail,selected,check,badge:painter.Badge);
            g.Restore(state);
            y+=size.Height;
        }
        int y=41;
        Row(42,ref y,265,Ui.OnTop,Mark.Toggle,true);
        Row(42,ref y,265,Ui.LockPosition,Mark.Toggle);
        Row(42,ref y,265,Ui.Alerts,Mark.Toggle,true);
        Row(42,ref y,265,Ui.Reads,Mark.Toggle,true);
        Row(42,ref y,265,Ui.Language,Mark.Branch);
        Row(42,ref y,265,Ui.Size,Mark.Branch);
        Row(42,ref y,265,Ui.ResetPosition,Mark.Branch);
        Row(42,ref y,265,Ui.Accessory,Mark.Branch,selected:true);
        Row(42,ref y,265,Ui.Reduce,Mark.Toggle);
        Row(42,ref y,265,Ui.NightDemo,Mark.Action);
        Row(42,ref y,265,Ui.PriceDemo,Mark.Action);
        Row(42,ref y,265,Ui.Hide,Mark.Action);
        Row(42,ref y,265,Ui.Exit,Mark.Exit);
        y=419;
        Row(444,ref y,215,Ui.ByAgent,Mark.Choice,true);
        Row(444,ref y,215,Ui.NoBadge,Mark.Choice);
        Row(444,ref y,215,Painter.PersonalPins ? Ui.ClaudeBadge : Ui.OrangeBadge,Mark.Choice);
        Row(444,ref y,215,Painter.PersonalPins ? Ui.GptBadge : Ui.BlueBadge,Mark.Choice,selected:true);
        y=41;
        Row(636,ref y,328,Ui.OpenCodex,Mark.Link,detail:"Fly.io · Hack-mas 2026");
        Row(636,ref y,328,Ui.Hackathons,Mark.Codex,selected:true,detail:Ui.Answered);
        Row(636,ref y,328,Ui.Review,Mark.Claude,detail:Ui.ClaudeWait);
        using var image = new Bitmap(painter.Size.Width,painter.Size.Height);
        using var pet = Graphics.FromImage(image);
        painter.Paint(pet,Story.At(Scene.Wake,600,false),default,Pin.Spiral);
        g.DrawImageUnscaled(image,656,96);
        bitmap.Save(Path.Combine(directory,"desplegables.png"),ImageFormat.Png);
    }

    static void VerifyPet(Painter painter, string directory)
    {
        using var bitmap = new Bitmap(painter.Size.Width,painter.Size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bitmap);
        foreach (bool below in new[]{false,true})
        {
            painter.PaintBubble(g,new("TRASTO",Ui.Test,Ui.StillHere,true),1,below);
            int y = below ? 50 : 26;
            if (bitmap.GetPixel(40,y).A != 255 || bitmap.GetPixel(557,y+155).A != 255 ||
                bitmap.GetPixel(300,242).A != 0 || bitmap.GetPixel(0,0).A != 0)
                throw new InvalidDataException("Notification target outside the bubble.");
        }
        foreach (var pin in Enum.GetValues<Pin>())
        for (int i=0;i<9;i++)
        {
            painter.PaintPet(g,new Frame(i,0,0,0,0,0,0),pin);
            // Only the pet is interactive. The card area, floor shadow and outside corners are clear.
            if (bitmap.GetPixel(300,100).A != 0 || bitmap.GetPixel(300,582).A != 0 ||
                bitmap.GetPixel(0,400).A != 0 || bitmap.GetPixel(300,472).A < 128)
                throw new InvalidDataException($"Unexpected interactive layer in pose {i}.");
        }
        using var preview = new Bitmap(1070,812);
        using var page = Graphics.FromImage(preview);
        page.Clear(Color.FromArgb(36,75,78));
        DrawMenu(page,36,38,2,PetRow.Lookout);
        painter.Paint(g,Story.At(Scene.Wake,600,false),default,Pin.Spiral);
        page.DrawImageUnscaled(bitmap,480,124);
        preview.Save(Path.Combine(directory,"menu.png"), ImageFormat.Png);
        using var badges = new Bitmap(800,378);
        using var samples = Graphics.FromImage(badges);
        samples.Clear(Color.FromArgb(36,75,78));
        foreach (var pin in new[]{Pin.Spiral,Pin.Star})
        {
            painter.Paint(g,new Frame(8,0,0,0,0,0,0),default,pin);
            samples.DrawImage(bitmap,new Rectangle(pin==Pin.Spiral ? 0 : 400,0,400,378),new Rectangle(100,214,400,378),GraphicsUnit.Pixel);
        }
        badges.Save(Path.Combine(directory,"pins.png"),ImageFormat.Png);
    }

    static void DrawMenu(Graphics g,int x,int y,float scale,PetRow selected)
    {
        var names = new[]{Ui.Greeting,Ui.Guard+" · 3",Ui.Conversations+" · 5",Ui.SecondLook+" · 1",Ui.Report+" · "+Ui.AllPassed,Ui.Discreet,SmartBin.Title,Ui.Settings,Ui.Rest};
        foreach (var row in Enum.GetValues<PetRow>())
        {
            var state = g.Save();
            g.TranslateTransform(x,y);
            var size = new Size((int)Math.Round(MenuSkin.Width*scale),(int)Math.Round(MenuSkin.Height(row)*scale));
            MenuSkin.Draw(g,row,names[(int)row],size,row==selected,false);
            g.Restore(state);
            y+=size.Height;
        }
    }

    // A deterministic illustration of the interaction, with no window, pointer or live input.
    static void MenuMovie(Painter painter,string directory)
    {
        const int w=1080,h=672;
        using var output = File.Create(Path.Combine(directory,"menu.bgra"));
        using var page = new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        using var figure = new Bitmap(painter.Size.Width,painter.Size.Height,PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(page);
        using var fg = Graphics.FromImage(figure);
        var buffer = new byte[w*h*4];
        for (int i=0;i<330;i++)
        {
            int ms=i*1000/30;
            g.Clear(Color.FromArgb(36,75,78));
            int x=446;
            if (ms < 4100)
            {
                var f=ms<850 ? Story.Sleep : Story.At(Scene.Wake,ms-850,false);
                painter.Paint(fg,f,default,Pin.None);
                if (ms>=850) DrawMenu(g,44,23,1.7f,ms<1700 ? PetRow.Greeting : ms<2500 ? PetRow.Bin : PetRow.Chats);
            }
            else if (ms < 10200)
            {
                bool codex=ms<7150;
                int t=ms-(codex?4100:7150);
                var card=codex ? new Card(Ui.DemoGroup,"Fly.io · Hack-mas 2026",Ui.CodexDone,true) :
                    new Card("TRASTO   ·   21:35",Ui.ReviewDemo,Ui.ClaudePrompt);
                painter.Paint(fg,Story.At(Scene.AgentEvent,t<2700?t:6500+t-2700,false),card,codex?Pin.Spiral:Pin.Star);
            }
            else painter.Paint(fg,Story.Sleep,default,Pin.None);
            g.DrawImageUnscaled(figure,x,50);
            g.Flush();
            var data=page.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0,buffer,0,buffer.Length);
            page.UnlockBits(data);
            output.Write(buffer);
        }
    }
}
