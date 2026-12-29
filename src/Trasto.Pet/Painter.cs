using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace Trasto.Pet;

internal sealed class Painter : IDisposable
{
    internal const int Width = 300, Height = 296;
    // Coordinates in the two event atlases. Each pose has a floor anchor and an ear pin.
    // The bin rim and the paws are aligned across frames. No runtime mesh, physics or GPU loop.
    readonly record struct Cut(bool Pocket, int X, int Y, int R, int B, int Centre, int PinX, int PinY, float Unit);
    static readonly Cut[] Cells =
    [
        new(true,  14,  56,  614,  553,313, 373, 104,.244f),  // single-tail sleep
        new(true, 641,  56, 1241,  553,940,1000, 104,.244f),  // aligned wink
        new(true,  31, 634,  591, 1235,316, 415, 673,.261f),  // magnifier
        new(false, 50,  15,  549,  615,338, 431,  75,.254f),  // bin
        new(false,727,   0, 1136,  615,917,   0,   0,.259f),  // upside down
        new(false, 26, 628,  603, 1246,328, 385, 664,.254f),  // found it
        new(false,634, 628, 1184, 1246,962,1020, 666,.254f),  // polvorón
        new(false, 26, 628,  603, 1246,328, 385, 664,.254f),  // back out
        new(true, 647, 635, 1220, 1236,941,1014, 673,.260f)   // warning
    ];
    readonly Bitmap spiral, star;
    readonly Bitmap[] poses = new Bitmap[Cells.Length];
    readonly float scale;
    internal Size Size { get; }
    internal Image Badge(Pin pin) => pin == Pin.Spiral ? spiral : star;
    internal static bool PersonalPins => typeof(Painter).Assembly.GetManifestResourceInfo("Spiral.png") != null;
    static Stream Resource(string name) => typeof(Painter).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidDataException("Missing Trasto artwork.");

    internal Painter(float scale)
    {
        this.scale = scale;
        Size = new((int)Math.Ceiling(Width * scale), (int)Math.Ceiling(Height * scale));
        using var sample = new ImageAttributes();
        sample.SetColorMatrix(new ColorMatrix { Matrix33=1.025f, Matrix43=-.025f });
        if (PersonalPins)
        {
            using var detailSource = Resource("Details.png");
            using var details = new Bitmap(detailSource);
            using var spiralSource = Resource("Spiral.png");
            using var knot = new Bitmap(spiralSource);
            if (details.Width != 2172 || details.Height != 724) throw new InvalidDataException("Unexpected badge sheet.");
            spiral = Charm(knot,new Rectangle(0,0,knot.Width,knot.Height),32,0,sample);
            star = Charm(details,new Rectangle(724,0,724,724),34,-9,sample);
        }
        else
        {
            spiral = Enamel(Pin.Spiral);
            star = Enamel(Pin.Star);
        }
        foreach (bool pocket in new[] {true,false})
        {
            using var source = Resource(pocket ? "Pocket.png" : "Shift.png");
            using var sheet = new Bitmap(source);
            if (sheet.Width != 1254 || sheet.Height != 1254) throw new InvalidDataException("Unexpected Trasto atlas.");
            for (int i = 0; i < Cells.Length; i++)
            {
                var c = Cells[i];
                if (c.Pocket != pocket) continue;
                if (i == 7) { poses[i] = poses[5]; continue; }
                int w = c.R - c.X, h = c.B - c.Y;
                var bmp = new Bitmap((int)Math.Round(w * c.Unit * scale), (int)Math.Round(h * c.Unit * scale),
                    PixelFormat.Format32bppPArgb);
                using var g = Graphics.FromImage(bmp);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(sheet, new Rectangle(0,0,bmp.Width,bmp.Height), c.X,c.Y,w,h, GraphicsUnit.Pixel, sample);
                poses[i] = bmp;
            }
        }
    }

    Bitmap Charm(Image sheet, Rectangle crop, float size, float angle, ImageAttributes sample)
    {
        int side = (int)Math.Ceiling(size * scale);
        var result = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TranslateTransform(side/2f,side/2f);
        g.RotateTransform(angle);
        int d = (int)Math.Round(side * .88f);
        g.DrawImage(sheet,new Rectangle(-d/2,-d/2,d,d),crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel,sample);
        return result;
    }

    // Public build uses our own little enamel pin shapes, no vendor marks.
    Bitmap Enamel(Pin pin)
    {
        int side = (int)Math.Ceiling(32 * scale);
        var result = new Bitmap(side,side,PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(side/32f,side/32f);
        using var shape = new GraphicsPath();
        bool cool = pin == Pin.Spiral;
        if (!cool)
        {
            var points = Enumerable.Range(0,20).Select(i =>
            {
                var theta = i * MathF.PI / 10 - .11f;
                float r = i%2 == 0 ? 13 : 7;
                return new PointF(16 + r*MathF.Cos(theta),15 + r*MathF.Sin(theta));
            }).ToArray();
            shape.AddPolygon(points);
        }
        else
        {
            shape.AddLines(Enumerable.Range(0,81).Select(i =>
            {
                float u=i/80f, t=-.2f+3.46f*u*MathF.PI, r=.9f+11.8f*u;
                return new PointF(15.7f+r*MathF.Cos(t),16.6f+r*MathF.Sin(t));
            }).ToArray());
        }
        using var shine = new LinearGradientBrush(new Point(7,3),new Point(19,26),
            cool ? Color.FromArgb(146,241,255) : Color.FromArgb(255,215,119),
            cool ? Color.FromArgb(37,103,179) : Color.FromArgb(210,66,21));
        using var shadow = new Pen(cool ? Color.FromArgb(26,60,78) : Color.FromArgb(114,39,14),cool?5.8f:2.1f)
            { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round };
        using var edge = new Pen(Color.FromArgb(254,226,169),cool?5.5f:1.55f)
            { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round };
        using var fill = new Pen(shine,3.8f) { StartCap=LineCap.Round,EndCap=LineCap.Round };
        g.TranslateTransform(0,1.3f);
        g.DrawPath(shadow,shape);
        g.TranslateTransform(0,-1.3f);
        g.DrawPath(edge,shape);
        if (cool) g.DrawPath(fill,shape);
        else g.FillPath(shine,shape);
        g.FillEllipse(Brushes.FloralWhite,cool?12:10,cool?5.3f:6,2.4f,1.5f);
        return result;
    }

    static GraphicsPath Round(float x, float y, float w, float h, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x+w-d, y, d, d, 270, 90);
        path.AddArc(x+w-d, y+h-d, d, d, 0, 90);
        path.AddArc(x, y+h-d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    internal void Paint(Graphics g, Frame f, Card card, Pin pin, bool backdropOnly = false)
    {
        g.ResetTransform();
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(scale, scale);
        using (var shade = new SolidBrush(Color.FromArgb(25, 30, 16, 27)))
            for (int i = 0; i < 4; i++)
                g.FillEllipse(shade, 81 + i*7, 279 + i, 138 - i*14, 14 - 2*i);
        // Ink and paper belong to the click-through backdrop, never the pet hit mask.
        if (f.Accent!=Accent.None) Reactions.Draw(g,f);
        if (!backdropOnly) DrawPet(g, f, pin);
        DrawEffects(g, backdropOnly ? f with { Alpha = 0 } : f, card);
    }

    internal void PaintBubble(Graphics g, Card card, float alpha, bool below)
    {
        g.ResetTransform();
        g.Clear(Color.Transparent);
        g.ScaleTransform(scale,scale);
        Bubble(g,card,alpha,below);
        g.ResetTransform();
        g.Flush(FlushIntention.Sync);
    }

    internal void PaintPet(Graphics g, Frame f, Pin pin)
    {
        g.ResetTransform();
        g.Clear(Color.Transparent);
        DrawPet(g,f,pin);
        g.ResetTransform();
        g.Flush(FlushIntention.Sync);
    }

    void DrawPet(Graphics g, Frame f, Pin pin)
    {
        var pose = poses[f.Pose];
        var cell = Cells[f.Pose];
        double origin = Width * .5 - (cell.Centre - cell.X) * cell.Unit;
        int x = (int)Math.Round((origin + f.X) * scale);
        int y = (int)Math.Round((287 + f.Y + (f.Pose >= 6 ? 1 : 0)) * scale - pose.Height);
        g.ResetTransform();
        g.DrawImageUnscaled(pose, x, y);
        g.ScaleTransform(scale, scale);
        var c = cell;
        if (pin != Pin.None && c.PinX > 0)
        {
            float unit = c.Unit;
            var charm = pin == Pin.Spiral ? spiral : star;
            g.ResetTransform();
            g.DrawImageUnscaled(charm,x+(int)Math.Round((c.PinX-c.X)*unit*scale)-charm.Width/2,
                y+(int)Math.Round((c.PinY-c.Y)*unit*scale)-charm.Height/2);
            g.ScaleTransform(scale,scale);
        }
        if(f.PermissionBadge)
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            // Small lacquered tag on the lower right, away from the pin and face.
            using var shade=new SolidBrush(Color.FromArgb(95,55,26,13));
            using var rim=new SolidBrush(Color.FromArgb(255,244,208));
            using var face=new LinearGradientBrush(new Point(212,235),new Point(212,273),
                Color.FromArgb(255,202,67),Color.FromArgb(255,133,33));
            using var ink=new SolidBrush(Color.FromArgb(66,36,23));
            using var shine=new Pen(Color.FromArgb(215,255,248,203),2.1f);
            g.FillEllipse(shade,192,237,42,42);
            g.FillEllipse(rim,191,233,42,42);
            g.FillEllipse(face,194,236,36,36);
            g.DrawArc(shine,197,239,30,30,205,60);
            using var bar=Round(209,243,6,14,3);
            g.FillPath(ink,bar);
            g.FillEllipse(ink,209,259,6,6);
        }
    }

    static void DrawEffects(Graphics g, Frame f, Card card)
    {
        if (f.Spark != 0)
        {
            bool crumbs = f.Spark < 0;
            for (int i = 0; i < 5; i++)
            {
                float p = Math.Abs(f.Spark) * 1.55f - i * .135f;
                if (p is <= 0 or >= 1) continue;
                float px = crumbs ? 139 + (i%2 == 0 ? 1 : -1)*(42 + p*39) : 64 + i*12;
                float py = crumbs ? 235 - 55 * 4*p*(1-p) : 163 - 28*p - (i%2)*15;
                float r = MathF.Sin(p * MathF.PI) * (i%2 == 0 ? 6 : 4);
                using var gold = new SolidBrush(i % 2 == 0 ? Color.FromArgb(255,188,59) : Color.FromArgb(255,233,174));
                g.FillPolygon(gold, new PointF[] {new(px,py-r*1.35f),new(px+r*.27f,py-r*.27f),
                    new(px+r,py),new(px+r*.27f,py+r*.27f),new(px,py+r*1.35f),
                    new(px-r*.27f,py+r*.27f),new(px-r,py),new(px-r*.27f,py-r*.27f)});
            }
        }
        if (f.Z > 0)
        {
            for (int i = 0; i < 3; i++)
            {
                float p = f.Z*1.65f-i*.3f;
                if (p is <= 0 or >= 1) continue;
                using var font = new Font("Segoe UI", 13+8*p, FontStyle.Bold, GraphicsUnit.Pixel);
                using var pen = new SolidBrush(Color.FromArgb((int)(255*MathF.Sin(p*MathF.PI)),255,215,132));
                g.DrawString("z",font,pen,97-28*p,162-44*p);
            }
        }
        if (f.Alpha > 0) Bubble(g, card, f.Alpha);
        g.ResetTransform();
        g.Flush(FlushIntention.Sync);
    }

    static void Bubble(Graphics g, Card card, float alpha, bool below = false)
    {
        g.TranslateTransform(0, below ? 12 : 9 * (1 - alpha));
        int a = (int)(alpha * 255);
        using var shadow = new SolidBrush(Color.FromArgb(a/5,19,30,34));
        using var ink = new SolidBrush(Color.FromArgb(a,23,55,54));
        using var paper = new SolidBrush(Color.FromArgb(a,255,247,225));
        using var stamp = new SolidBrush(Color.FromArgb(a,172,54,24));
        using var border = new Pen(Color.FromArgb(a, 231,200,154), 1);
        using var back = Round(7,8,286,95,21);
        using var face = Round(7,4,286,95,21);
        g.FillPath(shadow, back);
        g.FillPath(paper, face);
        g.DrawPath(border, face);
        g.FillPolygon(paper, below ? new Point[] {new(116,7),new(126,-8),new(144,7)}
            : new Point[] {new(116,96),new(126,111),new(144,96)});
        using var label = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var title = new Font("Segoe UI", 17.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var body = new Font("Segoe UI", 16, FontStyle.Regular, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        string Fit(string text, Font font, float width, string suffix = "")
        {
            if (g.MeasureString(text + suffix, font).Width <= width) return text + suffix;
            var parts = StringInfo.ParseCombiningCharacters(text);
            int l = 0, h = parts.Length - 1;
            while (l < h)
            {
                int n = (l+h+1)/2;
                if (g.MeasureString(text[..parts[n]] + "…" + suffix, font).Width <= width) l=n;
                else h=n-1;
            }
            if (h < 0) return suffix;
            var head = text[..parts[l]].TrimEnd();
            int space = head.LastIndexOf(' ');
            if (space > head.Length * .72 && text[parts[l]] != ' ') head = head[..space];
            return head + "…" + suffix;
        }
        int split = card.Title.LastIndexOf("   ·   ",StringComparison.Ordinal);
        string heading = split > 0 ? Fit(card.Title[..split], label, 225, card.Title[split..])
            : Fit(card.Title, label, 225);
        g.DrawString(heading, label, stamp, 150, 23, center);
        // An ellipsis can turn a monthly renewal into an ambiguous amount.
        string main=card.First.Contains('€') && card.First.Contains('→') && g.MeasureString(card.First,title).Width>258
            ? Ui.Pick("Check the renewal","Revisa la renovación") : card.First;
        g.DrawString(Fit(main, title, 258), title, ink, 150, 48, center);
        g.DrawString(Fit(card.Last, body, 259), body, ink, 150, 72, center);
        g.FillEllipse(stamp,23,20,5,5);
        if (card.Play)
        {
            g.FillEllipse(stamp,259,12,22,22);
            using var cream = new SolidBrush(Color.FromArgb(a,255,248,222));
            g.FillPolygon(cream,new Point[]{new(267,17),new(267,29),new(276,23)});
        }
        else if (!card.Link) g.FillEllipse(stamp,272,20,5,5);
        else
        {
            using var arrow = new Pen(Color.FromArgb(a,39,92,168),1.8f);
            g.DrawLine(arrow,267,28,277,18);
            g.DrawLines(arrow, new Point[] { new(269,18),new(277,18),new(277,26) });
        }
    }

    public void Dispose()
    {
        foreach (var pose in poses.Distinct()) pose.Dispose();
        star.Dispose();
        spiral.Dispose();
    }
}
