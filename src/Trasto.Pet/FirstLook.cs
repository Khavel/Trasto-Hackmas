using Trasto.Decisions;

namespace Trasto.Pet;

// A single invitation per writable install. No timestamps, hardware IDs or profile lookup.
internal static class FirstLook
{
    internal const int Reveal = 2400, Fixed = 5600, Finish = 6660, End = 10000;
    internal static bool Invite(string folder, bool quiet, bool waiting)
    {
        if (quiet || waiting) return false;
        try
        {
            using var marker = new FileStream(Path.Combine(folder,"welcome.local"),FileMode.CreateNew,FileAccess.Write);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // Only the bundled fixtures. Do the comparisons once, never on a paint tick.
    static readonly Lazy<(TrxComparison Swap,TrxComparison Repair)> example=new(Compare);
    static (TrxComparison,TrxComparison) Compare()
    {
        var now = new DateTimeOffset(2026,12,26,2,13,0,TimeSpan.Zero);
        var pair=TrxExample.Make(now);
        var green=TrxExample.Make(now.AddMinutes(2),0);
        using var a=new MemoryStream(pair.Retry);
        using var b=new MemoryStream(green.Retry);
        return (TrxExample.Compare(now),TrxReader.CompareDetailed(a,b,now.AddMinutes(2)));
    }

    internal static (Frame Frame,Card Card) At(Scene scene,int ms,bool reduced)
    {
        if (ms>=End) return (Story.Sleep,default);
        Frame Hold(int pose,int until)=>new(pose,0,0,0,0,1,until-ms);
        if(scene==Scene.Intro)
        {
            var hello=new Card(Ui.Pick("HI, I'M TRASTO","HOLA, SOY TRASTO"),
                Ui.Pick("I watch your tests.","Vigilo tus pruebas."),
                Ui.Pick("Play my 10s demo","Ver demo de 10 s"),true,true);
            if(reduced||ms>=1600) return (Hold(5,End),hello);
            // Peek first, then leave little paw prints on the way out of the bin.
            if(ms<400) return (new(3,0,0,0,0,Math.Min(1,ms/160f),Math.Min(32,400-ms)),hello);
            float t=(ms-400)/1200f;
            float hop=MathF.Max(0,1-MathF.Abs(1-t*6));
            return (new(5,0,-6*hop*(2-hop),0,0,1,Math.Min(32,1600-ms),Accent.Paws,t),hello);
        }

        var (swap,repair)=example.Value;
        if(ms<Reveal)
        {
            var question=new Card(Ui.Pick("SAMPLE   ·   02:13","DEMO   ·   02:13"),
                $"{swap.First.Passed}/{swap.First.Total}   →   {swap.Retry.Passed}/{swap.Retry.Total}",
                Ui.Pick("Same bug twice?","¿El mismo fallo?"));
            var frame = reduced||ms>=780 ? Hold(2,Reveal)
                : new Frame(2,0,0,0,0,1,Math.Min(32,780-ms),Accent.Curious,ms/780f);
            return (frame,question);
        }
        if(ms<Fixed)
        {
            var result=new Card(Ui.Pick("SAMPLE   ·   RETRY","DEMO   ·   REINTENTO"),
                swap.Changes.Regressions>0 ? Ui.Different : Ui.NoNews,
                Ui.Pick("Year fixed. Month broke.","Año bien. Mes mal."));
            int age=ms-Reveal;
            return (reduced||age>=1300 ? Hold(8,Fixed)
                : new Frame(8,0,0,0,0,1,Math.Min(32,1300-age),Accent.Receipt,age/1300f),result);
        }
        if(ms<Finish && !reduced) return (Story.At(Scene.Tidy,ms-Fixed,false),default);
        int elapsed=ms-Finish;
        var done=new Card(Ui.Pick($"SAMPLE   ·   {repair.Retry.Passed}/{repair.Retry.Total} PASSED",
            $"DEMO   ·   {repair.Retry.Passed}/{repair.Retry.Total} BIEN"),
            Ui.Pick("I binned my alert.","¡Aviso a la basura!"),
            Ui.Pick("Choose what to watch","Elige qué vigilar"),true);
        return (reduced||elapsed>=1120 ? Hold(6,End) : Reactions.Treat(elapsed,1),done);
    }
}

internal sealed partial class Companion
{
    internal void StartSample()
    {
        if (locked || closed || hide.Checked || PermissionShowing) return;
        Play(Scene.Sample);
    }

    void OpenFirstLook(Scene origin)
    {
        if(scene!=origin || locked || closed || hide.Checked || discreet.Checked || frame.Alpha!=1 || !card.Link) return;
        if(origin==Scene.Intro) StartSample();
        else if(origin==Scene.Sample) ShowPetMenu();
    }
}
