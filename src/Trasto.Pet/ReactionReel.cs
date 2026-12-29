using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Trasto.Lens;

namespace Trasto.Pet;

// Local, synthetic preview. No window, hooks, user data, connector or network.
// We shorten the static reading pauses, never the animation itself.
internal static class ReactionReel
{
    internal static void Render(string directory)
    {
        Directory.CreateDirectory(directory);
        const int w=720,h=800;
        using var painter=new Painter(2);
        using var frame=new Bitmap(painter.Size.Width,painter.Size.Height,PixelFormat.Format32bppPArgb);
        using var fg=Graphics.FromImage(frame);
        using var canvas=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(canvas);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using var bg=new LinearGradientBrush(new Rectangle(0,0,w,h),Color.FromArgb(13,42,51),Color.FromArgb(29,88,80),72f);
        using var dot=new SolidBrush(Color.FromArgb(30,228,237,193));
        using var gold=new SolidBrush(Color.FromArgb(255,209,127));
        using var ivory=new SolidBrush(Color.FromArgb(255,247,221));
        using var muted=new SolidBrush(Color.FromArgb(182,217,204));
        using var title=new Font("Segoe UI",34,FontStyle.Bold,GraphicsUnit.Pixel);
        using var text=new Font("Segoe UI",21,FontStyle.Bold,GraphicsUnit.Pixel);
        using var center=new StringFormat{Alignment=StringAlignment.Center};
        using var cardBg=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        using(var fixedArt=Graphics.FromImage(cardBg))
        {
            fixedArt.SmoothingMode=SmoothingMode.AntiAlias;
            fixedArt.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            fixedArt.FillRectangle(bg,0,0,w,h);
            for(int y=120;y<h-68;y+=32)
                for(int x=8;x<w;x+=32)fixedArt.FillEllipse(dot,x,y,3,3);
            fixedArt.DrawString("Trasto",title,ivory,70,37);
            for(int i=0;i<4;i++)
            {
                float x=i%2==0?95+20*i:640-i*17,y=405+55*i,r=i%3==0?9:5;
                fixedArt.FillPolygon(gold,new PointF[]{new(x,y-r*1.5f),new(x+r*.26f,y-r*.25f),new(x+r,y),
                    new(x+r*.26f,y+r*.25f),new(x,y+r*1.5f),new(x-r*.26f,y+r*.25f),new(x-r,y),new(x-r*.26f,y-r*.25f)});
            }
        }
        var annual=new Quote(0,0,0,false,"note","acorn.example","plans",null,"annual");
        var coffee=Story.Caption(Scene.Coffee);
        var mail=new Card("NIGHT SHIFT   ·   08:15","One test still fails.","The login tests recovered.");
        var treat=new Card("THE RERUN","All 40 tests passed!","I saved you a cookie.");
        string[] labels=["The night shift","A closer look","The small print","Back in the bin","A little treat"];
        for(int i=0;i<540;i++)
        {
            int ms=i*1000/30;
            int chapter=ms switch {<4200=>0,<7850=>1,<12100=>2,<13600=>3,_=>4};
            (Scene scene,int time,Card card,Pin pin)=chapter switch
            {
                0 when ms<760=>(Scene.Nap,0,default,Pin.None),
                0 when ms<1100=>(Scene.Peek,0,default,Pin.Star),
                0=>(Scene.AgentEvent,ms-1100+(ms>=3800?3800:0),mail,Pin.Star),
                1=>(Scene.Sniff,ms-4200+(ms>=7480?6820:0),Offers.Caption(annual),Pin.None),
                2=>(Scene.Pounce,ms-7850,coffee,Pin.None),
                3=>(Scene.Tidy,ms-12100,default,Pin.None),
                _=>(Scene.GoodNews,ms-13600+(ms>=17100?3000:0),treat,Pin.None)
            };
            var f=Story.At(scene,time,false);
            painter.Paint(fg,f,card,pin);
            g.DrawImageUnscaled(cardBg,0,0);
            g.DrawImageUnscaled(frame,60,117);
            for(int j=0;j<5;j++)g.FillEllipse(j==chapter?gold:dot,518+29*j,56,13,13);
            g.DrawString(labels[chapter],text,muted,360,737,center);
            g.Flush();
            canvas.Save(Path.Combine(directory,$"frame-{i:000}.png"),ImageFormat.Png);
        }
    }
}
