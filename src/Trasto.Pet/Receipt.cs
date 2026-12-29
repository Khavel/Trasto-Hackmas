using Trasto.Lens;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

internal sealed partial class Companion
{
    readonly System.Windows.Forms.Timer reminderTimer=new(){Interval=30000};
    readonly RenewalBook renewals=new(Path.Combine(AppContext.BaseDirectory,"renewals.local.json"));
    Form? receiptWindow;
    static bool IsOffer(Scene value)=>value is Scene.Dig or Scene.Sniff or Scene.Pounce;
    void CheckRenewals()
    {
        if(locked||closed||hide.Checked||discreet.Checked||!automatic.Checked||timer.Enabled||
           menu.Visible||receiptWindow!=null||choosingRuns)return;
        var now=DateTime.Now;
        if(renewals.Items.FirstOrDefault() is not { } entry||entry.Due>now)return;
        if(!renewals.Save(entry,true))return;
        Play(Scene.Nudge,new(entry.Host,entry.Day>now?Pick("Renewal tomorrow","Se renueva mañana"):
            Pick("Check your renewal","Revisa tu renovación"),entry.Day.ToString("dd MMM yyyy")));
    }

    void ShowReceipt(Quote? offer)
    {
        if(receiptWindow!=null||locked||closed||discreet.Checked||hide.Checked)return;
        Rest();
        using var body=new Font("Segoe UI",10f);
        using var bold=new Font("Segoe UI",10f,FontStyle.Bold);
        using var hero=new Font("Segoe UI",14f,FontStyle.Bold);
        using var form=new Form{Text="Trasto  ·  "+Pick("My little receipts","Mis recibos"),
            ClientSize=new Size(406,502),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
            ShowInTaskbar=false,BackColor=Color.FromArgb(255,249,233),ForeColor=Color.FromArgb(20,59,58),
            StartPosition=FormStartPosition.CenterScreen,TopMost=place.AlwaysAbove,Font=body,
            AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi};
        Label Line(string value,int y,int h,Font font)
        {
            var label=new Label{Left=20,Top=y,Width=366,Height=h,Text=value,Font=font,AutoEllipsis=true,UseMnemonic=false};
            form.Controls.Add(label);
            return label;
        }
        Button ButtonAt(string label,int x,int y,int w,Action action,bool dark=false)
        {
            var button=new Button{Text=label,Left=x,Top=y,Width=w,Height=36,FlatStyle=FlatStyle.Flat,
                Font=bold,BackColor=dark?form.ForeColor:Color.FromArgb(255,218,139),
                ForeColor=dark?form.BackColor:form.ForeColor,Cursor=Cursors.Hand};
            button.FlatAppearance.BorderSize=0;
            button.Click+=(_,_)=>action();
            form.Controls.Add(button);
            return button;
        }
        using var painter=new Painter(1);
        using var pet=new Bitmap(painter.Size.Width,painter.Size.Height);
        using(var g=Graphics.FromImage(pet))painter.PaintPet(g,new Frame(offer==null?6:2,0,0,0,0,0,0),Pin.None);
        using var charm=pet.Clone(new Rectangle(65,118,170,178),System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        form.Controls.Add(new PictureBox{Left=312,Top=8,Width=78,Height=82,Image=charm,SizeMode=PictureBoxSizeMode.Zoom});
        Line(offer?.Host??"TRASTO",15,23,bold).Width=287;
        var rate=offer?.Year==null?null:Offers.Rate(offer);
        var heading=offer==null?Pick("My little reminders","Mis avisos"):rate??Offers.Caption(offer).First;
        Line(heading,39,38,heading.Length>22?bold:hero).Width=287;
        Line(offer==null?Pick("I’ll keep your dates here.","Guardo aquí tus fechas."):
            Offers.Breakdown(offer),78,42,bold);
        Line(offer==null?"":Offers.Advice(offer),120,61,body);
        var message=Line("",306,44,body);
        int index=0;
        var date=Line("",352,39,bold);
        Button? next=null,remove=null;
        void RefreshDates()
        {
            int n=renewals.Items.Count;
            index=n==0?0:index%n;
            date.Text=renewals.Unavailable?Pick("Reminder file unavailable.","Archivo no disponible."):
                n==0?Pick("No reminders tucked away.","Sin avisos guardados."):
                $"{index+1}/{n}    {renewals.Items[index].Day:dd MMM yyyy}    {renewals.Items[index].Host}";
            next!.Enabled=n>1;
            remove!.Enabled=n>0;
        }
        void Open(string path)
        {
            if(offer?.Host==null||locked||discreet.Checked)return;
            // Host, pricing route and legal path are validated at the pipe boundary.
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://"+offer.Host+path){UseShellExecute=true})?.Dispose(); }
            catch(Exception e) when(e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {message.Text=Pick("See the links in Chrome.","Abre los enlaces en Chrome.");}
        }
        if(offer?.Details==true)
        {
            ButtonAt(Pick("Show me where","Ver oferta"),20,183,177,()=>Open("/"+offer.Route),true);
            if(offer.Terms is string terms)ButtonAt(Pick("Read terms","Ver condiciones"),203,183,183,()=>Open(terms));
            Line(Pick("Confirm renewal date · I’ll nudge you a day early","Renovación · aviso el día anterior"),230,27,bold);
            var picker=new DateTimePicker{Left=20,Top=263,Width=142,Format=DateTimePickerFormat.Short,
                Value=DateTime.Today.AddMonths(Math.Max(1,offer.Duration))};
            form.Controls.Add(picker);
            ButtonAt(Pick("Remind me before renewal","Avisar antes de renovar"),167,258,219,()=>{
                var entry=new Renewal(offer.Host!,picker.Value.Date);
                if(entry.Day<=DateTime.Today||entry.Day>DateTime.Today.AddYears(5))
                {message.Text=Pick("Choose a future date within five years.","Elige una fecha futura en los próximos cinco años.");return;}
                if(renewals.Save(entry))
                {
                    index=renewals.Items.IndexOf(entry);
                    message.Text=Pick("Saved here. I’ll remind you when I’m awake.","Guardado. Te avisaré cuando esté despierto.");
                }
                else message.Text=Pick("Couldn’t save. Check space or remove an old date.","No se guardó. Comprueba el espacio o borra una fecha.");
                RefreshDates();
            });
            message.Text=Pick("Saves site and date here. Trasto must be running. No subscription is created.","Guarda web y fecha aquí. Trasto debe estar abierto. No contrata nada.");
        }
        next=ButtonAt(Pick("Next","Siguiente"),20,395,102,()=>{index++;RefreshDates();});
        remove=ButtonAt(Pick("Remove reminder","Quitar aviso"),129,395,257,()=>{
            if(index<renewals.Items.Count&&!renewals.Save(renewals.Items[index],true))
                message.Text=Pick("Couldn’t remove reminder.","No se pudo borrar.");
            else message.Text=Pick("Removed.","Aviso eliminado.");
            RefreshDates();
        });
        RefreshDates();
        bool done=false;
        form.CancelButton=ButtonAt(Pick("Got it","Entendido"),20,449,366,()=>{done=true;form.Close();},true);
        receiptWindow=form;
        try{form.ShowDialog();}
        finally{receiptWindow=null;}
        if(done&&!locked&&!closed&&!hide.Checked&&!timer.Enabled)Play(Scene.Tidy);
    }
}
