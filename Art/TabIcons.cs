// Compile with Badges.cs. Each tab symbol uses the same 32-unit grid.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

partial class Badges
{
    static void Layers()
    {
        P(White,1,9,16,2,31,9,16,16);
        for(int y=16;y<=23;y+=7) P(White,1,y,5,y-2,16,y+3,27,y-2,31,y,16,y+7);
    }
    static void Leaf()
    {
        using (var p=new GraphicsPath())
        {
            p.AddBezier(5,24,1,6,16,9,28,2);
            p.AddBezier(28,2,28,21,21,30,5,24);
            g.FillPath(Brushes.White,p);
        }
        L(Hole,3,6,24,21,11);
        L(White,3,3,29,9,23);
    }
    static void Food()
    {
        P(White,2,15,30,15,28,21,22,26,22,28,10,28,10,26,4,21);
        for(int x=9;x<25;x+=7) L(White,3,x,11,x-1,8,x+1,4);
    }
    static void Brew()
    {
        L(White,3.8f,20,11,28,11,28,20,23,23,20,23);
        P(White,4,9,22,9,22,28,4,28);
        L(Hole,2.4f,10,13,10,23); L(Hole,2.4f,16,13,16,23);
        L(White,4,5,6,9,6,12,4,16,6,21,6);
    }
    static void Health()
    {
        P(White,11,3,21,3,21,11,29,11,29,21,21,21,21,29,11,29,11,21,3,21,3,11,11,11);
    }
    static void Plant()
    {
        P(White,2,28,2,15,12,9,12,15,21,9,21,15,23,15,24,3,29,3,30,28);
        for(int x=6;x<26;x+=8) P(Hole,x,20,x+4,20,x+4,24,x,24);
    }
    static void Energy()
    {
        P(White,15,2,26,2,18,13,27,13,10,31,14,19,5,19);
    }
    static void Chip()
    {
        for(int i=0;i<4;i++)
        {
            var state=g.Save();
            g.TranslateTransform(16,16); g.RotateTransform(90*i);
            for(int x=-6;x<=6;x+=6) L(White,3,x,-13,x,-8);
            g.Restore(state);
        }
        P(White,6,6,26,6,26,26,6,26);
        P(Hole,11,11,21,11,21,21,11,21);
    }
    static void House()
    {
        P(White,1,15,16,2,31,15,27,15,27,28,19,28,19,18,13,18,13,28,5,28,5,15);
    }
    static void Shield()
    {
        P(White,3,7,16,2,29,7,28,17,24,24,16,30,8,24,4,17);
        P(Hole,16,7,24,10,23,17,20,22,16,25);
    }
    static void Gene()
    {
        L(White,3.6f,7,3,9,9,23,23,25,29);
        L(White,3.6f,25,3,23,9,9,23,7,29);
        L(White,2.8f,9,6,23,6); L(White,2.8f,9,26,23,26);
    }
    static void Cloth()
    {
        P(White,2,9,11,4,13,8,19,8,21,4,30,9,27,16,24,15,24,28,8,28,8,15,5,16);
    }
    static void Flask()
    {
        P(White,11,4,21,4,21,13,29,26,27,29,5,29,3,26,11,13);
        L(White,3.5f,10,4,22,4);
        P(Hole,14,6,18,6,18,14,21,19,11,19,14,14);
    }
    static void Crate()
    {
        P(White,3,9,16,2,29,9,16,15);
        P(White,3,12,14.5f,18,14.5f,30,3,24);
        P(White,29,12,17.5f,18,17.5f,30,29,24);
    }
    static void Compass()
    {
        Orb(White,13.8f); Orb(Hole,10.5f);
        P(White,22,9,18,18,10,23,14,14);
    }
    static void Spark()
    {
        P(White,12,3,16,13,25,17,16,20,12,30,9,20,1,17,9,13);
        P(White,25,1,27,6,31,7,27,9,25,13,23,9,19,7,23,6);
    }
    static void TabSheet(string output,string previewPath)
    {
        Directory.CreateDirectory(output);
        string[] names={"Layers","Leaf","Food","Brew","Health","Plant","Energy","Chip","House","Shield","Gene","Cloth","Flask","Crate","Compass","Spark"};
        string[] labels={"Сборники","Земледелие","Кулинария","Напитки","Медицина","Производство","Энергия","Электроника","Строительство","Защита","Генетика","Одежда","Наука","Хранение","Экспедиции","Псионика"};
        int[] colors={0x8bc4ed,0xa4cf8f,0xf0b86b,0xf0b86b,0xf099b3,0xf0b86b,0xffcf70,0x6eccdb,0xd3c5a6,0x8bb5ff,0xc9a8f5,0xf099b3,0x6eccdb,0xd3c5a6,0xa4cf8f,0xc9a8f5};
        Action[] draw={Layers,Leaf,Food,Brew,Health,Plant,Energy,Chip,House,Shield,Gene,Cloth,Flask,Crate,Compass,Spark};
        using(var sheet=new Bitmap(884,412))
        using(var preview=Graphics.FromImage(sheet))
        using(var font=new Font("Segoe UI",10.5f))
        using(var block=new SolidBrush(C(0x282e33)))
        {
            preview.Clear(C(0x161b1f));
            preview.InterpolationMode=InterpolationMode.HighQualityBicubic;
            for(int i=0;i<names.Length;i++)
            using(var bitmap=new Bitmap(96,96))
            using(g=Graphics.FromImage(bitmap))
            {
                g.ScaleTransform(3,3); g.SmoothingMode=SmoothingMode.AntiAlias;
                g.CompositingMode=CompositingMode.SourceCopy;
                draw[i]();
                bitmap.Save(Path.Combine(output,"Tab"+names[i]+".png"),ImageFormat.Png);
                int x=12+i%4*216,y=12+i/4*98;
                preview.FillRectangle(block,x,y,212,94);
                using(var attr=new ImageAttributes())
                {
                    var c=C(colors[i]);
                    attr.SetColorMatrix(new ColorMatrix { Matrix00=c.R/255f,Matrix11=c.G/255f,Matrix22=c.B/255f });
                    foreach(var r in new[]{new Rectangle(x+83,y+8,46,46),new Rectangle(x+16,y+64,18,18)})
                        preview.DrawImage(bitmap,r,0,0,96,96,GraphicsUnit.Pixel,attr);
                }
                preview.DrawString(labels[i],font,Brushes.White,x+41,y+62);
            }
            sheet.Save(previewPath,ImageFormat.Png);
        }
    }
}
