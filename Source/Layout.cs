using System;
using System.Collections.Generic;
using System.Linq;

namespace VanillaResearchLayout;

// One logical pixel coordinate system for text, icons, line paths and scrolling.
internal sealed class Node
{
    internal readonly string Id;
    internal readonly int Width, Height;
    internal readonly float HintY, HintX;
    internal readonly int Era;
    // Routing lanes have neighbors but never participate in research dependencies.
    private List<Node> parents,children;
    internal List<Node> Parents => parents ??= new();
    internal List<Node> Children => children ??= new();
    internal readonly List<Node> Left = new(), Right = new();
    internal int Column, Order, X, Y, Remaining;
    internal double Center, Target;
    internal bool Lane => Width == 0;
    internal int Mid => Y + Height / 2;

    internal Node(string id, int width, int height, float x, float y, int era = 0)
    {
        Id = id; Width = width; Height = height; HintX = x; HintY = y; Era = era;
    }

    internal void Require(Node parent)
    {
        if (parent == this || Parents.Contains(parent)) return;
        Parents.Add(parent);
        parent.Children.Add(this);
    }
}

internal sealed class Layout
{
    internal static int Gap => ResearchLayoutMod.Options.gap;
    internal static int Gutter => ResearchLayoutMod.Options.gutter;
    // A small breathing room for card outlines, markers and the first column;
    // the era washes themselves are drawn from the very edge of the pane.
    internal const int SidePad = 6;
    internal const int LeadIn = 6;
    internal readonly Dictionary<int,int> Separators = new(); // first column X -> divider X
    internal int Width, Height, Divider = 830;
    internal readonly List<(int Era, int Left, int Right)> Bands = new();
    internal readonly Dictionary<(Node,Node),ArraySegment<Node>> Paths = new();
    private readonly List<List<Node>> columns = new();
    private readonly int maxHeight;
    private readonly List<int> widths = new();

    internal Layout(List<Node> nodes, int availableHeight, bool anomalous)
    {
        if (nodes.Count == 0) return;
        maxHeight = Math.Max(1,availableHeight);
        Width = SidePad;
        foreach (var era in nodes.Select(n => n.Era).Distinct().OrderBy(x => x)) Assign(nodes,era);
        AddLanes(nodes);
        OrderColumns();
        Position();
        for (int i = 0; i < columns.Count; i++)
        {
            int era = columns[i].Find(n => !n.Lane).Era;
            if (i != 0)
            {
                int gap = BendWidth(columns[i]);
                if (Bands[^1].Era == era) Width += gap;
                else
                {
                    // Keep a short straight approach and reserve most of the
                    // space for the bend. Both grow with the actual fan-out.
                    int extra = gap - Gutter;
                    int approach = (Gutter + 2) / 4 + (extra + 4) / 8;
                    int bend = Math.Max(54, Gutter + (3 * extra + 2) / 5);
                    int separator = Width + approach;
                    Width = separator + LeadIn + bend;
                    Separators.Add(Width,separator);
                    if (anomalous) Divider = separator;
                }
            }
            int width = 0;
            foreach (var n in columns[i])
            {
                width = Math.Max(width,n.Width);
                n.X = Width;
                n.Y = (int)Math.Floor(n.Center - n.Height * 0.5 + 0.5);
            }
            widths.Add(width);
            if (Bands.Count == 0 || Bands[^1].Era != era)
                Bands.Add((era,Width,Width+width));
            else Bands[^1] = (era,Bands[^1].Left,Width+width);
            Width += width;
        }
        Width += SidePad;
        if (anomalous && Bands.Count == 1) Divider = Bands[0].Era == 0 ? Width : 0;
    }

    // Measure adjacent segments after packing, including the shared lanes of
    // long edges. Straight runs need no extra room. Quantize to limit the
    // number of distinct antialiasing masks in the stroke cache.
    private static int BendWidth(List<Node> column)
    {
        int extra = 0, bends = 0;
        foreach (var target in column)
        foreach (var source in target.Left)
        {
            double rise = Math.Abs(target.Center - source.Center);
            if (rise > 24) bends++;
            int fan = Math.Max(source.Right.Count, target.Left.Count);
            int spread = Math.Min(3, fan - 1) * 8;
            int steep = (int)Math.Max(0, (rise - 80) / 5);
            extra = Math.Max(extra, steep + spread);
        }
        // Several independent curves can share a busy boundary even
        // without a single large fork. Straight trunks cost no extra space.
        extra = Math.Max(extra, Math.Min(3,bends/4)*8);
        return Gutter + Math.Min(Math.Min(Gutter * 3 / 4, 80), (extra + 7) / 8 * 8);
    }

    internal int RightEdge(Node n) => n.X + widths[n.Column];

    // Topological placement with a fixed height budget. Cyclic mod data is
    // broken only for ordering. Never change prerequisite definitions.
    private void Assign(List<Node> all, int era)
    {
        int first = columns.Count;
        var pending = all.Where(n => n.Era == era)
            .OrderBy(n => n.HintX).ThenBy(n => n.HintY).ThenBy(n => n.Id, StringComparer.Ordinal).ToList();
        var loads = new List<int>();
        var heap = new SortedSet<(int level, int index)>();
        var indices = new Dictionary<Node,int>(pending.Count);
        for (int i = 0; i < pending.Count; i++)
        {
            Node n = pending[i];
            n.Column = first;
            indices[n] = i;
            n.Remaining = 0;
            foreach (var parent in n.Parents) if (parent.Era==era) n.Remaining++;
            if (n.Remaining == 0) heap.Add((first, i));
        }
        var sorted = new List<Node>(pending.Count);
        int cursor = 0;
        while (sorted.Count < pending.Count)
        {
            if (heap.Count == 0)
            {
                while (pending[cursor].Remaining < 0) cursor++;
                heap.Add((pending[cursor].Column, cursor));
            }
            var key = heap.Min;
            heap.Remove(key);
            Node n = pending[key.index];
            n.Remaining = -1;
            sorted.Add(n);
            int k = n.Column - first;
            while (k < loads.Count && loads[k] + n.Height > maxHeight) k++;
            if (k == loads.Count) loads.Add(0);
            n.Column = first + k;
            loads[k] += n.Height + Gap;
            foreach (Node c in n.Children)
            {
                if (c.Era != era || c.Remaining < 0) continue;
                c.Column = Math.Max(c.Column, n.Column + 1);
                if (--c.Remaining == 0) heap.Add((c.Column, indices[c]));
            }
        }
        // A wide fan can fill the next few columns before a long chain has
        // started. Try giving deeper branches first choice of the same slots.
        if (loads.Count > 2 && loads.Sum() <= (loads.Count-1)*(maxHeight+Gap))
            Compact(sorted,loads,first,era);
        // Pull a short branch toward its first consumer, keeping parents on the left.
        for (int i = sorted.Count - 1; i >= 0; i--)
        {
            Node n = sorted[i];
            int last = first + loads.Count - 1;
            bool localChild = false;
            foreach (Node c in n.Children)
                if (c.Era == era) { localChild = true; last = Math.Min(last, c.Column - 1); }
            if (!localChild) continue;
            for (int j = last; j > n.Column; j--)
            {
                if (loads[j-first] + n.Height > maxHeight) continue;
                loads[n.Column-first] -= n.Height + Gap;
                loads[j-first] += n.Height + Gap;
                n.Column = j;
                break;
            }
        }
        // Unconnected cards can use spare rows, keeping their original
        // order when columns are already within one card of each other.
        int light = loads.IndexOf(loads.Min());
        for (int i=sorted.Count-1; i>=0; i--)
        {
            var n = sorted[i];
            if (n.Parents.Count!=0 || n.Children.Count!=0) continue;
            int from = n.Column-first, size = n.Height+Gap;
            if (loads[from] <= loads[light]+size || loads[light]+n.Height > maxHeight) continue;
            loads[from] -= size;
            loads[light] += size;
            n.Column = first+light;
            light = loads.IndexOf(loads.Min());
        }
        // Preserve stable placement order and collapse any emptied columns.
        var groups = new List<Node>[loads.Count];
        foreach (var n in sorted) (groups[n.Column-first] ??= new()).Add(n);
        foreach (var col in groups)
        {
            if (col==null) continue;
            foreach (var n in col) n.Column = columns.Count;
            columns.Add(col);
        }
    }

    private void Compact(List<Node> sorted, List<int> loads, int first, int era)
    {
        // The ready queue is finished. Reuse Remaining for the longest
        // downstream chain and Order for the trial column until commit.
        int depth = 0;
        for (int i=sorted.Count-1;i>=0;i--)
        {
            var n = sorted[i];
            n.Remaining = 1;
            foreach (var c in n.Children)
            {
                if (c.Era!=era) continue;
                if (c.Column<=n.Column) return; // cyclic input: keep the original order
                n.Remaining = Math.Max(n.Remaining,c.Remaining+1);
            }
            depth = Math.Max(depth,n.Remaining);
        }
        if (depth>=loads.Count) return;
        var trial = new int[loads.Count-1];
        // Move only branches that would run out of columns. Parents
        // precede children in both the current order and the latest fit.
        foreach (var n in sorted.OrderBy(n=>Math.Min(n.Column-first,trial.Length-n.Remaining))
                                .ThenByDescending(n=>n.Remaining))
        {
            int k = Math.Min(n.Column-first,trial.Length-n.Remaining);
            foreach (var p in n.Parents)
                if (p.Era==era) k = Math.Max(k,p.Order+1);
            while (k<trial.Length && trial[k]+n.Height>maxHeight) k++;
            if (k>trial.Length-n.Remaining) return;
            trial[k]+=n.Height+Gap;
            n.Order=k;
        }
        loads.Clear();
        loads.AddRange(trial);
        foreach (var n in sorted) n.Column=first+n.Order;
    }

    private void AddLanes(List<Node> real)
    {
        // Share the trunk of long outgoing connections from the same project.
        foreach (Node source in real)
        {
            int last=source.Column+1;
            foreach (var dest in source.Children) last=Math.Max(last,dest.Column);
            foreach (var dest in source.Parents) last=Math.Max(last,dest.Column);
            int count=last-source.Column-1;
            var trunk=count==0 ? Array.Empty<Node>() : new Node[count];
            for (int i=0;i<count;i++)
            {
                int j=source.Column+1+i;
                var lane=new Node(source.Id,0,4,0,source.HintY,source.Era) { Column=j };
                columns[j].Add(lane);
                Link(i==0 ? source : trunk[i-1],lane);
                trunk[i]=lane;
            }
            foreach (var dest in source.Children)
                if (dest.Column>source.Column) AddPath(source,dest,trunk);
            foreach (var dest in source.Parents)
                if (dest.Column>source.Column && !Paths.ContainsKey((source,dest))) AddPath(source,dest,trunk);
        }
    }

    private void AddPath(Node source, Node dest, Node[] trunk)
    {
        int count = dest.Column-source.Column-1;
        Link(count==0 ? source : trunk[count-1],dest);
        Paths[(source,dest)] = new ArraySegment<Node>(trunk,0,count);
    }

    private static void Link(Node l, Node r) { l.Right.Add(r); r.Left.Add(l); }

    private void SeedOrder(bool groupLanes)
    {
        foreach (var col in columns)
        {
            col.Sort((a,b) => groupLanes && a.Lane!=b.Lane ? a.Lane.CompareTo(b.Lane) :
                a.HintY != b.HintY ? a.HintY.CompareTo(b.HintY) : string.CompareOrdinal(a.Id,b.Id));
            for (int i = 0; i < col.Count; i++) col[i].Order = i;
        }
    }

    private void OrderColumns()
    {
        SeedOrder(false);
        var tree = new int[columns.Max(c=>c.Count)+1];
        long best = Crossings(tree);
        if (best==0) return;
        var snapshot = columns.Select(col => col.ToArray()).ToArray();
        // Try both the original hints and a seed with long trunks together.
        // Bound both attempts and retain the best complete ordering.
        int seeds = columns.Any(c=>c.Any(n=>n.Lane)) ? 2 : 1;
        for (int seed=0; seed<seeds && best>0; seed++)
        {
            if (seed==1) SeedOrder(true);
            for (int pass=0; pass<7 && best>0; pass++)
            {
                bool changed = Sweep((pass & 1) == 0);
                if (!changed && pass>0) break;
                long score = Crossings(tree);
                if (score < best)
                {
                    best = score;
                    for (int i = 0; i < columns.Count; i++) columns[i].CopyTo(snapshot[i]);
                }
            }
        }
        for (int i = 0; i < columns.Count; i++)
        for (int j = 0; j < snapshot[i].Length; j++)
        {
            columns[i][j] = snapshot[i][j];
            columns[i][j].Order = j;
        }
        if (best>0) Refine();
    }

    private bool Sweep(bool forward)
    {
        bool changed = false;
        for (int j = 1; j < columns.Count; j++)
        {
            int i = forward ? j : columns.Count - 1 - j;
            var col = columns[i];
            int adjacent = columns[forward ? i-1 : i+1].Count;
            double previous = -1;
            bool ordered = true;
            foreach (var n in col)
            {
                var links = forward ? n.Left : n.Right;
                int sum = 0;
                foreach (var v in links) sum += v.Order;
                n.Target = links.Count == 0 ? (n.Order + 0.5) / col.Count :
                    ((double)sum/links.Count + 0.5) / adjacent;
                if (n.Target<previous) ordered=false;
                previous=n.Target;
            }
            if (ordered) continue;
            changed=true;
            col.Sort((a,b) => a.Target != b.Target ? a.Target.CompareTo(b.Target) : a.Order.CompareTo(b.Order));
            for (int k = 0; k < col.Count; k++) col[k].Order = k;
        }
        return changed;
    }

    // When two entries trade places, only pairs of incident segments
    // change order. Shared endpoints contribute zero.
    private static int Gain(List<Node> a,List<Node> b)
    {
        if (a.Count==0 || b.Count==0) return 0;
        if (a.Count==1 && b.Count==1) return a[0].Order.CompareTo(b[0].Order);
        int gain=0;
        foreach (var left in a)
        foreach (var right in b)
            gain+=left.Order.CompareTo(right.Order);
        return gain;
    }

    private void Refine()
    {
        // A short insertion can move past an unconnected card or an
        // intermediate tie that would block single adjacent swaps.
        for (int pass=0; pass<4; pass++)
        {
            bool changed=false;
            int step=(pass&1)==0 ? 1 : -1;
            foreach (var col in columns)
            for (int j=0; j<col.Count; j++)
            {
                int i=step>0 ? col.Count-1-j : j;
                var a=col[i];
                int gain=0, best=0, target=i;
                for (int k=i+step; k>=0 && k<col.Count && Math.Abs(k-i)<=6; k+=step)
                {
                    var b=col[k];
                    gain+=step*(Gain(a.Left,b.Left)+Gain(a.Right,b.Right));
                    if (gain>best) { best=gain; target=k; }
                }
                if (target==i) continue;
                for (int k=i; k!=target; k+=step)
                {
                    col[k]=col[k+step];
                    col[k].Order=k;
                }
                col[target]=a;
                a.Order=target;
                changed=true;
            }
            if (!changed && pass>0) break;
        }
    }

    // Count inversions between adjacent layers. Edges sharing a vertex do not cross.
    private long Crossings(int[] tree)
    {
        long total = 0;
        for (int i = 1; i < columns.Count; i++)
        {
            int length = columns[i].Count + 1;
            Array.Clear(tree,0,length);
            int seen = 0;
            foreach (var n in columns[i-1])
            {
                foreach (var r in n.Right)
                {
                    total += seen;
                    for (int k = r.Order + 1; k > 0; k -= k & -k) total -= tree[k];
                }
                foreach (var r in n.Right)
                {
                    seen++;
                    for (int k = r.Order + 1; k < length; k += k & -k) tree[k]++;
                }
            }
        }
        return total;
    }

    // Pack actual cards first. Long edges can share a channel, but can never
    // cause a column to grow beyond the visible area or compress the cards.
    private void Position()
    {
        var cards = new List<Node>[columns.Count];
        int capacity=0;
        for (int i=0;i<columns.Count;i++)
        {
            cards[i]=columns[i].FindAll(n=>!n.Lane);
            capacity=Math.Max(capacity,cards[i].Count);
        }
        var sums = new double[capacity];
        var counts = new int[capacity];
        Height = maxHeight;
        for (int i = 0; i < columns.Count; i++)
        {
            var col = columns[i];
            for (int k = 0; k < col.Count; k++) col[k].Center = (k + 0.5) * Height / col.Count;
        }
        // Isotonic regression projects the desired centers onto a feasible
        // packed column. Each merged block shares a single vertical offset.
        for (int pass = 0; pass < 10; pass++)
        for (int j = 0; j < columns.Count; j++)
        {
            int index = pass % 2 == 0 ? j : columns.Count - 1 - j;
            var col = cards[index];
            int top = -1, h = 0;
            // Sparse eras should read as a group even on very tall screens.
            double pitch = Math.Min((double)Height/col.Count,76+Gap*1.6);
            for (int i = 0; i < col.Count; i++)
            {
                var n = col[i];
                if (i > 0) h += Gap;
                n.Target = h + n.Height/2.0;
                h += n.Height;
                // Anchor sparse layers near the middle while keeping linked rows aligned.
                double balanced = Height*.5 + (i+.5-col.Count*.5)*pitch;
                int degree = n.Left.Count+n.Right.Count;
                double ideal = degree==0 ? balanced : Ideal(n)*.86 + balanced*.14;
                // Straighten near-horizontal stubs in the last two passes.
                // The packing step below still enforces card clearances.
                if (pass>=8 && degree==1)
                {
                    var neighbour = n.Left.Count==1 ? n.Left[0] : n.Right[0];
                    if (Math.Abs(neighbour.Center-n.Center)<=16) ideal=neighbour.Center;
                }
                sums[++top] = ideal - n.Target;
                counts[top] = 1;
                while (top > 0 && sums[top-1] / counts[top-1] > sums[top] / counts[top])
                {
                    sums[top-1] += sums[top];
                    counts[top-1] += counts[top];
                    top--;
                }
            }
            // Spend spare height on the trunks above and below the cards.
            // A packed column always retains the user's minimum row gap.
            var entries = columns[index];
            int slack = Math.Max(0,Height-h);
            int above = col[0].Order;
            int below = entries.Count-1-col[^1].Order;
            int margin = Math.Min(9,slack/Math.Max(1,above+below));
            int minOffset = margin*above, maxOffset = slack-margin*below;
            int pos = 0, minY = 0;
            for (int b = 0; b <= top; b++)
            {
                double offset = Math.Clamp(sums[b] / counts[b],minOffset,maxOffset);
                for (int k = 0; k < counts[b]; k++, pos++)
                {
                    var n = col[pos];
                    int y = Math.Max(minY,(int)Math.Floor(n.Target + offset - n.Height * 0.5 + 0.5));
                    n.Center = y + n.Height / 2.0;
                    minY = y + n.Height + Gap;
                }
            }
            // Keep trunks close to their endpoints while reserving enough
            // space for the remaining parallel lines in this gap.
            for (int i = 0; i < entries.Count;)
            {
                if (!entries[i].Lane) { i++; continue; }
                int start = i;
                while (i < entries.Count && entries[i].Lane) i++;
                double low = start == 0 ? 0 : entries[start-1].Center + entries[start-1].Height * .5 + 5;
                double high = i == entries.Count ? Height-1 : entries[i].Center - entries[i].Height * .5 - 5;
                low=Math.Min(low,Height-1);
                high=Math.Max(low,high);
                double spacing=Math.Min(9,(high-low)/Math.Max(1,i-start-1));
                for (int k = start; k < i; k++)
                {
                    double y = Math.Clamp(Ideal(entries[k]),low,Math.Max(low,high-spacing*(i-k-1)));
                    entries[k].Center = y;
                    low=y+spacing;
                }
            }
        }
    }

    private static double Ideal(Node n)
    {
        double sum=n.Center*.4;
        foreach (var a in n.Left) sum+=a.Center;
        foreach (var a in n.Right) sum+=a.Center;
        return sum/(n.Left.Count+n.Right.Count+.4);
    }
}
