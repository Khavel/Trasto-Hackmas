using Trasto.Local;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

internal enum ShiftPage { Needs, Handoff, Bedtime, Return, Bin }

// Calculate from the live dialog height so switching pages after DPI scaling
// cannot move the preview over the attachment selector.
internal readonly record struct ShiftLayout(int GoalTop,int PreviewTop,int PreviewHeight)
{
    internal static ShiftLayout For(ShiftPage page,bool attachment,int height)
    {
        int Y(int units)=>(int)Math.Round(units*height/490d);
        int goal=attachment?168:134;
        int top=page is ShiftPage.Bedtime or ShiftPage.Return or ShiftPage.Bin?100:page==ShiftPage.Handoff?goal+34:141;
        return new(Y(goal),Y(top),Y(338)-Y(top));
    }
}

internal sealed record ShiftChoice(string Label,ShiftThread? Thread,ShiftReport? Report)
{
    internal string Preview => Thread==null?Report!.Handoff():Report==null?Thread.Handoff():
        Thread.Handoff()+Environment.NewLine+Environment.NewLine+
        Pick("Separately selected report · relationship unverified","Informe elegido aparte · relación sin verificar")+
        Environment.NewLine+Report.Handoff();
    internal string WithGoal(string goal)
    {
        string prefix=goal.Trim().Replace('\n',' ').Replace('\r',' ');
        return prefix.Length==0?Preview:
            Pick("Task — ","Tarea — ")+prefix+Environment.NewLine+Environment.NewLine+Preview;
    }

    internal bool Current(Shift fresh,bool needs) => Thread is {} t
        ? fresh.Threads.Any(next=>next.Last==t.Last && (!needs || next.Attention) && next.Handoff()==t.Handoff()) &&
          (Report==null || fresh.Reports.Contains(Report))
        : fresh.Reports.Contains(Report!);
}

internal sealed partial class Companion
{
    bool shiftOpen,expectBox,expectLocal;
    DateTimeOffset? watchFrom;
    bool AllowShift => Shift.Available(locked,hide.Checked,discreet.Checked,closed);

    Shift Snapshot()
    {
        var now=DateTimeOffset.UtcNow;
        return new(now,Shift.Group(now,notes,known.Values,ledger.Unread),
            Shift.Evidence(now,briefing.Current,follow?.Current,deskItems.Where(Confirmed),deskIncomplete,expectBox,expectLocal),
            !automatic.Enabled || !ledger.Saved || boxUnconfirmed || deskIncomplete || (!offscreen && deskWatcher==null));
    }

    void AddShiftMenu()
    {
        if(!AllowShift)return;
        var view=Snapshot();
        var rows=guard.DropDownItems;
        rows.Add(new BranchItem(Homecoming.Title,Mark.Action,Brief(view).Heading,
            ()=>Post(()=>ShowShift(ShiftPage.Return))));
        rows.Add(new BranchItem(view.NeedsLabel,Mark.Action,view.FirstRequest,
            ()=>Post(()=>ShowShift(ShiftPage.Needs))));
        rows.Add(new BranchItem(Shift.Transfer,Mark.Action,click:()=>Post(()=>ShowShift(ShiftPage.Handoff))));
        rows.Add(new BranchItem(Shift.Bed,Mark.Action,view.Headline,
            ()=>Post(()=>ShowShift(ShiftPage.Bedtime))));
    }

    AgentSignal ShiftSignal(Note n)
    {
        var s=RowSignal(n);
        return known.TryGetValue(s.FileName,out var actual) && actual.At==n.At ? actual : s;
    }

    internal void ShowShift(ShiftPage page,Action<Form,Action,Action>? inspect=null)
    {
        if(offscreen!=(inspect!=null))return;
        if(!AllowShift || receiptWindow!=null || choosingRuns)return;
        Rest();
        using var regular=new Font("Segoe UI",10f);
        using var bold=new Font("Segoe UI",10f,FontStyle.Bold);
        using var hero=new Font("Segoe UI",15f,FontStyle.Bold);
        using var form=new Form{Text="Trasto  ·  "+Ui.Guard,ClientSize=new Size(488,490),
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
            ShowInTaskbar=false,BackColor=Color.FromArgb(255,249,233),ForeColor=Color.FromArgb(20,59,58),
            StartPosition=FormStartPosition.CenterScreen,TopMost=place.AlwaysAbove,Font=regular,
            AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi};
        Label Line(int y,int height,Font font)
        {
            var label=new Label{Left=20,Top=y,Width=448,Height=height,Font=font,AutoEllipsis=true,UseMnemonic=false};
            form.Controls.Add(label);
            return label;
        }
        Button ButtonAt(string name,int x,int y,int width,Action run,bool primary=false)
        {
            var button=new Button{Text=name,Left=x,Top=y,Width=width,Height=38,FlatStyle=FlatStyle.Flat,
                Font=bold,BackColor=primary?form.ForeColor:Color.FromArgb(255,218,139),
                ForeColor=primary?form.BackColor:form.ForeColor,Cursor=Cursors.Hand};
            button.FlatAppearance.BorderSize=0;
            button.Click+=(_,_)=>{if(AllowShift)run();};
            form.Controls.Add(button);
            return button;
        }
        var title=Line(16,35,hero);
        title.Width=348;
        var subtitle=Line(54,44,bold);
        subtitle.Width=348;
        using var painter=new Painter(1);
        using var pet=new Bitmap(painter.Size.Width,painter.Size.Height);

        using var charm=pet.Clone(new Rectangle(65,118,170,178),System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        var portrait=new PictureBox{Left=379,Top=7,Width=88,Height=88,Image=charm,SizeMode=PictureBoxSizeMode.Zoom};
        form.Controls.Add(portrait);
        void Pose()
        {
            using(var g=Graphics.FromImage(pet))
            {
                g.Clear(Color.Transparent);
                painter.PaintPet(g,new Frame(page==ShiftPage.Bin?4:page==ShiftPage.Bedtime?0:2,0,0,0,0,0,0),Pin.None);
            }
            using(var g=Graphics.FromImage(charm))
            {
                g.Clear(Color.Transparent);
                g.DrawImageUnscaled(pet,-65,-118);
            }
            portrait.Invalidate();
        }
        var list=new ComboBox{Left=20,Top=100,Width=448,DropDownStyle=ComboBoxStyle.DropDownList,
            FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=form.ForeColor};
        form.Controls.Add(list);
        var evidence=new ComboBox{Left=20,Top=134,Width=448,DropDownStyle=ComboBoxStyle.DropDownList,
            FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=form.ForeColor};
        form.Controls.Add(evidence);
        var goal=new TextBox{Left=20,Top=134,Width=448,MaxLength=180,BackColor=Color.White,
            ForeColor=form.ForeColor,PlaceholderText=Pick("Optional task or next step · copied with this preview",
                "Tarea o siguiente paso opcional · se copia con el resumen")};
        form.Controls.Add(goal);
        var text=new TextBox{Left=20,Top=141,Width=448,Height=197,Multiline=true,ReadOnly=true,
            ScrollBars=ScrollBars.Vertical,BackColor=Color.White,ForeColor=form.ForeColor};
        form.Controls.Add(text);
        var message=Line(346,45,regular);

        Shift view=Snapshot();
        var choices=new List<ShiftChoice>();
        Button primary=null!, secondary=null!;
        primary=ButtonAt("",20,396,216,Act,true);
        secondary=ButtonAt("",244,396,224,More);
        ButtonAt(Shift.Refresh,20,442,216,Reload);
        form.CancelButton=ButtonAt(Pick("Close","Cerrar"),244,442,224,form.Close);
        ShiftChoice? Selected()=>list.SelectedIndex>=0 && list.SelectedIndex<choices.Count?choices[list.SelectedIndex]:null;
        ShiftChoice? Export()
        {
            var c=Selected();
            return page==ShiftPage.Handoff && c?.Thread!=null && evidence.SelectedIndex>0 && evidence.SelectedIndex<=view.Reports.Length
                ? c with {Report=view.Reports[evidence.SelectedIndex-1]} : c;
        }
        void Populate()
        {
            goal.Text="";
            choices.Clear();
            list.Items.Clear();
            evidence.Items.Clear();
            evidence.Items.Add(Pick("No report attached","Sin informe adjunto"));
            foreach(var report in view.Reports)
                evidence.Items.Add(Pick("Attach · ","Añadir · ")+report.Name+" · "+report.Score);
            evidence.SelectedIndex=0;
            Pose();
            var needs=page==ShiftPage.Needs;
            title.Text=needs?Shift.Needs:page==ShiftPage.Handoff?Shift.Transfer:Shift.Bed;
            var threads=needs?view.NeedsYou:view.Threads;
            if(page is ShiftPage.Needs or ShiftPage.Handoff)
            {
                foreach(var t in threads)
                {
                    var s=ShiftSignal(t.Last);
                    choices.Add(new($"{s.Agent} · {RowTitle(s,choices.Count+1)}",t,null));
                }
                if(!needs)
                    foreach(var r in view.Reports)
                        choices.Add(new(r.Name+" · "+r.Score,null,r));
            }
            list.Visible=page is ShiftPage.Needs or ShiftPage.Handoff;
            foreach(var c in choices)list.Items.Add(c.Label);
            if(choices.Count>0)list.SelectedIndex=0;
            Render();
        }
        void Render()
        {
            var selected=Export();
            bool canAttach=page==ShiftPage.Handoff && selected?.Thread!=null && view.Reports.Length>0;
            evidence.Visible=canAttach;
            goal.Visible=page==ShiftPage.Handoff && selected!=null;
            var layout=ShiftLayout.For(page,canAttach,form.ClientSize.Height);
            goal.Top=layout.GoalTop;
            text.Top=layout.PreviewTop;
            text.Height=layout.PreviewHeight;
            text.BorderStyle=page is ShiftPage.Return or ShiftPage.Bin?BorderStyle.None:BorderStyle.FixedSingle;
            text.BackColor=page is ShiftPage.Return or ShiftPage.Bin?form.BackColor:Color.White;
            text.ForeColor=form.ForeColor;
            primary.Enabled=true;
            secondary.Enabled=true;
            if(page is ShiftPage.Return or ShiftPage.Bin)
            {
                var home=Brief(view);
                var items=bin.Recent(view.Now);
                bool filing=page==ShiftPage.Bin;
                title.Text=filing?SmartBin.Title:Homecoming.Title;
                subtitle.Text=filing?Pick($"Saved slips · {items.Length}    Only on this device",$"Notas · {items.Length}    Solo en este equipo"):home.Lead;
                text.Text=filing?bin.Explain(view):home.Heading+Environment.NewLine+Environment.NewLine+home.Read(t=>RowTitle(ShiftSignal(t.Last),Array.IndexOf(view.Threads,t)+1),
                    items.Count(i=>i.At>home.Since));
                primary.Text=filing?Homecoming.Title:view.NeedsYou.Length>0?view.NeedsLabel:
                    home.Failures.Length>0?Pick("Inspect report","Ver informe"):Shift.Bed;
                secondary.Text=filing?Pick("Dive in!","¡Al cubo!"):SmartBin.Title;
                message.Text=filing?Pick("I keep up to 8 slips for 24 hours. Lock your PC or quit and I empty the bin.",
                    "Hasta 8 notas durante 24 h. Se borran al bloquear o salir. Revisar un aviso no corrige una prueba."):
                    Pick("Open items come first, even from before your break. I keep reports separate from chats.",
                    "Pendientes primero, incluso los anteriores. Los informes son independientes de los chats.");
                return;
            }
            if(page==ShiftPage.Bedtime)
            {
                subtitle.Text=view.Headline+$" · {view.Now.ToLocalTime():HH:mm}";
                text.Text=view.Bedtime(watchFrom);
                primary.Text=view.Watching(watchFrom)?Pick("End watch","Finalizar guardia"):Shift.Watch;
                primary.Enabled=automatic.Checked && automatic.Enabled;
                secondary.Text=view.NeedsLabel;
                message.Text=view.Watching(watchFrom)?Pick("Next return briefing uses your checkpoint. Ending it keeps alerts on.",
                    "El próximo resumen usará esta marca. Al terminar seguirás recibiendo avisos."):primary.Enabled?Pick("Keep watch sets a checkpoint until quit or 24 h. Leave Trasto running.",
                    "Haz guardia hasta salir o durante 24 h. Deja Trasto abierto."):
                    Pick("Automatic alerts are off.","Avisos automáticos desactivados.");
                return;
            }
            if(page==ShiftPage.Handoff)
            {
                subtitle.Text=Pick("Choose a thread or report. Check the preview.","Elige un hilo o informe y revisa el resumen.");
                text.Text=selected?.Preview??Pick("No recent events or reports to hand over.","Sin eventos ni informes recientes.");
                primary.Text=Shift.Copy;
                primary.Enabled=selected!=null;
                secondary.Text=Shift.Bed;
                message.Text=Pick("Copies your optional task and the preview. No automatic chat text, paths or titles.",
                    "Copia la tarea opcional y el resumen. No añade mensajes, rutas ni títulos.");
                return;
            }
            var thread=selected?.Thread;
            subtitle.Text=Pick($"Flagged threads · {view.NeedsYou.Length}    Permissions first",
                $"Hilos destacados · {view.NeedsYou.Length}    Permisos primero");
            text.Text=thread==null?Pick("No outstanding requests or flagged replies in the signals I received.",
                "Sin peticiones ni respuestas destacadas en las señales recibidas."):
                thread.Detail(view.Now)+Environment.NewLine+Environment.NewLine+thread.Next+
                Environment.NewLine+Environment.NewLine+Pick("Last observed event. The agent may have moved on.",
                "Última señal recibida. El agente puede haber continuado.");
            bool codex=thread?.Last.Agent==Agent.Codex;
            primary.Text=codex?Ui.OpenCodex:Pick("Mark reviewed","Marcar revisado");
            primary.Enabled=thread!=null;
            secondary.Text=thread==null?Shift.Bed:Shift.Transfer;
            message.Text=thread==null?Pick("Stop-only hooks miss live approvals.","Stop no detecta permisos en directo."):
                Pick("Reviewing a notice never grants permission.","Revisar el aviso nunca concede permisos.");
        }
        void Reload()
        {
            ReadAgents(false,defer:true);
            ReadDesk();
            view=Snapshot();
            Populate();
        }
        bool Fresh(ShiftChoice choice)
        {
            ReadAgents(false,defer:true);
            ReadDesk();
            if(choice.Current(Snapshot(),page==ShiftPage.Needs))return true;
            primary.Enabled=false;
            secondary.Enabled=false;
            message.Text=Pick("This changed. Refresh before continuing.","Hay cambios. Actualiza para continuar.");
            return false;
        }
        void Act()
        {
            if(page==ShiftPage.Bin){page=ShiftPage.Return;Reload();return;}
            if(page==ShiftPage.Return)
            {
                var report=Brief(view).Failures.FirstOrDefault();
                page=view.NeedsYou.Length>0?ShiftPage.Needs:report!=null?ShiftPage.Handoff:ShiftPage.Bedtime;
                Reload();
                if(page==ShiftPage.Handoff)list.SelectedIndex=choices.FindIndex(c=>c.Report==report);
                return;
            }
            if(page==ShiftPage.Bedtime)
            {
                if(!automatic.Checked || !automatic.Enabled)return;
                watchFrom=view.Watching(watchFrom)?null:DateTimeOffset.UtcNow;
                form.Close();
                return;
            }
            if(Export() is not {} choice || !Fresh(choice))return;
            if(page==ShiftPage.Handoff)
            {
                try
                {
                    if(offscreen)return;
                    Clipboard.SetText(choice.WithGoal(goal.Text));
                    message.Text=Pick("Copied. Paste into the thread you choose.","Copiado. Pega en el hilo que elijas.");
                }
                catch(Exception e) when(e is System.Runtime.InteropServices.ExternalException or System.Threading.ThreadStateException)
                {message.Text=Pick("Clipboard busy. Copy the preview manually.","Portapapeles ocupado. Copia el texto manualmente.");}
                return;
            }
            var n=choice.Thread!.Last;
            if(n.Agent==Agent.Codex)
            {
                if(offscreen)return;
                if(TryOpen(ShiftSignal(n),new Card("","","",true)))form.Close();
                else message.Text=Pick("Couldn’t open Codex. The notice stays pending.","No se abrió Codex. El aviso sigue pendiente.");
            }
            else { Acknowledge(n); Reload(); }
        }
        void More()
        {
            if(page==ShiftPage.Return){page=ShiftPage.Bin;Reload();return;}
            if(page==ShiftPage.Bin){form.Close();Play(Scene.Hello);return;}
            if(page==ShiftPage.Bedtime){page=ShiftPage.Needs;Reload();return;}
            if(page==ShiftPage.Needs && Selected() is {} choice)
            {
                if(!Fresh(choice))return;
                page=ShiftPage.Handoff;
                view=Snapshot();
                Populate();
                list.SelectedIndex=choices.FindIndex(c=>c.Thread?.Last==choice.Thread?.Last);
                return;
            }
            page=ShiftPage.Bedtime;
            Reload();
        }
        list.SelectedIndexChanged+=(_,_)=>{
            goal.Text="";
            if(evidence.Items.Count>0)evidence.SelectedIndex=0;
            Render();
        };
        evidence.SelectedIndexChanged+=(_,_)=>Render();
        shiftOpen=true;
        receiptWindow=form;
        refreshNeeds=()=>{
            if(page!=ShiftPage.Handoff && !form.IsDisposed && !list.DroppedDown)
            {
                var saved=Selected()?.Thread?.Last;
                view=Snapshot();
                Populate();
                if(saved!=null && page==ShiftPage.Needs)
                {
                    int keep=choices.FindIndex(c=>c.Thread?.Last==saved);
                    list.SelectedIndex=keep;
                }
            }
        };
        try
        {
            Reload();
            if(inspect==null)form.ShowDialog();
            else inspect(form,Act,More);
        }
        finally{refreshNeeds=null;receiptWindow=null;shiftOpen=false;if(!closed)NextNotice();}
    }
}
