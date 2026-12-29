using Trasto.Local;
using Trasto.Decisions;

namespace Trasto.Pet;

internal enum Scene { Hello, Coffee, Night, Nap, Peek, Report, AgentEvent, Wake, Verified, GoodNews, Tour, Switch, Tidy, Sniff, Pounce, Dig, Nudge, Intro, Sample }
internal enum Pin { Star, Spiral, None }
internal record struct Card(string Title, string First, string Last, bool Link = false, bool Play = false);
internal enum Accent { None, Receipt, Hearts, Toss, Curious, Ring, Letter, Paws }
internal record struct Frame(int Pose, float X, float Y, float Spark, float Z, float Alpha, int Delay,
    Accent Accent = Accent.None, float Phase = 0, bool PermissionBadge = false);

internal static class Story
{
    internal const int PermissionHold = 18000;
    internal static Frame PermissionFrame(int ms, bool reduced)
    {
        if (ms>=PermissionHold) return Sleep;
        if (reduced || ms>=1080) return new(8,0,0,0,0,1,PermissionHold-ms);
        // Two little hops, then one static frame. No idle animation timer.
        float t=ms/1080f;
        float hop=MathF.Abs(MathF.Sin(2*MathF.PI*t))*(1-.65f*t);
        return new(8,0,-9*hop,0,0,1,Math.Min(33,1080-ms),Accent.Ring,t);
    }

    internal static readonly Frame Sleep = new(0, 0, 0, 0, 0, 0, 0);
    internal static Pin AgentPin(Agent provider) => provider == Agent.Claude ? Pin.Star : Pin.Spiral;

    internal static string? OpenTarget(AgentSignal? signal, Card card, bool discreet)
        => signal != null && card.Link && !discreet ? SessionLabel.Link(signal) : null;

    internal static string Name(AgentSignal signal, SessionLabel? label)
    {
        if (label?.Title is string title) return title;
        if (signal.Title != null) return signal.Title;
        return signal.Session is Guid id ? Ui.Pick($"Thread {id.ToString("N")[^6..]}",$"Sesión {id.ToString("N")[^6..]}") : signal.Agent.ToString();
    }

    internal static Card AgentCard(Agent provider, AgentSignal? signal, SessionLabel? label = null, bool discreet = false)
    {
        string agent = provider == Agent.Claude ? "Claude" : "Codex";
        if (signal == null) return new(agent.ToUpperInvariant(), Ui.NoNews, Ui.NoSignal);
        string time = signal.At.ToLocalTime().ToString("HH:mm");
        string action = signal.State switch
        {
            Activity.Approved => Ui.Pick("Permission approved.", "Permiso concedido."),
            Activity.Declined => Ui.Pick("Permission declined.", "Permiso denegado."),
            Activity.Started => Ui.Pick($"{agent} started a turn.",$"{agent} empezó un turno."),
            Activity.Waiting => Ui.Pick($"{agent} needs permission.",$"{agent} te pide permiso."),
            Activity.Failed => Ui.Pick($"{agent} hit an error.",$"Hubo un error en {agent}."),
            Activity.Interrupted => Ui.Pick($"{agent} was interrupted.",$"Turno de {agent} interrumpido."),
            _ => Ui.Pick($"{agent} replied.",$"{agent} ha respondido.")
        };
        bool link = !discreet && label != null && SessionLabel.Link(signal) != null;
        if (discreet || signal.Session == null)
            return new($"{agent.ToUpperInvariant()}   ·   {time}", action,
                signal.State == Activity.Waiting ? Ui.CheckApp : Ui.OpenChat);
        if(signal.State==Activity.Waiting)
            return new(Ui.Pick("PERMISSION","PERMISO")+"   ·   "+time,action,Name(signal,label),link);
        var group = label?.Group ?? signal.Group;
        return new(group == null ? time : group.ToUpperInvariant() + "   ·   " + time, Name(signal,label), action, link);
    }

    internal static Card LocalCard(Reading reading)
    {
        if (reading.Run is { } run)
        {
            string title = Ui.Pick($"TESTS   /   {run.Finished.ToLocalTime():yyyy-MM-dd · HH:mm}",$"PRUEBAS   /   {run.Finished.ToLocalTime():dd'/'MM · HH:mm}");
            if (run.Pair is { Changes.Regressions: >0 } pair)
                return DeskText.Regression(title,run.Total,pair.Changes);
            static string Number(int n) => n > 99999 ? "99 999+" : n.ToString();
            if (run.Failed == 0) return new(title, Ui.AllGreen,
                run.Total == 1 ? Ui.SolePassed : Ui.Pick($"All {Number(run.Total)} tests passed.",$"Pasaron las {Number(run.Total)} pruebas."));
            return new(title, run.Failed == 1 ? Ui.FailedOne : Ui.Pick($"{Number(run.Failed)} tests failed.",$"Fallaron {Number(run.Failed)} pruebas."),
                Ui.Pick($"{Number(run.Passed)} of {Number(run.Total)} passed.",$"Pasaron {Number(run.Passed)} de {Number(run.Total)}."));
        }
        return reading.Status switch
        {
            ReportStatus.Waiting => new(Ui.TestsTitle, Ui.Reading, Ui.OneSec),
            ReportStatus.Missing => new(Ui.TestsTitle, Ui.Waiting, Ui.WaitPath),
            ReportStatus.Outdated => new(Ui.TestsTitle, Ui.Older, Ui.WaitNew),
            ReportStatus.Mismatch => new(Ui.TestsTitle, Ui.Mismatch, Ui.CheckBoth),
            ReportStatus.StalePair => new(Ui.TestsTitle, Ui.Expired, Ui.GetNew),
            ReportStatus.Conflict => new(Ui.TestsTitle, Ui.Conflict, Ui.Simultaneous),
            ReportStatus.WatchFailed => new(Ui.TestsTitle, Ui.MissingInbox, Ui.RestartInbox),
            _ => new(Ui.TestsTitle, Ui.Unreadable, Ui.CheckTrx)
        };
    }

    internal static Card Caption(Scene scene)
    {
        if (scene == Scene.Coffee)
        {
            var now = DateTimeOffset.UtcNow;
            var price = PriceCheck.Inspect(true, () => Sample("offer.txt"),
                () => new(Sample("conditions.txt"), now), now);
            if (price.Decision.State != "alert" || price.FirstCents is not int first || price.RenewalCents is not int renewal)
                return new(Ui.Coffee, Ui.NoTerms, Ui.UnconfirmedPrice);
            return DeskText.Increase(Ui.Coffee,Ui.Money(first),Ui.Money(renewal),first+11L*renewal);
        }
        if (scene == Scene.Night)
        {
            using var input = typeof(Story).Assembly.GetManifestResourceStream("failures.trx")!;
            var demoClock = new DateTimeOffset(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);
            var report = TrxExporter.Read(input, 43, demoClock);
            var completed = DateTimeOffset.Parse(report.CompletedUtc, System.Globalization.CultureInfo.InvariantCulture);
            var result = Policy.CatchUp(new(report.Total, report.Passed, completed, "demo"),
                demoClock.AddHours(-8), demoClock);
            if (result.State != "alert") return new(Ui.Night, Ui.AllQuiet, Ui.SleepAgain);
            return new(Ui.Night, Ui.Pick($"{report.Passed} of {report.Total} tests passed.",$"Pasaron {report.Passed} de {report.Total} pruebas."),
                Ui.Pick($"{result.Failed} failures to check.",$"Quedan {result.Failed} fallos por revisar."));
        }
        return new("TRASTO", Ui.WhoAte, Ui.Cookie);
    }

    static string Sample(string name)
    {
        using var reader = new StreamReader(typeof(Story).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }

    // Deadlines in elapsed milliseconds. Constant poses have a single wake-up at the next change.
    internal static Frame At(Scene scene, int ms, bool reduced)
    {
        if (scene is Scene.Intro or Scene.Sample) return FirstLook.At(scene,ms,reduced).Frame;
        if (scene == Scene.Nap) return Sleep;
        if (scene == Scene.Tidy)
        {
            // A visible nudge just became obsolete. No speech or new alert.
            if (reduced || ms >= 1060) return Sleep;
            if (ms < 590)
            {
                float t=ms/590f;
                return new(ms<170?3:4,0,0,ms<170?0:-(ms-170)/420f,0,0,
                    Math.Min(32,(ms<170?170:590)-ms),Accent.Toss,t);
            }
            if (ms < 820) return new(4,0,0,0,0,0,820-ms);
            return new(1,0,0,0,0,0,1060-ms);
        }
        if (scene is Scene.Tour or Scene.Switch) return DeskTour.At(ms,reduced,scene==Scene.Switch).Frame;
        if (scene == Scene.Wake)
        {
            if (!reduced && ms < 200) return new(1,0,0,0,0,0,200-ms);
            if (!reduced && ms < 520)
            {
                float t = (ms-200)/320f;
                return new(2,0,-9*MathF.Sin(t*MathF.PI),t,0,0,32);
            }
            return new(2,0,0,0,0,0,0);
        }
        if(scene is Scene.Sniff or Scene.Pounce or Scene.Dig or Scene.Nudge)
            return Reactions.Offer(scene,ms,reduced);
        int pose = scene switch { Scene.AgentEvent => 5, Scene.Hello or Scene.GoodNews => 6, _ => 8 };
        if (reduced) return scene != Scene.Peek && ms < 6500
            ? new(pose, 0, 0, 0, 0, 1, 6500 - ms) : Sleep;
        Frame Hold(int pose, int end, float alpha = 0) => new(pose, 0, 0, 0, 0, alpha, end - ms);
        if (scene is Scene.Report or Scene.AgentEvent or Scene.Verified or Scene.GoodNews)
        {
            if (scene==Scene.GoodNews && ms<1120)return Reactions.Treat(ms,1);
            if (scene==Scene.AgentEvent && ms<680)
                return new(5,0,0,0,0,1,Math.Min(32,680-ms),Accent.Letter,ms/680f);
            if (ms < 320) return new(pose, 0, -6 * MathF.Sin(ms * MathF.PI / 320), ms / 320f, 0, 1, 32);
            if (ms < 6500) return Hold(pose, 6500, 1);
            if (ms < 6750) return new(pose, 0, 0, 0, 0, (6750-ms)/250f, 32);
            return ms < 7130 ? Hold(1, 7130) : Sleep;
        }
        if (scene == Scene.Peek) return ms < 650 ? Hold(1, 650) : Sleep;
        Frame Hop(int pose, int start, int end, float height, float alpha = 0)
        {
            float t = Math.Clamp((ms - start) / 280f, 0, 1);
            return new(pose, 0, -height * 4 * t * (1 - t), 0, 0, alpha, t < 1 ? 32 : end - ms);
        }
        if (ms < 460) return Hold(0, 460);
        if (ms < 940) return Hold(1, 940);
        if (ms < 1050) return Hold(0, 1050);
        if (ms < 1710) return Hop(2, 1050, 1710, 15);
        if (ms < 2170) return Hold(3, 2170);
        if (ms < 3350)
        {
            float p = (ms - 2170) / 1180f;
            if(scene==Scene.Hello && ms is >=2390 and <2980)
                return new(4,0,0,-p,0,0,32,Accent.Toss,(ms-2390)/590f);
            return new(4, 0, 0, -p, 0, 0, 32);
        }
        if (ms < 4070) return Hold(5, 4070);
        if (ms < 5010) return Hop(7, 4070, 5010, 6);
        if (scene==Scene.Hello && ms<6130) return Reactions.Treat(ms-5010,Math.Min(1,(ms-5010)/230f));
        if (ms < 5950)
        {
            float p = (ms - 5010) / 940f;
            return new(pose, 0, -7 * Math.Max(0, MathF.Sin(Math.Min(1, p * 3) * MathF.PI)),
                p, 0, Math.Min(1, p * 4), 32);
        }
        if (ms < 9080) return Hold(pose, 9080, 1);
        if (ms < 9290) return new(pose, 0, 0, 0, 0, (9290 - ms) / 210f, 32);
        if (ms < 9650) return Hold(6, 9650);
        if (ms < 10100) return Hold(1, 10100);
        if (ms < 11700) return new(0, 0, 0, 0, (ms - 10100) / 1600f, 0, Math.Min(45,11700-ms));
        return Sleep;
    }
}
