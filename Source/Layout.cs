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
    internal readonly List<Node> Parents = new(), Children = new();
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
    internal readonly Dictionary<(Node,Node),List<Node>> Paths = new();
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
            int era = columns[i].First(n => !n.Lane).Era;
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
            int width = columns[i].Max(n => n.Width);
            widths.Add(width);
            foreach (var n in columns[i])
            {
                n.X = Width;
                n.Y = (int)Math.Floor(n.Center - n.Height * 0.5 + 0.5);
            }
            if (Bands.Count == 0 || Bands.Last().Era != era)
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
        int extra = 0;
        foreach (var target in column)
        foreach (var source in target.Left)
        {
            double rise = Math.Abs(target.Center - source.Center);
            int fan = Math.Max(source.Right.Count, target.Left.Count);
            int spread = Math.Min(3, fan - 1) * 8;
            int steep = (int)Math.Max(0, (rise - 80) / 5);
            extra = Math.Max(extra, steep + spread);
        }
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
        var indices = new Dictionary<Node,int>();
        for (int i = 0; i < pending.Count; i++)
        {
            Node n = pending[i];
            n.Column = first;
            indices[n] = i;
            n.Remaining = n.Parents.Count(p => p.Era == era);
            if (n.Remaining == 0) heap.Add((first, i));
        }
        var sorted = new List<Node>();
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
        // Pull a short branch toward its first consumer, keeping parents on the left.
        for (int i = sorted.Count - 1; i >= 0; i--)
        {
            Node n = sorted[i];
            int last = first + loads.Count - 1;
            if (!n.Children.Any(c=>c.Era == era)) last = n.Column;
            foreach (Node c in n.Children)
                if (c.Era == era) last = Math.Min(last, c.Column - 1);
            for (int j = last; j > n.Column; j--)
            {
                if (loads[j-first] + n.Height > maxHeight) continue;
                loads[n.Column-first] -= n.Height + Gap;
                loads[j-first] += n.Height + Gap;
                n.Column = j;
                break;
            }
        }
        foreach (var group in sorted.GroupBy(n => n.Column).OrderBy(g => g.Key))
        {
            var col = group.ToList();
            foreach (var n in col) n.Column = columns.Count;
            columns.Add(col);
        }
    }

    private void AddLanes(List<Node> real)
    {
        // Share the trunk of long outgoing connections from the same project.
        foreach (Node source in real)
        {
            var trunk = new List<Node>();
            foreach (Node dest in source.Children.Concat(source.Parents.Where(a=>a.Column > source.Column)).Distinct().OrderBy(n => n.Column))
            {
                if (dest.Column <= source.Column) continue;
                var path = new List<Node>();
                Node prev = source;
                for (int j = source.Column + 1; j < dest.Column; j++)
                {
                    if (path.Count == trunk.Count)
                    {
                        var lane = new Node(source.Id, 0, 4, 0, source.HintY,source.Era) { Column = j };
                        columns[j].Add(lane);
                        trunk.Add(lane);
                        Link(prev, lane);
                    }
                    prev = trunk[path.Count];
                    path.Add(prev);
                }
                Link(prev, dest);
                Paths[(source,dest)] = path;
            }
        }
    }

    private static void Link(Node l, Node r) { l.Right.Add(r); r.Left.Add(l); }

    private void OrderColumns()
    {
        foreach (var col in columns)
        {
            col.Sort((a,b) => a.HintY != b.HintY ? a.HintY.CompareTo(b.HintY) :
                string.CompareOrdinal(a.Id,b.Id));
            for (int i = 0; i < col.Count; i++) col[i].Order = i;
        }
        long best = Crossings();
        var snapshot = columns.Select(col => col.ToArray()).ToArray();
        for (int pass = 0; pass < 10 && best != 0; pass++)
        {
            bool forward = (pass & 1) == 0;
            for (int j = 1; j < columns.Count; j++)
            {
                int i = forward ? j : columns.Count - 1 - j;
                var col = columns[i];
                int adjacent = columns[forward ? i-1 : i+1].Count;
                foreach (var n in col)
                {
                    var links = forward ? n.Left : n.Right;
                    n.Target = links.Count == 0 ? (n.Order + 0.5) / col.Count :
                        (links.Average(v => v.Order) + 0.5) / adjacent;
                }
                col.Sort((a,b) => a.Target != b.Target ? a.Target.CompareTo(b.Target) : a.Order.CompareTo(b.Order));
                for (int k = 0; k < col.Count; k++) col[k].Order = k;
            }
            long score = Crossings();
            if (score < best)
            {
                best = score;
                for (int i = 0; i < columns.Count; i++) columns[i].CopyTo(snapshot[i]);
            }
        }
        for (int i = 0; i < columns.Count; i++) columns[i] = snapshot[i].ToList();
    }

    // Count inversions between adjacent layers. Edges sharing a vertex do not cross.
    private long Crossings()
    {
        long total = 0;
        for (int i = 1; i < columns.Count; i++)
        {
            int[] tree = new int[columns[i].Count + 1];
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
                    for (int k = r.Order + 1; k < tree.Length; k += k & -k) tree[k]++;
                }
            }
        }
        return total;
    }

    // Pack actual cards first. Long edges can share a channel, but can never
    // cause a column to grow beyond the visible area or compress the cards.
    private void Position()
    {
        var cards = columns.Select(c => c.Where(n => !n.Lane).ToList()).ToList();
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
            var sums = new double[col.Count];
            var counts = new int[col.Count];
            int top = -1, h = 0;
            for (int i = 0; i < col.Count; i++)
            {
                var n = col[i];
                if (i > 0) h += Gap;
                n.Target = h + n.Height/2.0;
                h += n.Height;
                // Anchor sparse layers near the middle while keeping linked rows aligned.
                double balanced = (i + .5) * Height / col.Count;
                double ideal = Ideal(n) * .76 + balanced * .24;
                sums[++top] = ideal - n.Target;
                counts[top] = 1;
                while (top > 0 && sums[top-1] / counts[top-1] > sums[top] / counts[top])
                {
                    sums[top-1] += sums[top];
                    counts[top-1] += counts[top];
                    top--;
                }
            }
            int pos = 0, minY = 0;
            for (int b = 0; b <= top; b++)
            {
                double offset = Math.Clamp(sums[b] / counts[b],0,Math.Max(0,Height-h));
                for (int k = 0; k < counts[b]; k++, pos++)
                {
                    var n = col[pos];
                    int y = Math.Max(minY,(int)Math.Floor(n.Target + offset - n.Height * 0.5 + 0.5));
                    n.Center = y + n.Height / 2.0;
                    minY = y + n.Height + Gap;
                }
            }
            // Keep the crossing-minimized order. Within each gap, distribute
            // parallel lines evenly, with a clear margin next to the cards.
            var entries = columns[index];
            for (int i = 0; i < entries.Count;)
            {
                if (!entries[i].Lane) { i++; continue; }
                int start = i;
                while (i < entries.Count && entries[i].Lane) i++;
                double low = start == 0 ? -6 : entries[start-1].Center + entries[start-1].Height * .5 + 5;
                double high = i == entries.Count ? Height+6 : entries[i].Center - entries[i].Height * .5 - 5;
                for (int k = start; k < i; k++)
                {
                    double y = low + (high-low) * (k-start+1) / (i-start+1);
                    if (i-start == 1 && high > low) y = Math.Clamp(Ideal(entries[k]),low,high);
                    entries[k].Center = y;
                }
            }
        }
    }

    private static double Ideal(Node n) =>
        (n.Left.Sum(a=>a.Center) + n.Right.Sum(a=>a.Center) + n.Center * 0.4)
        / (n.Left.Count + n.Right.Count + 0.4);
}
