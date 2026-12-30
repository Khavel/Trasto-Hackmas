using Trasto.Lens;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    readonly CancellationTokenSource lensStop=new();
    Quote? lastQuote;
    DateTimeOffset lastAlert;
    internal static Card LensCard(Quote item)
    {
        if(item.Details)return Offers.Caption(item);
        string title=item.Plan switch
        {
            "away"=>Ui.Pick("Away · No licence","Away · Sin licencia"),
            "solo"=>"Premium · Individual",
            "duo"=>"Premium · Duo",
            _=>Ui.Pick("Fine print","Letra pequeña")
        };
        string a=Ui.Money(item.First),b=Ui.Money(item.Renewal);
        string intro=(item.UpTo?Ui.Pick("Up to ","Hasta "):"")+item.Duration+" × "+a;
        if (item.Plan=="monthly" || intro.Length + b.Length>18)
            return new(title,Ui.PriceHike,Ui.Pick("Check the terms in Chrome.","Revisa los datos en Chrome."));
        string tail=Offers.Qualifier(item);
        return new(title,intro+" → "+b+Ui.Pick("/mo","/mes"),tail);
    }

    void StartLens()
    {
        renewals.Load();
        reminderTimer.Tick+=(_,_)=>CheckRenewals();
        reminderTimer.Start();
        var token=lensStop.Token;
        _=Task.Run(()=>LensPipe.Listen(LensPipe.DetailName,AcceptLens,token));
        _=Task.Run(()=>LensPipe.Listen(LensPipe.Name,AcceptLens,token));
    }

    // The idle greeting may yield to a confirmed foreground offer. Never
    // displace real alerts, a pending permission or the manual sample.
    internal static bool LensBusy(bool playing,Scene active,bool permission) =>
        permission || playing && active is not (Scene.Hello or Scene.Intro);

    Task<bool> AcceptLens(Quote offer,CancellationToken token)
    {
        var result=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(()=>{
            var now=DateTimeOffset.UtcNow;
            if(token.IsCancellationRequested || locked || hide.Checked || discreet.Checked ||
                !automatic.Checked || receiptWindow!=null || menu.Visible || choosingRuns || LensBusy(timer.Enabled,scene,PermissionShowing) ||
                lastQuote==offer && now-lastAlert<TimeSpan.FromSeconds(30))
            {
                result.TrySetResult(false);
                return;
            }
            currentDesk=null;
            Play(offer.Details?Offers.Animation(offer):Scene.Verified,LensCard(offer));
            lastQuote=offer;
            lastAlert=now;
            result.TrySetResult(true);
        });
        return result.Task;
    }
}
