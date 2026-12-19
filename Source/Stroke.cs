using System;
using System.Collections.Generic;
using UnityEngine;

namespace VanillaResearchLayout;

// Merge coverage before tinting. Repeated alpha blending at the start of
// each fork would otherwise make the junction brighter than its trunk.
internal sealed class Stroke
{
    private const int Border=4;
    private const int Budget=4*1024*1024; // pixels, at most 16 MiB of RGBA masks
    private static readonly Dictionary<Shape,Texture2D> masks=new();
    private static readonly Queue<Shape> order=new();
    private static int used;

    private readonly struct Segment
    {
        internal readonly Vector2[] Path;
        internal readonly int First,Last;
        internal readonly Color Tint;
        internal Vector2 A => Path[First];
        internal Vector2 B => Path[Last];

        internal Segment(Vector2[] path,int first,int last,Color tint)
        {
            Path=path; First=first; Last=last; Tint=tint;
        }

        // Neutral lines first. Keep equal-colour segments in the same gutter
        // together, with a stable order independent of project draw order.
        internal static int Compare(Segment a,Segment b)
        {
            int c=a.Tint.a.CompareTo(b.Tint.a);
            if (c==0) c=a.Tint.r.CompareTo(b.Tint.r);
            if (c==0) c=a.Tint.g.CompareTo(b.Tint.g);
            if (c==0) c=a.Tint.b.CompareTo(b.Tint.b);
            if (c==0) c=a.A.x.CompareTo(b.A.x);
            if (c==0) c=a.B.x.CompareTo(b.B.x);
            if (c==0) c=a.A.y.CompareTo(b.A.y);
            return c!=0 ? c : a.B.y.CompareTo(b.B.y);
        }
    }

    // Route.Bend depends only on the two endpoints. Cache their relative
    // heights, never the active page, project objects or highlight colour.
    private sealed class Shape : IEquatable<Shape>
    {
        internal int Width,Height;
        internal readonly List<(int,int)> Rows=new();
        public bool Equals(Shape other)
        {
            if (other==null || Width!=other.Width || Height!=other.Height || Rows.Count!=other.Rows.Count)
                return false;
            for (int i=0;i<Rows.Count;i++) if (Rows[i]!=other.Rows[i]) return false;
            return true;
        }
        public override bool Equals(object obj) => Equals(obj as Shape);
        public override int GetHashCode()
        {
            int hash=Width*397^Height;
            foreach (var row in Rows) hash=unchecked(hash*31+row.GetHashCode());
            return hash;
        }
    }

    private Shape lookup=new();
    private readonly List<Segment> segments=new();
    private readonly Dictionary<(Vector2,Vector2),int> index=new();
    internal void Clear()
    {
        segments.Clear();
        index.Clear();
    }

    internal void Add(Vector2[] path,int first,int last,Color tint)
    {
        var segment=new Segment(path,first,last,tint);
        if (segment.B.x<=segment.A.x) return;
        var key=(segment.A,segment.B);
        if (index.TryGetValue(key,out int i))
        {
            // A shared trunk should show the strongest highlight only once.
            if (tint.a>segments[i].Tint.a) segments[i]=segment;
            return;
        }
        index.Add(key,segments.Count);
        segments.Add(segment);
    }

    internal void Draw()
    {
        segments.Sort(Segment.Compare);
        for (int i=0;i<segments.Count;)
        {
            var s=segments[i];
            int end=i+1;
            while (end<segments.Count)
            {
                var next=segments[end];
                if (next.A.x!=s.A.x || next.B.x!=s.B.x || !next.Tint.Equals(s.Tint)) break;
                end++;
            }
            DrawGroup(i,end);
            i=end;
        }
    }

    private void DrawGroup(int first,int end)
    {
        int low=int.MaxValue,high=int.MinValue;
        bool flat=true;
        for (int i=first;i<end;i++)
        {
            var segment=segments[i];
            int a=(int)segment.A.y,b=(int)segment.B.y;
            low=Math.Min(low,Math.Min(a,b));
            high=Math.Max(high,Math.Max(a,b));
            if (a!=b) flat=false;
        }
        var s=segments[first];
        int left=(int)s.A.x,dx=(int)s.B.x-left,top=low-Border;
        var key=lookup;
        key.Width=flat ? 1 : dx;
        key.Height=high-low+2*Border;
        key.Rows.Clear();
        for (int i=first;i<end;i++)
            key.Rows.Add(((int)segments[i].A.y-low,(int)segments[i].B.y-low));

        if (!masks.TryGetValue(key,out var tex) || tex==null)
        {
            if (masks.Remove(key)) used-=key.Width*key.Height;
            int area=key.Width*key.Height;
            while (used+area>Budget && order.Count>0)
            {
                var old=order.Dequeue();
                if (masks.Remove(old,out var drop))
                {
                    used-=old.Width*old.Height;
                    if (drop!=null) UnityEngine.Object.Destroy(drop);
                }
            }
            var pixels=new Color32[area];
            Array.Fill(pixels,new Color32(255,255,255,0));
            for (int i=first;i<end;i++)
            {
                var segment=segments[i];
                Rasterize(pixels,key.Width,left,top,segment.Path,segment.First,segment.Last);
            }
            tex=new Texture2D(key.Width,key.Height,TextureFormat.RGBA32,false)
            { filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp };
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            masks.Add(key,tex);
            order.Enqueue(key);
            used+=area;
            lookup=new Shape();
        }
        GUI.DrawTexture(new Rect(left,top,dx,key.Height),tex,ScaleMode.StretchToFill,true,0,s.Tint,0,0);
    }

    internal static void Rasterize(Color32[] pixels,int width,float left,float top,Vector2[] path,int start,int end)
    {
        int height=pixels.Length/width;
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
                // 1.5 UI units with a one-pixel antialiased edge.
                float core=Math.Clamp(1.25f-(float)Math.Sqrt(dist2),0,1);
                float soft=.045f*(float)Math.Exp(-dist2*.45f);
                byte alpha=(byte)(255*(core+(1-core)*soft));
                int index=(height-1-y)*width+x;
                if (alpha>pixels[index].a) pixels[index].a=alpha;
            }
        }
    }
}
