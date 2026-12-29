using System.Drawing.Drawing2D;

namespace Trasto.Pet;

// Each gesture is a short strip of motion followed by a single static hold.
// Times are relative to the same stopwatch as the alert, never to frame count.
internal static class Reactions
{
    static float Jump(float t)=>t is >0 and <1?4*t*(1-t):0;
    static float Ease(float t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}

    internal static Frame Treat(int ms,float alpha)
    {
        float height=8*Jump(ms/300f)+3*Jump((ms-335)/220f);
        return new(6,0,-height,0,0,alpha,Math.Min(32,1120-ms),Accent.Hearts,ms/1120f);
    }

    internal static Frame Offer(Scene scene,int ms,bool reduced)
    {
        int final=scene switch {Scene.Sniff=>2, Scene.Nudge=>6, Scene.Dig=>5, _=>8};
        if(reduced)return ms<9600?new(final,0,0,0,0,1,9600-ms):Story.Sleep;
        if(ms<180)return new(1,0,0,0,0,0,180-ms);
        if(scene==Scene.Dig)
        {
            if(ms<510)return new(3,0,0,0,0,0,510-ms);
            if(ms<970)return new(4,0,0,-(ms-510)/460f,0,0,Math.Min(32,970-ms));
        }
        else if(ms<610)
        {
            // A second glance at the invoice before the price jump.
            if(scene==Scene.Pounce && ms>=480)return new(1,0,0,0,0,0,610-ms);
            return new(2,0,0,0,0,0,scene==Scene.Pounce?480-ms:610-ms);
        }

        int start=scene==Scene.Dig?970:610;
        int length=scene switch {Scene.Pounce=>1350,Scene.Sniff=>760,Scene.Nudge=>850,_=>560};
        int age=ms-start;
        if(age<length)
        {
            float t=age/(float)length;
            float y=scene switch {
                Scene.Pounce=>-11*Jump(age/310f)-3*Jump((age-325)/170f),
                Scene.Dig=>0, // keep the bin on the ground
                _=>-4*Jump(age/290f)
            };
            var effect=scene switch { Scene.Pounce=>Accent.Receipt,Scene.Nudge=>Accent.Ring,
                Scene.Sniff=>Accent.Curious,_=>Accent.None };
            return new(final,0,y,scene==Scene.Dig?t:0,0,Ease(age/170f),Math.Min(32,length-age),effect,t);
        }
        if(ms<10100)return new(final,0,0,0,0,1,10100-ms);
        if(ms<10340)return new(final,0,0,0,0,(10340-ms)/240f,Math.Min(32,10340-ms));
        return ms<10700?new(1,0,0,0,0,0,10700-ms):Story.Sleep;
    }

    internal static void Draw(Graphics g,Frame frame)
    {
        var state=g.Save();
        float t=frame.Phase;
        switch(frame.Accent)
        {
            case Accent.Paws:
                Paw(g,55,225,t*1.28f,-19);
                Paw(g,32,190,(t-.14f)*1.37f,8);
                Paw(g,49,150,(t-.28f)*1.42f,27);
                Heart(g,237,196,(t-.25f)*1.34f,11,1);
                break;
            case Accent.Toss: Toss(g,t);break;
            case Accent.Letter: Letter(g,t);break;
            case Accent.Receipt: Slip(g,t,frame.Y);break;
            case Accent.Hearts:
                Heart(g,226,194,t*1.35f,11,-1);
                Heart(g,82,207,(t-.15f)*1.4f,8,1);
                Heart(g,251,202,(t-.34f)*1.55f,7,1);
                break;
            case Accent.Ring:
            case Accent.Curious:
                Rays(g,t,frame.Accent==Accent.Ring);
                break;
        }
        g.Restore(state);
    }

    static void Paw(Graphics g,float x,float y,float p,float tilt)
    {
        if(p is <=.035f or >=.94f) return;
        var state=g.Save();
        g.TranslateTransform(x,y);
        g.RotateTransform(tilt);
        float size=Ease(p*5)*Ease((1-p)*3);
        g.ScaleTransform(size,size);
        using var sand=new SolidBrush(Color.FromArgb(255,195,115));
        using var border=new Pen(Color.FromArgb(126,65,41),1.5f);
        void Pad(float left,float top,float w,float h)
        {
            g.FillEllipse(sand,left,top,w,h);
            g.DrawEllipse(border,left,top,w,h);
        }
        Pad(-7,-1,14,10);
        Pad(-11,-7,5,6);
        Pad(-5,-11,5,7);
        Pad(2,-11,5,7);
        Pad(8,-7,5,6);
        g.Restore(state);
    }

    static void Letter(Graphics g,float t)
    {
        float p=Ease(t);
        float size=Ease(t*5)*Ease((1-t)*4);
        if(size<.02f)return;
        g.TranslateTransform(262-67*p,206-44*p-45*Jump(p));
        g.RotateTransform(20-36*p);
        g.ScaleTransform(size,size);
        using var paper=new SolidBrush(Color.FromArgb(255,230,182));
        using var seam=new Pen(Color.FromArgb(152,72,46),1.5f){LineJoin=LineJoin.Round};
        using var seal=new SolidBrush(Color.FromArgb(190,55,31));
        g.FillRectangle(paper,-15,-10,30,20);
        g.DrawRectangle(seam,-15,-10,30,20);
        g.DrawLines(seam,new Point[]{new(-15,-10),new(0,2),new(15,-10)});
        g.FillEllipse(seal,-3,-1,6,6);
    }

    static void Heart(Graphics g,float x,float y,float p,float size,int side)
    {
        if(p is <=0 or >=1)return;
        var state=g.Save();
        float r=size*Ease(p*5)*Ease((1-p)*4);
        g.TranslateTransform(x+side*7*MathF.Sin(2*MathF.PI*p),y-58*p);
        g.RotateTransform(side*(14-30*p));
        g.ScaleTransform(r/10,r/10);
        using var shape=new GraphicsPath();
        shape.AddBezier(0,9,-18,-2,-7,-15,0,-6);
        shape.AddBezier(0,-6,7,-15,18,-2,0,9);
        shape.CloseFigure();
        using var trim=new Pen(Color.FromArgb(255,235,191),2.6f){LineJoin=LineJoin.Round};
        using var fill=new LinearGradientBrush(new Point(0,-9),new Point(0,10),
            Color.FromArgb(255,117,91),Color.FromArgb(177,38,33));
        g.DrawPath(trim,shape);
        g.FillPath(fill,shape);
        g.FillEllipse(Brushes.Bisque,-6,-6,3,3);
        g.Restore(state);
    }

    static void Rays(Graphics g,float t,bool ring)
    {
        using var rim=new Pen(Color.FromArgb(122,63,26),5){StartCap=LineCap.Round,EndCap=LineCap.Round};
        using var light=new Pen(Color.FromArgb(255,211,97),3){StartCap=LineCap.Round,EndCap=LineCap.Round};
        for(int i=0;i<3;i++)
        {
            float p=(t-i*.11f)*1.3f;
            if(p is <=0 or >=1)continue;
            float power=Jump(p);
            if(ring)
            {
                float radius=10+p*24;
                foreach(var pen in new[]{rim,light})
                    g.DrawArc(pen,211-radius,164-radius,2*radius,2*radius,-12-25*power,50*power);
            }
            else
            {
                float x=220+7*i,y=159+10*i;
                foreach(var pen in new[]{rim,light})
                    g.DrawLine(pen,x,y,x+(7+3*i)*power,y-(13-6*i)*power);
            }
        }
    }

    // Printed paper falls from the roll, swings once, then curls back up.
    static void Slip(Graphics g,float t,float y)
    {
        float length=Ease(t*2.7f)*Ease((1-t)*3.3f);
        if(length<.025f)return;
        PointF At(float s,float offset)
        {
            float sway=6*MathF.Sin(t*10+s*3)*s;
            // The first bend tucks under the felt roll. Fan the paper out
            // along the local normal instead of pinching it to a point.
            float bend=1.04f-1.42f*s;
            return new(199+MathF.Cos(bend)*offset+45*MathF.Sin(s*1.95f)+sway,
                216+y+62*s-5*MathF.Sin(s*4.4f)-MathF.Sin(bend)*offset);
        }
        var edge=new PointF[34];
        for(int i=0;i<=16;i++){float u=i*length/16;edge[i]=At(u,-10);edge[33-i]=At(u,10);}
        using var paper=new LinearGradientBrush(new Point(0,210),new Point(0,285),
            Color.FromArgb(206,139,92),Color.FromArgb(255,237,201));
        using var ink=new Pen(Color.FromArgb(147,82,55),1.25f)
            {StartCap=LineCap.Round,EndCap=LineCap.Round};
        using var border=new Pen(Color.FromArgb(225,175,127),.9f);
        using var shine=new Pen(Color.FromArgb(162,255,248,213),1.2f);
        using var red=new Pen(Color.FromArgb(189,57,38),2.5f);
        g.FillPolygon(paper,edge);
        g.DrawPolygon(border,edge);
        for(int i=1;i<=16;i++)g.DrawLine(shine,At((i-1)*length/16,9),At(i*length/16,9));
        for(int i=0;i<9;i++)
        {
            float s=.18f+i*.091f;
            if(s>=length-.03f)break;
            g.DrawLine(i==8?red:ink,At(s,-6),At(s,i%3==2?2:6));
        }
    }

    // The slip folds in flight. Its landing is occluded by the existing bin.
    static void Toss(Graphics g,float t)
    {
        float x=236-85*t,y=180+45*t-83*Jump(t);
        float fold=Ease((t-.05f)*2.1f);
        g.TranslateTransform(x,y);
        g.RotateTransform(20+405*t);
        float w=12-4*fold,h=18-10*fold;
        PointF[] edge=[new(-w,-h),new(-2,-h+3*fold),new(w,-h),new(w-2*fold,1),
            new(w,h-3*fold),new(2,h),new(-w,h-2*fold),new(-w+3*fold,0)];
        using var paper=new SolidBrush(Color.FromArgb(255,236,190));
        using var ink=new Pen(Color.FromArgb(144,80,54),1.3f){LineJoin=LineJoin.Round};
        using var stamp=new Pen(Color.FromArgb(193,50,37),2.7f);
        g.FillPolygon(paper,edge);
        g.DrawPolygon(ink,edge);
        g.DrawLine(stamp,-w*.58f,-h*.5f,w*.6f,-h*.45f);
        g.DrawLine(ink,-w*.6f,0,w*.5f,fold*3);
        g.DrawLine(ink,-w*.6f,h*.43f,w*.24f,h*.43f);
    }
}
