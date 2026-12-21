using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Project = Verse.ResearchProjectDef;

namespace VanillaResearchLayout;

internal sealed partial class Page
{
    // Geometry belongs to the layout, not the current frame. The straight
    // stretches inside a column stay in the already allocated routing channels.
    internal sealed class Route
    {
        internal readonly Vector2[] Points;
        internal readonly float[] Distance;
        internal readonly List<int> Ends=new();
        internal float Amount;
        internal Color Accent;
        internal double LastSeen;
        internal float Length => Distance[^1];

        internal Route(Layout layout, Node a, Node b)
        {
            var points = new List<Vector2>(24) { new Vector2(a.X+a.Width,a.Mid+Header) };
            void Connect(Node target)
            {
                // Lanes keep the source's era even when they cross other eras.
                // Split at the actual column boundary so all branches share one
                // horizontal stroke through the divider, including long links.
                if (layout.Separators.TryGetValue(target.X,out int divider))
                {
                    points.Add(new Vector2(divider+Layout.LeadIn,points[^1].y));
                    Ends.Add(points.Count-1);
                }
                Bend(points,new Vector2(target.X,target.Mid+Header));
                Ends.Add(points.Count-1);
            }
            if (layout.Paths.TryGetValue((a,b),out var path))
            {
                foreach (var lane in path)
                {
                    Connect(lane);
                    points.Add(new Vector2(layout.RightEdge(lane),lane.Mid+Header));
                    Ends.Add(points.Count-1);
                }
            }
            Connect(b);
            Points = points.ToArray();
            Distance = new float[Points.Length];
            for (int i=1;i<Points.Length;i++)
                Distance[i]=Distance[i-1]+(Points[i]-Points[i-1]).magnitude;
        }

        // Cubic Bezier with horizontal end tangents. Use denser sampling at
        // the ends of steep bends to keep the curve smooth at card borders.
        private static void Bend(List<Vector2> points,Vector2 end)
        {
            Vector2 start=points[^1];
            float dy=Math.Abs(end.y-start.y);
            if (dy < 1) { points.Add(end); return; }
            float dx=end.x-start.x;
            // Shorter handles on tall bends spread the climb over more of
            // the gutter. All routes retain horizontal tangents at each end.
            float handle=dx * Math.Clamp(.46f-.07f*dy/dx,.34f,.46f);
            int steps=Math.Clamp(6+(int)Math.Sqrt(dy*2.2f),8,36);
            for (int i=1; i<steps; i++)
            {
                float t=(float)(.5-.5*Math.Cos(Math.PI*i/steps));
                float s=t*t*(3-2*t);
                points.Add(new Vector2(start.x + dx*s + 3*handle*t*(1-t)*(1-2*t),
                    start.y+(end.y-start.y)*s));
            }
            points.Add(end);
        }

        // Segments run left to right even for a reversed prerequisite.
        internal int FirstVisible(float x)
        {
            if (Points[Ends[0]].x>=x) return 0;
            int lo=1,hi=Ends.Count;
            while (lo<hi)
            {
                int mid=lo+(hi-lo)/2;
                if (Points[Ends[mid]].x<x) lo=mid+1;
                else hi=mid;
            }
            return lo;
        }

        internal Vector2 At(float distance)
        {
            if (distance<=0) return Points[0];
            if (distance>=Length) return Points[^1];
            int i=Array.BinarySearch(Distance,distance);
            if (i>=0) return Points[i];
            i=~i;
            return Vector2.Lerp(Points[i-1],Points[i],(distance-Distance[i-1])/(Distance[i]-Distance[i-1]));
        }
    }

    private static Texture2D bloom;
    private readonly Dictionary<(Node,Node),Route> routes=new();
    private readonly Stroke strokes=new();
    private readonly List<(Route path,Project child,bool reverse,Color accent)> pulses=new();
    private double now;
    private float leftEdge,rightEdge;
    private Project selected;
    private float focusAmount;

    internal void BeginFlow(float scroll,Project project)
    {
        if (Event.current.type != EventType.Repaint) return;
        UpdateChain(project!=null && Cards.ContainsKey(project) ? project : Pages.Preview);
        double previous=now;
        now=Time.realtimeSinceStartupAsDouble;
        float target=Chain.Count>1 ? 1f : 0f;
        if (now-previous>.3 || !ResearchLayoutMod.Options.pulses) focusAmount=target;
        else focusAmount+=(target-focusAmount)*(float)(1-Math.Exp(-10*(now-previous)));
        selected=project;
        leftEdge=scroll-28;
        rightEdge=scroll+ViewWidth+28;
        strokes.Clear();
        pulses.Clear();
    }

    internal void DrawFlow(Project parent,Project child,bool highlight)
    {
        if (!Cards.TryGetValue(parent,out var a) || !Cards.TryGetValue(child,out var b)) return;
        bool reverse=a.Column>b.Column;
        if (reverse) (a,b)=(b,a);
        if (a.X+a.Width>rightEdge || b.X<leftEdge) return;
        if (!routes.TryGetValue((a,b),out var path))
            routes[(a,b)]=path=new Route(Graph,a,b);
        bool hovered=Hover==parent || Hover==child;
        bool linked=Chain.Count>1 && Chain.Contains(parent) && Chain.Contains(child);
        bool focused=Chain.Count<=1 && (highlight || selected==parent || selected==child);
        bool done=linked && parent.IsFinished;
        float level=hovered ? 1f : linked ? (done ? .64f : .91f) : focused ? .89f : 0f;
        var options=ResearchLayoutMod.Options;
        double delta=now-path.LastSeen;
        if (delta>.3 || !options.pulses) path.Amount=level;
        else if (delta>0 && path.Amount!=level)
        {
            path.Amount+=(level-path.Amount)*(float)(1-Math.Exp(-delta*(level>0 ? 13 : 7)));
            if (Math.Abs(level-path.Amount)<.001f) path.Amount=level;
        }
        // A fading branch keeps its last tint when the selection changes.
        if (level>0) path.Accent=!options.colors ? Neutral : linked ? StepColor(done) :
            Color.Lerp(Tint(reverse ? a.Era : b.Era),Required,.68f);
        path.LastSeen=now;
        float mix=path.Amount;
        bool active=mix>.015f;
        var baseColor=new Color(.58f,.64f,.65f,.18f*options.brightness/100f*(1-.46f*focusAmount));
        var line=active ? Color.Lerp(baseColor,path.Accent,mix*.87f) : baseColor;
        int segment=path.FirstVisible(leftEdge);
        int first=segment==0 ? 0 : path.Ends[segment-1];
        for (;segment<path.Ends.Count;segment++)
        {
            if (path.Points[first].x>rightEdge) break;
            int end=path.Ends[segment];
            strokes.Add(path.Points,first,end,line);
            first=end;
        }
        if (!active || !options.pulses || path.Length<1 || (done && !hovered)) return;
        pulses.Add((path,child,reverse,path.Accent));
    }

    internal void EndFlow()
    {
        if (Event.current.type!=EventType.Repaint) return;
        strokes.Draw();
        foreach (var pulse in pulses)
            DrawPulse(pulse.path,pulse.child,pulse.reverse,pulse.accent);
    }

    private void DrawPulse(Route path,Project child,bool reverse,Color accent)
    {
        var options=ResearchLayoutMod.Options;
        float mix=path.Amount;
        // Move at constant arc length, including through the straight sections.
        // Fade at both ends so the pulse does not jump when it loops.
        double duration=Math.Clamp(path.Length/130.0,1.3,4.0)*100.0/options.pulseSpeed;
        float phase=(float)((now/duration + child.shortHash*.137) % 1);
        float opacity=mix*Math.Clamp(Math.Min(phase,1-phase)*7,0,1);
        float head=path.Length*phase;
        float tail=Math.Min(36,path.Length*.36f);
        Vector2 Point(float d) => path.At(reverse ? path.Length-d : d);
        var pos=Point(head);
        if (pos.x<leftEdge-tail || pos.x>rightEdge+tail) return;
        bloom ??= Art("Bloom");
        for (int k=1;k<=14;k++)
        {
            var p=Point(head-tail*k/14);
            var shine=Color.Lerp(Color.white,accent,k/14f);
            shine.a=opacity*.64f*(1-k/15f);
            Paint(bloom,new Rect(p.x-4,p.y-4,8,8),shine);
        }
        accent.a=.78f*opacity;
        Paint(bloom,new Rect(pos.x-10,pos.y-10,20,20),accent);
        Paint(bloom,new Rect(pos.x-5,pos.y-5,10,10),new Color(1f,1f,1f,opacity));
    }
}
