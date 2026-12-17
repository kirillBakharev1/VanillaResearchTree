using System;
using System.Collections.Generic;
using UnityEngine;

namespace VanillaResearchLayout;

// Draw one antialiased mask per bend. Many short rotated GUI rectangles leave
// visible pinholes at their joins, especially at fractional UI scales.
internal static class Stroke
{
    private const int Border=4;
    private const int Budget=4*1024*1024; // pixels, at most 16 MiB of RGBA masks
    private static readonly Dictionary<(int,int),Texture2D> masks=new();
    private static readonly Queue<(int,int)> order=new();
    private static int used;

    internal static void Draw(Vector2[] points,int first,int last,Color color)
    {
        Vector2 a=points[first], b=points[last];
        int dx=(int)(b.x-a.x),dy=(int)(b.y-a.y);
        if (dx<=0) return;
        // Straight runs share one texture regardless of column width.
        var key=(dy==0 ? 1 : dx,dy);
        if (!masks.TryGetValue(key,out var tex) || tex==null)
        {
            int area=key.Item1*(Math.Abs(dy)+2*Border);
            while (used+area > Budget && order.Count>0)
            {
                var old=order.Dequeue();
                if (masks.Remove(old,out var drop))
                {
                    used-=old.Item1*(Math.Abs(old.Item2)+2*Border);
                    if (drop!=null) UnityEngine.Object.Destroy(drop);
                }
            }
            tex=Render(points,first,last,key.Item1,dy);
            masks[key]=tex;
            order.Enqueue(key);
            used+=area;
        }
        var rect=new Rect(a.x,Math.Min(a.y,b.y)-Border,dx,tex.height);
        GUI.DrawTexture(rect,tex,ScaleMode.StretchToFill,true,0,color,0,0);
    }

    private static Texture2D Render(Vector2[] path,int start,int end,int width,int rise)
    {
        int height=Math.Abs(rise)+2*Border;
        var pixels=new Color32[width*height];
        Array.Fill(pixels,new Color32(255,255,255,0));
        float left=path[start].x;
        float top=Math.Min(path[start].y,path[end].y)-Border;
        for (int i=start;i<end;i++)
        {
            float x0=path[i].x-left,y0=path[i].y-top;
            float x1=path[i+1].x-left,y1=path[i+1].y-top;
            float vx=x1-x0,vy=y1-y0,d=vx*vx+vy*vy;
            if (d<.000001f) continue;
            int xMin=Math.Max(0,(int)x0-Border);
            int xMax=Math.Min(width,(int)x1+Border+1);
            int yMin=Math.Max(0,(int)Math.Min(y0,y1)-Border);
            int yMax=Math.Min(height,(int)Math.Max(y0,y1)+Border+1);
            for (int y=yMin;y<yMax;y++)
            for (int x=xMin;x<xMax;x++)
            {
                float px=x+.5f-x0,py=y+.5f-y0;
                float t=Math.Clamp((px*vx+py*vy)/d,0,1);
                px-=t*vx; py-=t*vy;
                float dist2=px*px+py*py;
                if (dist2>=16) continue;
                float core=Math.Clamp(1.6f-(float)Math.Sqrt(dist2),0,1);
                float soft=.15f*(float)Math.Exp(-dist2*.22f);
                byte alpha=(byte)(255*(core+(1-core)*soft));
                int index=(height-1-y)*width+x;
                if (alpha>pixels[index].a) pixels[index].a=alpha;
            }
        }
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false)
        { filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        return texture;
    }
}
