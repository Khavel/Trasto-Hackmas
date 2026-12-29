using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Trasto.Pet;

internal enum PetRow { Greeting, Guard, Chats, Lookout, Report, Privacy, Bin, Options, Sleep }

// Keep the native menu's focus, keyboard navigation, dismiss and submenu behavior.
// The same row artwork is used by the windowless preview.
internal sealed class PetItem : ToolStripMenuItem
{
    readonly PetRow row;
    internal PetItem(PetRow row, string label, Action? execute = null) : base(label)
    {
        this.row = row;
        AutoSize = false;
        Padding = Margin = Padding.Empty;
        if (execute != null) Click += (_,_) => execute();
        ResizeFor(1);
    }

    internal void ResizeFor(float zoom) => Size = new Size((int)Math.Round(MenuSkin.Width*zoom),
        (int)Math.Round(MenuSkin.Height(row)*zoom));

    protected override void OnPaint(PaintEventArgs e)
    {
        if (e.Graphics != null) MenuSkin.Draw(e.Graphics,row,Text ?? "",Size,Selected && Enabled,Checked);
    }
}

internal static class MenuSkin
{
    internal const int Width = 252;
    internal static int Height(PetRow row) => row == PetRow.Greeting ? 62 : 38;
    internal static Size SizeFor(float zoom) => new((int)Math.Round(Width * zoom),
        Enum.GetValues<PetRow>().Sum(r => (int)Math.Round(Height(r) * zoom)));
    internal static readonly Color Paper = Color.FromArgb(255,247,226);
    static readonly Color Pine = Color.FromArgb(21,56,55);
    static readonly Color Cinnamon = Color.FromArgb(167,53,24);
    static readonly Color Peach = Color.FromArgb(255,184,111);
    static readonly Color Teal = Color.FromArgb(29,109,99);

    internal static void Draw(Graphics g, PetRow row, string text, Size size, bool selected, bool check)
    {
        var before = g.Save();
        int h = Height(row);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform((float)size.Width/Width, (float)size.Height/h);
        using var paper = new SolidBrush(Paper);
        using var pine = new SolidBrush(Pine);
        using var peach = new SolidBrush(Peach);
        using var ink = new SolidBrush(Cinnamon);
        using var mint = new SolidBrush(Color.FromArgb(219,237,222));
        using var font = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel);
        using var small = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel);
        using var format = new StringFormat { LineAlignment=StringAlignment.Center, FormatFlags=StringFormatFlags.NoWrap,
            Trimming=StringTrimming.EllipsisCharacter };
        using var line = new Pen(Teal,1.8f) { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round };
        g.FillRectangle(row == PetRow.Greeting ? pine : paper,0,0,Width,h);
        if (row == PetRow.Greeting)
        {
            using var big = new Font("Segoe UI",19,FontStyle.Bold,GraphicsUnit.Pixel);
            g.DrawString(text,big,paper,54,19,format);
            g.DrawString(Ui.Invitation,small,peach,55,41,format);
            g.FillEllipse(peach,19,29,21,15);
            foreach (var (x,y) in new[]{ (12,24),(20,17),(30,16),(39,22) }) g.FillEllipse(peach,x,y,7,10);
            g.FillEllipse(selected ? paper : peach,206,15,32,32);
            g.FillPolygon(pine,new Point[]{new(218,23),new(218,39),new(230,31)});
            g.Restore(before);
            return;
        }

        if (selected)
        {
            g.FillRectangle(mint,12,2,Width-24,h-4);
            g.FillEllipse(mint,5,2,14,h-4);
            g.FillEllipse(mint,Width-19,2,14,h-4);
        }
        var parts = text.Split(" · ",2);
        g.DrawString(parts[0],font,pine,new RectangleF(44,0,151,h),format);
        if (row is PetRow.Options or PetRow.Chats or PetRow.Guard or PetRow.Lookout)
            g.DrawLines(line,new Point[]{new(229,15),new(233,19),new(229,23)});
        if ((row is PetRow.Guard or PetRow.Chats or PetRow.Lookout) && parts.Length == 2)
        {
            g.FillEllipse(row!=PetRow.Chats && parts[1]!="0" ? ink : pine,193,8,22,22);
            using var center = new StringFormat { LineAlignment=StringAlignment.Center, Alignment=StringAlignment.Center };
            g.DrawString(parts[1],small,paper,204,19,center);
        }
        if (row == PetRow.Report && parts.Length == 2)
        {
            bool ok = parts[1] == Ui.AllPassed;
            string status = ok ? Ui.Green : parts[1];
            using var right = new StringFormat { LineAlignment=StringAlignment.Center, Alignment=StringAlignment.Far,
                FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(status,small,ok ? pine : ink,new RectangleF(151,0,85,h),right);
        }
        if (row == PetRow.Privacy)
        {
            using var track = new SolidBrush(check ? Teal : Color.FromArgb(137,144,133));
            g.FillRectangle(track,210,10,17,18);
            g.FillEllipse(track,201,10,18,18);
            g.FillEllipse(track,218,10,18,18);
            g.FillEllipse(paper,check?220:203,12,14,14);
        }
        var icon = g.Save();
        g.TranslateTransform(24,19);
        if (row is PetRow.Bin or PetRow.Sleep) line.Color=Cinnamon;
        switch (row)
        {
            case PetRow.Lookout:
                g.DrawEllipse(line,-8,-8,12,12);
                g.DrawLine(line,2,2,8,8);
                g.DrawArc(line,-5,-5,6,6,182,76);
                break;
            case PetRow.Guard:
                g.DrawEllipse(line,-8,-8,16,16);
                g.DrawLines(line,new Point[]{new(0,-5),new(0,0),new(4,3)});
                break;
            case PetRow.Chats:
                g.DrawLines(line,new Point[]{new(-8,-6),new(8,-6),new(8,4),new(-2,4),new(-6,8),new(-6,4),new(-8,4),new(-8,-6)});
                foreach (int i in new[]{-4,0,4}) g.FillEllipse(pine,i-1,-2,2,2);
                break;
            case PetRow.Report:
                g.DrawRectangle(line,-6,-8,12,16);
                g.DrawLines(line,new Point[]{new(-3,0),new(-1,2),new(3,-2)});
                break;
            case PetRow.Privacy:
                g.DrawArc(line,-9,-11,18,13,12,156);
                for (int i=-1;i<=1;i++) g.DrawLine(line,i*5,1,i*7,5);
                break;
            case PetRow.Bin:
                g.DrawLines(line,new Point[]{new(-6,-4),new(-5,7),new(5,7),new(6,-4)});
                g.DrawLine(line,-8,-5,8,-5);
                g.DrawLine(line,-2,-8,2,-8);
                g.DrawLine(line,-2,-1,-2,4);
                g.DrawLine(line,2,-1,2,4);
                break;
            case PetRow.Options:
                for (int i=-1;i<=1;i++)
                {
                    int x=i==0 ? 3 : -3;
                    g.DrawLine(line,-8,i*6,8,i*6);
                    g.FillEllipse(pine,x-2.5f,i*6-2.5f,5,5);
                }
                break;
            case PetRow.Sleep:
                g.DrawArc(line,-7,-7,14,14,5,253);
                g.DrawArc(line,-2,-11,12,12,65,112);
                g.FillEllipse(ink,4,-7,3,3);
                break;
        }
        g.Restore(icon);
        g.Restore(before);
    }
}
