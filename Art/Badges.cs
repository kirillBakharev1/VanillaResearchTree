// Original vector artwork for the era headings. Coordinates are in a 32-unit square.
// Compile on Windows using the .NET Framework compiler and System.Drawing.dll.
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

partial class Badges
{
    static Graphics g;
    const int White=0xffffff, Hole=-1;
    static Color C(int rgb) { return rgb==Hole ? Color.FromArgb(0,255,255,255) : Color.FromArgb(unchecked((int)0xff000000)|rgb); }
    static PointF[] Points(float[] pairs)
    {
        return Enumerable.Range(0,pairs.Length/2).Select(i=>new PointF(pairs[2*i],pairs[2*i+1])).ToArray();
    }
    static void P(int color,params float[] xy)
    {
        using (var b=new SolidBrush(C(color))) g.FillPolygon(b,Points(xy));
    }
    static void L(int color,float w,params float[] xy)
    {
        using (var p=new Pen(C(color),w))
        {
            p.LineJoin=LineJoin.Round; p.StartCap=LineCap.Round; p.EndCap=LineCap.Round;
            g.DrawLines(p,Points(xy));
        }
    }
    static void E(int color,float x,float y,float a,float b)
    {
        using (var brush=new SolidBrush(C(color))) g.FillEllipse(brush,x-a,y-b,2*a,2*b);
    }
    static void Orb(int color,float r) { E(color,16,16,r,r); }
    // The alpha channel is the design. Era colours come from the UI.
    static void Fire()
    {
        using (var path = new GraphicsPath())
        {
            path.StartFigure();
            path.AddBezier(15,2,16,10,8,10,8,16);
            path.AddBezier(8,16,8,20,11,22,14,22);
            path.AddBezier(14,22,10,18,16,16,16,12);
            path.AddBezier(16,12,17,15,22,16,18,22);
            path.AddBezier(18,22,21,22,24,19,24,15);
            path.AddBezier(24,15,24,12,23,10,21,8);
            path.AddBezier(21,8,21,10,20,11,19.5f,11);
            path.AddBezier(19.5f,11,20,7,18,4,15,2);
            path.CloseFigure();
            g.FillPath(Brushes.White,path);
        }
        L(White,2.7f,5,23,27,29);
        L(White,2.7f,5,29,27,23);
    }
    static void Anvil()
    {
        P(White,2,9,12,9,12,7,30,7,30,13,26,14,22,17,21,21,25,24,26,24,26,27,9,27,9,24,11,24,14,21,13,17,10,15,6,14,3,12);
        L(Hole,1.9f,11,13,25,13);
    }
    static void Gear()
    {
        for(int i=0;i<8;i++)
        {
            var save=g.Save(); g.TranslateTransform(16,16); g.RotateTransform(i*45);
            P(White,-3,-9,-2.4f,-14,2.4f,-14,3,-9);
            g.Restore(save);
        }
        Orb(White,10.8f); Orb(Hole,5);
    }
    static void Rocket()
    {
        using(var path=new GraphicsPath())
        {
            path.AddBezier(8,17,14,7,20,3,29,3);
            path.AddBezier(29,3,29,12,25,18,15,24);
            path.CloseFigure(); g.FillPath(Brushes.White,path);
        }
        P(White,4,13,14,11,9,18,2,18);
        P(White,14,30,14,23,21,18,19,28);
        P(White,7,21,11,25,3,29);
        E(Hole,20,12,3.3f,3.3f);
    }
    static void Atom()
    {
        for(int i=0;i<3;i++)
        {
            var state=g.Save();
            g.TranslateTransform(16,16); g.RotateTransform(60*i);
            using(var p=new Pen(Color.White,2.05f)) g.DrawEllipse(p,-14,-5,28,10);
            g.Restore(state);
        }
        Orb(White,2.35f);
    }
    static void Eye()
    {
        P(White,1,16,16,4,31,16,16,28);
        Orb(Hole,7); Orb(White,3.6f);
    }
    static void Shard()
    {
        P(White,5,21,11,7,24,2,27,15,14,30);
        L(Hole,2,24,2,14,14,14,30);
        L(Hole,2,14,14,5,21);
        L(Hole,2,14,14,27,15);
    }
    static void VoidPortal()
    {
        for(int i=0;i<4;i++)
        {
            var state=g.Save(); g.TranslateTransform(16,16); g.RotateTransform(i*90);
            P(White,-14,2,-13,-5,-9,-11,-4,-14,3,-14,-5,-9,-7,-4,-6,1);
            g.Restore(state);
        }
        Orb(White,3.2f);
    }
    static void Paw()
    {
        for(int i=0;i<4;i++) E(White,5.5f+i*7,(i==0||i==3)?13:8,2.8f,4);
        P(White,6,25,12,16,16,14,20,16,26,25,24,28,20,28,16,26,12,28,8,28);
    }
    static void Book()
    {
        P(White,2,5,9,5,14.5f,8,14.5f,27,9,24,2,24);
        P(White,30,5,23,5,17.5f,8,17.5f,27,23,24,30,24);
    }
    static void Main(string[] args)
    {
        if (args.Length==3 && args[2]=="tabs") { TabSheet(args[0],args[1]); return; }
        Directory.CreateDirectory(args[0]);
        string[] names={"Undefined","Animal","Neolithic","Medieval","Industrial","Spacer","Ultra","Archotech","Basic","Advanced","Back","Next","Bloom"};
        Action[] draw={Book,Paw,Fire,Anvil,Gear,Rocket,Atom,Eye,Shard,VoidPortal,
            ()=>L(0xffffff,4,21,5,10,16,21,27),()=>L(0xffffff,4,11,5,22,16,11,27),
            ()=>{} };
        using(var sheet=new Bitmap(12*64,100))
        using(var preview=Graphics.FromImage(sheet))
        {
            preview.Clear(C(0x262b30)); preview.InterpolationMode=InterpolationMode.HighQualityBicubic;
            for(int i=0;i<names.Length;i++)
            using(var bitmap=new Bitmap(96,96))
            using(g=Graphics.FromImage(bitmap))
            {
                g.ScaleTransform(3,3); g.SmoothingMode=SmoothingMode.AntiAlias;
                g.CompositingMode=CompositingMode.SourceCopy;
                draw[i]();
                if (names[i]=="Bloom")
                {
                    for(int y=0;y<96;y++) for(int x=0;x<96;x++)
                    {
                        double u=(x-47.5)/48, v=(y-47.5)/48, r2=u*u+v*v;
                        int alpha=(int)(255*Math.Exp(-4.3*r2)*Math.Max(0,1-r2));
                        bitmap.SetPixel(x,y,Color.FromArgb(alpha,255,255,255));
                    }
                }
                bitmap.Save(Path.Combine(args[0],names[i]+".png"),ImageFormat.Png);
                preview.DrawImage(bitmap,i*64+4,4,56,56);
                preview.DrawImage(bitmap,i*64+18,66,28,28);
            }
            sheet.Save(args[1],ImageFormat.Png);
        }
    }
}
