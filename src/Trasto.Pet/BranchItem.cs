using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Trasto.Pet;

internal enum Mark { Action, Toggle, Choice, Branch, Codex, Claude, Link, Exit, Empty, Seen }

// Menu navigation stays native. All the pixels inside each row use the pet palette.
internal sealed class BranchItem : ToolStripMenuItem
{
    readonly Mark mark;
    string? detail;
    string caption;
    readonly Func<Pin,Image?>? badge;
    readonly Action? acknowledge;
    bool onCheck;

    internal BranchItem(string caption, Mark mark = Mark.Action, string? detail = null, Action? click = null,
        Func<Pin,Image?>? badge = null, Action? acknowledge = null)
        : base((caption + (detail == null ? "" : " · " + detail)).Replace("&","&&"))
    {
        this.mark = mark;
        this.acknowledge = acknowledge;
        this.badge = badge;
        this.caption = caption;
        this.detail = detail;
        AutoSize = false;
        Padding = Margin = Padding.Empty;
        if (click != null) Click += (_,_) =>
        {
            bool justSeen=onCheck;
            onCheck=false;
            if (justSeen && acknowledge!=null) acknowledge();
            else click();
        };
        if (mark == Mark.Toggle) CheckOnClick = true;
    }

    internal static void LayoutBranch(ToolStripMenuItem owner,float zoom,Rectangle area,int width)
    {
        var list = (ToolStripDropDownMenu)owner.DropDown;
        list.SuspendLayout();
        list.AutoSize = list.ShowImageMargin = list.ShowCheckMargin = false;
        list.Padding = new Padding(1);
        list.BackColor = MenuSkin.Paper;
        if (list.Renderer is not PaperRenderer) list.Renderer = new PaperRenderer();
        float z = Math.Min(zoom, Math.Min((area.Width-8f)/width,(area.Height-8f)/
            Math.Max(1,list.Items.Cast<BranchItem>().Sum(i => i.HeightUnits))));
        int w = PetPlace.Px(width,z), h = 0;
        foreach (BranchItem item in list.Items)
        {
            item.Size = new(w,PetPlace.Px(item.HeightUnits,z));
            h += item.Height;
            if (item.HasDropDownItems) LayoutBranch(item,zoom,area,width>=328 ? width : 215);
        }
        list.Size = new Size(w,h) + list.Padding.Size;
        list.ResumeLayout(true);
    }

    int HeightUnits => detail == null ? 36 : 52;

    internal void UpdateDetail(string title,string subtitle)
    {
        if (detail==null || (title==caption && subtitle==detail)) return;
        caption=title;
        detail=subtitle;
        Text=(title+" · "+subtitle).Replace("&","&&");
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        onCheck=acknowledge!=null && e.Button==MouseButtons.Left && e.X>=Width-Height*40f/52;
        base.OnMouseDown(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        onCheck=false;
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (e.Graphics == null) return;
        string title = detail == null ? Text?.Replace("&&","&") ?? caption : caption;
        Draw(e.Graphics,Size,title,mark,detail,Selected && Enabled,Checked,Enabled,badge,acknowledge!=null && Enabled);
    }

    internal static void Draw(Graphics g,Size size,string title,Mark mark,string? detail,
        bool selected,bool check,bool enabled = true,Func<Pin,Image?>? badge = null,bool canMark = false)
    {
        var state = g.Save();
        int h = detail == null ? 36 : 52;
        float z = size.Height/(float)h, w = size.Width/z;
        g.ScaleTransform(z,z);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var paper = new SolidBrush(MenuSkin.Paper);
        using var mint = new SolidBrush(Color.FromArgb(219,237,222));
        using var accent = new SolidBrush(Color.FromArgb(29,109,99));
        using var muted = new SolidBrush(Color.FromArgb(72,101,93));
        using var rust = new SolidBrush(Color.FromArgb(167,53,24));
        using var pine = new SolidBrush(Color.FromArgb(21,56,55));
        using var line = new Pen(accent.Color,1.9f) { StartCap=LineCap.Round, EndCap=LineCap.Round };
        using var rule = new Pen(Color.FromArgb(224,217,192),.7f);
        using var font = new Font("Segoe UI",13.5f,FontStyle.Bold,GraphicsUnit.Pixel);
        using var small = new Font("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Pixel);
        using var format = new StringFormat { LineAlignment=StringAlignment.Center,
            FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter };
        g.FillRectangle(paper,0,0,w,h);
        if (selected)
        {
            g.FillRectangle(mint,17,2,w-34,h-4);
            g.FillEllipse(mint,5,2,24,h-4);
            g.FillEllipse(mint,w-29,2,24,h-4);
        }
        g.DrawLine(rule,14,h-.5f,w-14,h-.5f);
        float y = h/2f;
        bool toggle = mark == Mark.Toggle;
        var ink = !enabled ? muted : mark == Mark.Exit ? rust : mark==Mark.Link ? accent : pine;
        g.DrawString(title,font,ink,new RectangleF(36,0,w-(toggle || canMark ? 86 : 63),detail==null?h:32),format);
        if (detail != null) g.DrawString(detail,small,muted,new RectangleF(36,25,w-(canMark?80:47),22),format);
        if (canMark)
        {
            g.DrawLine(rule,w-40,9,w-40,h-9);
            g.DrawEllipse(line,w-32,16,20,20);
            g.DrawLines(line,new PointF[]{new(w-27,26),new(w-23,30),new(w-17,22)});
        }
        if (mark == Mark.Branch) g.DrawLines(line,new PointF[]{new(w-20,y-4),new(w-16,y),new(w-20,y+4)});
        if (toggle)
        {
            var track = check ? accent : muted;
            g.FillRectangle(track,w-36,y-8,15,16);
            g.FillEllipse(track,w-44,y-8,16,16);
            g.FillEllipse(track,w-29,y-8,16,16);
            g.FillEllipse(paper,check?w-27:w-42,y-6,12,12);
        }
        g.TranslateTransform(20,y);
        switch (mark)
        {
            case Mark.Seen:
            case Mark.Choice:
                if (check || mark==Mark.Seen)
                {
                    g.FillEllipse(accent,-8,-8,16,16);
                    line.Color = MenuSkin.Paper;
                    g.DrawLines(line,new Point[]{new(-4,0),new(-1,3),new(4,-3)});
                }
                else g.DrawEllipse(line,-5,-5,10,10);
                break;
            case Mark.Link:
                g.DrawLine(line,-5,5,5,-5);
                g.DrawLines(line,new Point[]{new(-3,-5),new(5,-5),new(5,3)});
                break;
            case Mark.Codex:
            case Mark.Claude:
                var image = badge?.Invoke(mark==Mark.Claude ? Pin.Star : Pin.Spiral);
                if (image != null) g.DrawImage(image,-14,-14,28,28);
                else g.FillEllipse(mark==Mark.Claude ? rust : accent,-5,-5,10,10);
                break;
            case Mark.Exit:
                line.Color = rust.Color;
                g.DrawArc(line,-6,-6,12,12,-50,280);
                g.DrawLine(line,0,-8,0,0);
                break;
            case Mark.Branch:
                for (int i=-1;i<=1;i++) g.DrawLine(line,-5,i*4,i==1?1:5,i*4);
                break;
            case Mark.Action:
                g.FillPolygon(rust,new Point[]{new(0,-7),new(2,-2),new(7,0),new(2,2),new(0,7),new(-2,2),new(-7,0),new(-2,-2)});
                break;
            default:
                g.FillEllipse(toggle && check ? accent : muted,-3,-3,6,6);
                break;
        }
        g.Restore(state);
    }
}

internal sealed class PaperRenderer : ToolStripSystemRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var paper = new SolidBrush(MenuSkin.Paper);
        e.Graphics.FillRectangle(paper,e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var line = new Pen(Color.FromArgb(193,184,154));
        e.Graphics.DrawRectangle(line,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
    }
}
