// Appended to Layout.cs by Benchmark.ps1. No Unity or RimWorld dependencies.
internal static class ResearchLayoutMod
{
    internal static (int gap,int gutter) Options = (32,104);
}

public static class Benchmark
{
    private static List<Node> Make(string[] rows,int size)
    {
        var nodes = new List<Node>(size);
        if (rows != null)
        {
            var data = rows.Select(r=>r.Split('|')).ToArray();
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var f in data)
                nodes.Add(new Node(f[0],int.Parse(f[1]),int.Parse(f[2]),
                    float.Parse(f[3],culture),float.Parse(f[4],culture),int.Parse(f[5])));
            var byId = nodes.ToDictionary(n=>n.Id);
            foreach (var f in data)
                if (f[6].Length>0)
                    foreach (var id in f[6].Split(',')) byId[f[0]].Require(byId[id]);
            return nodes;
        }
        var rng = new Random(17);
        for (int i=0;i<size;i++)
        {
            var n = new Node(i.ToString(),212,52+16*rng.Next(3),i/12,rng.Next(100),i*5/size);
            nodes.Add(n);
            if (i>0 && i%5!=0) n.Require(nodes[rng.Next(Math.Max(0,i-24),i)]);
            if (i>1 && i%4==0) n.Require(nodes[rng.Next(Math.Max(0,i-64),i)]);
        }
        return nodes;
    }

    // Reversing the definition list must leave coordinates and routes stable.
    // Run separately from the timed section and only on the proposed version.
    public static void CheckOrder(string[] rows,int size,int height)
    {
        var a=Make(rows,size);
        var b=Make(rows,size);
        var normal=new Layout(a,height,false);
        var reverse=new Layout(b.AsEnumerable().Reverse().ToList(),height,false);
        if (normal.Width!=reverse.Width || normal.Paths.Count!=reverse.Paths.Count)
            throw new Exception("Layout depends on definition order");
        var map=b.ToDictionary(n=>n.Id);
        foreach (var node in a)
        {
            var other=map[node.Id];
            if (node.X!=other.X || node.Y!=other.Y)
                throw new Exception($"Card moved with definition order: {node.Id}");
        }
        foreach (var ((from,to),path) in normal.Paths)
        {
            var copy=reverse.Paths[(map[from.Id],map[to.Id])];
            if (path.Count!=to.Column-from.Column-1 ||
                !path.Select(n=>n.Mid).SequenceEqual(copy.Select(n=>n.Mid)))
                throw new Exception($"Invalid route: {from.Id} -> {to.Id}");
        }
    }

    public static string Geometry(string[] rows,int size,int height)
    {
        var nodes=Make(rows,size);
        var graph=new Layout(nodes,height,false);
        var result=new System.Text.StringBuilder();
        // Compare the content independently of the outer margins.
        int inset=nodes.Min(n=>n.X);
        result.AppendLine($"{graph.Width-2*inset},{graph.Height}");
        foreach (var n in nodes) result.AppendLine($"{n.Id},{n.X-inset},{n.Y}");
        foreach (var ((a,b),path) in graph.Paths)
        {
            result.Append($"{a.Id}->{b.Id}");
            foreach (var lane in path) result.Append($",{lane.X-inset}/{lane.Mid}");
            result.AppendLine();
        }
        return result.ToString();
    }

    public static string Run(string name,string[] rows,int size,int height,int runs)
    {
        var times = new double[runs];
        long bytes=0;
        var timer = new System.Diagnostics.Stopwatch();
        List<Node> nodes=null;
        Layout graph=null;
        for (int i=-4;i<runs;i++)
        {
            nodes=Make(rows,size);
            long start=GC.GetAllocatedBytesForCurrentThread();
            timer.Restart();
            graph=new Layout(nodes,height,false);
            timer.Stop();
            if (i<0) continue;
            bytes+=GC.GetAllocatedBytesForCurrentThread()-start;
            times[i]=timer.Elapsed.TotalMilliseconds;
        }
        Array.Sort(times);
        long crossings=0, rise=0;
        var all=nodes.Concat(graph.Paths.Values.SelectMany(p=>p)).Distinct();
        foreach (var col in all.GroupBy(n=>n.Column))
        {
            int bottom=-Layout.Gap;
            var edges=new List<(int y,int dest)>();
            foreach (var n in col.OrderBy(n=>n.Mid))
            {
                if (!n.Lane)
                {
                    if (n.Y<bottom+Layout.Gap || n.Y+n.Height>height)
                        throw new Exception($"Invalid position {n.Id}");
                    bottom=n.Y+n.Height;
                }
                foreach (var r in n.Right)
                {
                    foreach (var edge in edges)
                        if (edge.y<n.Mid && edge.dest>r.Mid) crossings++;
                    edges.Add((n.Mid,r.Mid));
                    rise+=Math.Abs(n.Mid-r.Mid);
                }
            }
        }
        return $"{name,-8} {size,4} projects h={height} crossings={crossings,6} rise={rise,7} width={graph.Width,6} median={times[runs/2],6:F2}ms {bytes/runs/1024,5} KiB";
    }
}
