using Trasto.Local;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    // Only the fixed menu entries participate. Titles and report contents are never lookup keys.
    // The dynamic branches rebuild from their current data each time they are opened.
    readonly List<(ToolStripItem Item,Func<string> Caption)> fixedLabels=[];
    bool privacyNotSaved,readsNotSaved;

    T Localize<T>(T item, Func<string> caption) where T:ToolStripItem
    {
        fixedLabels.Add((item,caption));
        return item;
    }

    void SetLanguage(bool spanish)
    {
        if (Ui.Spanish==spanish) return;
        Ui.Spanish=spanish;
        place=place with { Spanish=spanish };
        SavePlace();
        foreach(var (item,caption) in fixedLabels) item.Text=caption();
        settings.Text=Ui.Settings;
        corners.Text=Ui.ResetPosition;
        automatic.Text=automatic.Enabled?Ui.Alerts:Ui.AlertFailure;
        syncReads.Text=readsNotSaved?Ui.ReadError:Ui.Reads;
        discreet.Text=privacyNotSaved?Ui.PrivacyError:Ui.Discreet;
        hide.Text=hide.Checked?Ui.Show:Ui.Hide;
        reduced.Text=Ui.Reduce;
        sessions.Text=Ui.Conversations+" · "+known.Count;
        UpdateBadge();
        UpdateDeskCounter();
        RefreshReportLabel();
        // Keep active watches, receipts and pending notifications. No restart, new
        // access, or reclassification of a captured answer to change the language.
        if (scene is Scene.Tour or Scene.Switch or Scene.Intro or Scene.Sample) Advance();
    }

    void RefreshReportLabel()=>reportItem.Text=ReportCaption(briefing.Current,briefing.Saved);

    internal static string ReportCaption(Reading current,bool saved)
    {
        var status=current.Run is { } run
            ? run.Pair is { Changes.Regressions: >0 } ? Ui.Pick("New failure","Fallo nuevo")
                : run.Failed==0 ? Ui.AllPassed
                : run.Failed==1 ? Ui.Pick("1 failed","1 fallo") : Ui.Pick($"{run.Failed} failed",$"{run.Failed} fallos")
            : current.Status==ReportStatus.Missing ? Ui.Pick("No file","Sin informe") : Ui.Pick("Check","Revisar");
        return Ui.Report+" · "+status+(saved?"":" ("+Ui.NotSaved+")");
    }
}
