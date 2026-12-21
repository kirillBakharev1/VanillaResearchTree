# Run in a fresh PowerShell 7 process, without a game installation.
$ErrorActionPreference='Stop'
$source=Get-Content -LiteralPath "$PSScriptRoot/../Source/Layout.cs" -Raw
$extra=@'
internal class ResearchLayoutMod { internal static (int gap,int gutter) Options=(32,104); }
public static class Fuzz
{
    private static string Build(int seed,bool reverse)
    {
        var random=new Random(seed);
        ResearchLayoutMod.Options=(random.Next(16,49),random.Next(40,141));
        int height=random.Next(180,1050);
        int size=random.Next(2,180);
        var ns=new List<Node>();
        for(int i=0;i<size;i++){
            var n=new Node("a"+i,random.Next(130,236),random.Next(40,111),random.Next(20),random.Next(40),i*4/size);
            if(i!=0 && random.Next(3)>0)n.Require(ns[random.Next(i)]);
            if(i>2 && random.Next(5)==0)n.Require(ns[random.Next(i)]);
            ns.Add(n);
        }
        var g=new Layout(reverse ? ns.AsEnumerable().Reverse().ToList():ns,height,false);
        if(ns.Min(n=>n.X)!=Layout.SidePad || g.Width-ns.Max(n=>n.X+n.Width)!=Layout.SidePad)
            throw new Exception("asymmetric margins "+seed);
        if(ns.Any(n=>n.Y<0 || n.Y+n.Height>height || n.X<0 || n.X+n.Width>g.Width))throw new Exception("bounds "+seed);
        if(ns.Any(n=>n.Parents.Any(p=>p.Column>=n.Column || !g.Paths.ContainsKey((p,n)))))throw new Exception("pre "+seed);
        foreach (var group in ns.GroupBy(n=>n.Column)){
            int minY=0;
            foreach(var n in group.OrderBy(n=>n.Y)){
                if (n.Y<minY) throw new Exception("gap "+seed);
                minY=n.Y+n.Height+Layout.Gap;
            }
        }
        foreach(var path in g.Paths){
            if(path.Value.Count!=path.Key.Item2.Column-path.Key.Item1.Column-1) throw new Exception("path "+seed);
            foreach(var n in path.Value)
                if(n.Mid<0||n.Mid>=height) throw new Exception("edge "+seed);
        }
        return string.Join(";",ns.Select(n=>n.X+"/"+n.Y));
    }
    public static void Test(){
        for(int seed=1;seed<=500;seed++)
            if(Build(seed,false)!=Build(seed,true)) throw new Exception("nondeterministic "+seed);
        Console.WriteLine("Passed 500 graphs in two orders");
    }
}
'@
Add-Type -TypeDefinition ($source+[Environment]::NewLine+$extra) -CompilerOptions '/optimize+' -ErrorAction Stop
[VanillaResearchLayout.Fuzz]::Test()
