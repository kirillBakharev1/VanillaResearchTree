using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using VanillaResearchLayout;
using Window = RimWorld.MainTabWindow_Research;

// Loaded only by the separate quicktest profile. Never included in the release.
public sealed class LayoutProbe : GameComponent
{
    private int frame;
    // Measure only repaint calls in the paused, warmed-up research window.
    private static bool sampling;
    private static readonly List<long> ticks=new(256), bytes=new(256);
    private static void StartSample(out (long time,long allocated) __state)
    {
        __state=sampling && Event.current.type==EventType.Repaint
            ? (System.Diagnostics.Stopwatch.GetTimestamp(),GC.GetAllocatedBytesForCurrentThread()) : default;
    }
    private static void EndSample((long time,long allocated) __state)
    {
        if (__state.time==0) return;
        ticks.Add(System.Diagnostics.Stopwatch.GetTimestamp()-__state.time);
        bytes.Add(GC.GetAllocatedBytesForCurrentThread()-__state.allocated);
    }
    private Dialog_ModSettings dialog;

    private void CheckSettings(int tick)
    {
        var mod=LoadedModManager.GetMod<ResearchLayoutMod>();
        var s=ResearchLayoutMod.Options;
        if (tick==156)
        {
            dialog=new Dialog_ModSettings(mod);
            Find.WindowStack.Add(dialog);
            // Test only: pretend another mod owns the Research tab to check the hint text
            // without switching the real window away from the standard one.
            var other=AccessTools.TypeByName("CM_Semi_Random_Research.MainTabWindow_NextResearch");
            if (other!=null && typeof(Verse.Window).IsAssignableFrom(other))
            {
                savedTabClass=MainButtonDefOf.Research.tabWindowClass;
                AccessTools.FieldRefAccess<MainButtonDef,Type>("tabWindowClass")(MainButtonDefOf.Research)=other;
            }
        }
        if (tick==161) Shot("LayoutOtherWindow");
        if (tick==168 && savedTabClass!=null)
        {
            AccessTools.FieldRefAccess<MainButtonDef,Type>("tabWindowClass")(MainButtonDefOf.Research)=savedTabClass;
            savedTabClass=null;
        }
        if (tick==172) Shot("LayoutSettings");
        if (tick==177)
        {
            s.colors=false; s.progress=false; s.projectIcons=false;
            s.pulses=false; s.hover=false; s.smooth=false; s.styledTabs=false; s.chain=false;
            s.gap=36; s.gutter=80; s.scrollSpeed=160; s.brightness=70; s.pulseSpeed=120;
        }
        if (tick==184) Shot("LayoutOptions");
        if (tick==191)
        {
            s.badges=false;
            dialog.Close(false);
            var result=LoadedModManager.ReadModSettings<LayoutSettings>(mod.Content.FolderName,mod.GetType().Name);
            if(result.badges || result.projectIcons || result.colors || result.progress || result.smooth || result.styledTabs || result.chain ||
               result.hover || result.pulses || result.gap!=36 || result.gutter!=80 || result.scrollSpeed!=160 ||
               result.brightness!=70 || result.pulseSpeed!=120) throw new Exception("Settings roundtrip failed.");
            Log.Message("[LayoutProbe] Settings roundtrip OK");
            var tab=(Window)MainButtonDefOf.Research.TabWindow;
            if(Find.MainTabsRoot.OpenTab!=MainButtonDefOf.Research) Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Research,false);
            tab.CurTab=ResearchTabDefOf.Main;
            Offset(tab)=Vector2.zero;
            AccessTools.FieldRefAccess<Window,ResearchProjectDef>("selectedProject")(tab)=null;
        }
        if(tick==197)
        {
            var tab=(Window)MainButtonDefOf.Research.TabWindow;
            var page=Pages.Get(tab,ResearchTabDefOf.Main);
            if(!VanillaResearchLayout.Page.External && page.Cards.Values.First().Width!=174) throw new Exception("Icon column not removed.");
            Check(page,"Settings changed");
            Shot("LayoutCustom");
        }
        if(tick==205)
        {
            s.Reset();
            mod.WriteSettings();
            var defaults=LoadedModManager.ReadModSettings<LayoutSettings>(mod.Content.FolderName,mod.GetType().Name);
            if(!defaults.badges || !defaults.projectIcons || !defaults.progress || !defaults.colors || !defaults.smooth || !defaults.styledTabs || !defaults.chain ||
                !defaults.hover || !defaults.pulses || defaults.gap!=32 || defaults.gutter!=104 || defaults.pulseSpeed!=100 ||
                defaults.scrollSpeed!=100 || defaults.brightness!=100) throw new Exception("Defaults failed.");
            Log.Message("[LayoutProbe] Restore defaults OK");
        }
    }
    private static Type savedTabClass;
    private double captureStart;
    private int sample;
    private bool finished;
    private void Capture(Window w)
    {
        double clock=Time.realtimeSinceStartupAsDouble;
        if (captureStart==0) captureStart=clock;
        double elapsed=clock-captureStart;
        if (elapsed>4.5 || sample>=136)
        {
            finished=true;
            return;
        }
        if (elapsed < sample/30.0) return;
        string pick=elapsed<2.35 ? "RR_Fire" : "RR_Agriculture";
        var project=Pages.Get(w,ResearchTabDefOf.Main).Cards.Keys.FirstOrDefault(p=>p.defName==pick);
        if (project!=null) w.Select(project);
        Shot("Motion"+sample.ToString("D3"));
        Log.Message("[FlowTime] "+sample+" "+elapsed.ToString("F5",System.Globalization.CultureInfo.InvariantCulture));
        sample++;
    }
    private static int draws;
    private static bool checkedCoords;
    private static readonly AccessTools.FieldRef<Window,Vector2> Offset =
        AccessTools.FieldRefAccess<Window,Vector2>("rightScrollPosition");
    public LayoutProbe(Game game) {}
    public override void StartedNewGame()
    {
        if (!GenCommandLine.CommandLineArgPassed("layoutprobe") || !GenCommandLine.CommandLineArgPassed("quicktest")) return;
        var pack=LoadedModManager.GetMod<ResearchLayoutMod>().Content;
        var conflict=pack.ModMetaData.IncompatibleWith?.FirstOrDefault(id=>ModsConfig.IsActive(id));
        if (conflict!=null)
        {
            if (Harmony.HasAnyPatches(ResearchLayoutMod.Id))
                Log.Error("[LayoutProbe] Patches active alongside "+conflict);
            else Log.Message("[LayoutProbe] Conflict guard OK for "+conflict);
            Application.Quit();
            return;
        }
        var h = new Harmony("kirillos.layoutprobe");
        h.Patch(AccessTools.Method(typeof(Window),"DrawRightRect"),
            prefix:new HarmonyMethod(typeof(LayoutProbe),nameof(StartSample)),
            postfix:new HarmonyMethod(typeof(LayoutProbe),nameof(EndSample)));
        h.Patch(AccessTools.Method(typeof(Window),"ListProjects"),postfix:new HarmonyMethod(typeof(LayoutProbe),nameof(Drawn)));
        h.Patch(AccessTools.Method(typeof(Tutor),"TutorOnGUI"),prefix:new HarmonyMethod(typeof(LayoutProbe),nameof(HideTutorial)));
        h.Patch(AccessTools.Method(typeof(VanillaResearchLayout.Page),"DrawLink"),
            transpiler:new HarmonyMethod(typeof(LayoutProbe),nameof(ProbeLink)));
        h.Patch(AccessTools.Method(typeof(VanillaResearchLayout.Page),"Sidebar"),
            transpiler:new HarmonyMethod(typeof(LayoutProbe),nameof(ProbeLink)));
        frame = 1;
    }
    // Test only the sidebar hit target. No global input or mouse movement.
    private static bool pressLink,pressHome;
    private static int skipRows;
    private static Rect pressed;
    private static IEnumerable<CodeInstruction> ProbeLink(IEnumerable<CodeInstruction> code)
    {
        var click=AccessTools.Method(typeof(Widgets),"ButtonInvisible",new[]{typeof(Rect),typeof(bool)});
        foreach (var op in code)
        {
            if (op.Calls(click)) op.operand=AccessTools.Method(typeof(LayoutProbe),nameof(LinkClick));
            yield return op;
        }
    }
    private static bool LinkClick(Rect row,bool sound)
    {
        bool click=Widgets.ButtonInvisible(row,sound);
        if (Event.current.type!=EventType.Repaint) return click;
        if (row.width<140)
        {
            if (!pressHome) return click;
            pressHome=false;
            return true;
        }
        if (!pressLink) return click;
        if (skipRows>0) { skipRows--; return click; }
        pressLink=false;
        pressed=row;
        return true;
    }
    static bool HideTutorial() => false;
    static void Shot(string name)
    {
        AccessTools.Field(typeof(ScreenshotTaker),"suppressMessage").SetValue(null,true);
        ScreenshotTaker.TakeNonSteamShot(name);
    }
    static void Drawn(Window __instance)
    {
        draws++;
        if (checkedCoords) return;
        checkedCoords = true;
        var page = ProjectPatch.Active ?? throw new Exception("No layout during draw");
        foreach (var (p,n) in page.Cards)
            if (Math.Abs(p.ResearchViewX * 190 - n.X) > .05 || Math.Abs(p.ResearchViewY * 100 - n.Y - VanillaResearchLayout.Page.Header) > .05)
                throw new Exception("Icon misalignment " + p.defName);
        Log.Message("[LayoutProbe] Coordinate check OK");
    }
    static int CheckCrossings(Layout graph)
    {
        int count=0;
        foreach (var (a,b) in graph.Paths.Keys)
        {
            var route=new VanillaResearchLayout.Page.Route(graph,a,b);
            for (int i=0;i<route.Ends.Count;i++)
            {
                float edge=route.Points[route.Ends[i]].x;
                if (route.FirstVisible(edge)!=i || route.FirstVisible(edge+.25f)!=i+1)
                    throw new Exception("Incorrect clipping at "+edge);
            }
            if (a.Era==b.Era) continue;
            foreach(var band in graph.Bands.Skip(1))
            {
                if (band.Left<=a.X || band.Left>b.X) continue;
                int x=graph.Separators[band.Left];
                int index=route.Ends.FindIndex(e=>route.Points[e].x>=x);
                if (index<0 || index+1>=route.Ends.Count) throw new Exception("Missing crossing");
                int start=index==0 ? 0 : route.Ends[index-1], end=route.Ends[index];
                var p=route.Points[start];
                var q=route.Points[end];
                if (p.x>=x || q.x<x+6 || p.y!=q.y || end!=start+1 ||
                    route.Points[route.Ends[index+1]].x!=band.Left || band.Left-q.x<Math.Max(54,Layout.Gutter))
                    throw new Exception("Early split or short turn at "+x+" from "+p+" to "+q);
                if (Math.Abs(route.At(route.Distance[start]+x-p.x).y-p.y)>.01f)
                    throw new Exception("Pulse left the line");
                count++;
            }
        }
        return count;
    }

    static void CheckEraGap(int approach,int turn)
    {
        int gutter=Layout.Gutter;
        int minLead=(gutter+2)/4;
        int maxExtra=Math.Min(gutter*3/4,80);
        if (approach<minLead || approach>minLead+(maxExtra+4)/8 || turn<Math.Max(54,gutter))
            throw new Exception($"Invalid era spacing at gutter {gutter}: approach {approach}, turn {turn}");
        int gap=approach+Layout.LeadIn+turn;
        if (gutter==104 && (gap<136 || gap>193))
            throw new Exception($"Unexpected default era gap: {gap}");
    }

    static void Check(VanillaResearchLayout.Page page,string key)
    {
        var g = page.Graph;
        if (VanillaResearchLayout.Page.HeaderHit(0,100).yMax>VanillaResearchLayout.Page.Header)
            throw new Exception("Era header intercepts first row clicks");
        Log.Message($"[LayoutProbe] {key} {CheckCrossings(g)} straight divider crossings OK");
        for(int i=1;i<g.Bands.Count;i++)
        {
            var before=g.Bands[i-1]; var after=g.Bands[i];
            int cut=g.Separators[after.Left];
            int approach=cut-before.Right, turn=after.Left-cut-Layout.LeadIn;
            CheckEraGap(approach,turn);
            if (page.Anomaly && g.Divider!=cut) throw new Exception("Anomaly background shifted");
            int n=g.Paths.Keys.Count(link=>link.Item1.X<cut && link.Item2.X>cut);
            Log.Message($"[LayoutProbe] {key} boundary {before.Era}->{after.Era} at {cut}: {n} links OK, gap {after.Left-before.Right}, bend {turn}");
        }
        int gap = int.MaxValue;
        foreach (var b in g.Bands) Log.Message($"[LayoutProbe] {key} era {b.Era} start {b.Left}, end {b.Right}.");
        if (g.Height + VanillaResearchLayout.Page.Header > page.Available) throw new Exception("Oversized group");
        foreach (var (p,n) in page.Cards)
            if (!g.Bands.Any(b=>b.Era == n.Era && n.X >= b.Left && n.X+n.Width <= b.Right)) throw new Exception("Not in era");
        foreach (var a in page.Cards.Values)
        {
            if (a.X < Layout.SidePad || a.Y < 0 || a.X+a.Width > g.Width-Layout.SidePad || a.Y+a.Height > g.Height)
                throw new Exception("Out of bounds: " + a.Id);
            foreach (var b in page.Cards.Values.Where(v=>v!=a && v.X==a.X && v.Y>=a.Y))
                gap = Math.Min(gap,b.Y-a.Y-a.Height);
            foreach (var parent in a.Parents)
                if (parent.Column >= a.Column) Log.Warning("[LayoutProbe] backward edge "+parent.Id+" -> "+a.Id);
        }
        var missing = page.Cards.Keys.Where(p=>VanillaResearchLayout.Page.Resolve(p)==null).Select(p=>p.defName);
        Log.Message("[LayoutProbe] Book fallback "+key+" "+string.Join(",",missing));
        if (gap < Layout.Gap) throw new Exception("Invalid gap " + gap);
        Log.Message($"[LayoutProbe] {key} {page.Cards.Count} cards, {g.Width}x{g.Height}, min gap {(gap==int.MaxValue ? "n/a" : gap.ToString())}, {g.Paths.Count} paths, divider {g.Divider}.");
    }

    static void CheckPacking()
    {
        // Two cards per column. A first-fit pass would put the branch
        // last and need a fourth column just for its child.
        Node Card(int i) => new Node("card"+i,212,52,i,i);
        var fork=Enumerable.Range(0,5).Select(Card).ToList();
        for (int i=1;i<=3;i++) fork[i].Require(fork[0]);
        fork[4].Require(fork[3]);
        var packed=new Layout(fork,104+Layout.Gap,false);
        if (fork.Max(n=>n.Column)!=2 || packed.Paths.Count!=4 ||
            fork.Any(n=>n.Parents.Any(p=>p.Column>=n.Column)))
            throw new Exception("Long branch not packed in three columns");

        var isolated=Enumerable.Range(0,5).Select(Card).ToList();
        _=new Layout(isolated,208+3*Layout.Gap,false);
        if (!isolated.GroupBy(n=>n.Column).Select(c=>c.Count()).OrderBy(x=>x).SequenceEqual(new[]{2,3}))
            throw new Exception("Unbalanced isolated cards");

        // Add the longest edge first. Shorter paths reuse only its prefix.
        var chain=Enumerable.Range(0,5).Select(Card).ToList();
        chain[4].Require(chain[0]);
        chain[3].Require(chain[0]);
        for (int i=1;i<chain.Count;i++) chain[i].Require(chain[i-1]);
        var graph=new Layout(chain,525,false);
        var trunk=graph.Paths[(chain[0],chain[4])];
        if (trunk.Count!=3 || !trunk.Take(2).SequenceEqual(graph.Paths[(chain[0],chain[3])]))
            throw new Exception("Shared trunk changed with input order");
        Log.Message("[LayoutProbe] Compact fork, balanced rows and shared trunks OK");
    }

    static void Stress()
    {
        CheckPacking();
        Rect view = new Rect(0,0,1200,700), wide = new Rect(0,0,2000,686), tall = new Rect(0,0,2000,1100);
        Vector2 wheel = new Vector2(0,35);
        if (ScrollPatch.Move(view,Vector2.zero,wide,wheel).x != 35 ||
            ScrollPatch.Move(view,Vector2.zero,tall,wheel).x != 35 ||
            ScrollPatch.Move(view,new Vector2(30,10),tall,wheel).y != 0 ||
            ScrollPatch.Move(view,Vector2.zero,tall,-wheel).x != 0)
            throw new Exception("Wheel failed");
        foreach (string key in new[]{"Neolithic","Medieval","Industrial","Spacer","Ultra","Archotech","Undefined","Animal","Basic","Advanced","Next","Back","Bloom"})
        {
            var icon = ContentFinder<Texture2D>.Get("VRL/Badges/"+key,false);
            if (icon==null || icon==BaseContent.BadTex || icon.width<28) throw new Exception("Art not loaded: "+key);
        }
        var symbolCases=new (string title,string expected)[] {
            ("VanillaExpanded","Layers"), ("VFE_Farming","Leaf"), ("VCE_Cooking","Food"),
            ("BrewingExpanded","Brew"), ("HospitalResearch","Health"), ("Factory","Plant"),
            ("Энергетика","Energy"), ("Электроника","Chip"), ("Architecture","House"),
            ("Defense","Shield"), ("GeneEditing","Gene"), ("Одежда","Cloth"), ("Laboratory","Flask"),
            ("Storage","Crate"), ("Exploration","Compass"), ("Psionics","Spark"),
            ("Animals","Animal"), ("Medieval","Medieval"), ("Tribal","Neolithic"), ("Spaceships","Spacer"),
            ("UnrelatedCategory","Layers")
        };
        foreach (var (title,expected) in symbolCases)
        {
            var tab=new ResearchTabDef { defName=title, label=title };
            string key=TabSymbols.Resolve(tab,new List<ResearchProjectDef>());
            if (key!=expected) throw new Exception($"Tab icon {title}: {key}, expected {expected}");
            var icon=VanillaResearchLayout.Page.Art(TabSymbols.Texture(key));
            if (icon==null || icon==BaseContent.BadTex || icon.width<28) throw new Exception("Missing tab icon "+key);
        }
        var testTab=new ResearchTabDef { defName="CustomCollection",label="Misc" };
        var example=new List<ResearchProjectDef>();
        foreach (string name in new[]{"Kitchen","CookingBasics","Exploration"})
            example.Add(new ResearchProjectDef {defName=name,tab=testTab});
        if (TabSymbols.Resolve(testTab,example)!="Food") throw new Exception("Majority icon failed");
        example.Add(new ResearchProjectDef {defName="Architecture",tab=testTab});
        if (TabSymbols.Resolve(testTab,example)!="Layers") throw new Exception("Mixed icon failed");
        testTab.modExtensions=new List<DefModExtension>{new TabIcon {symbol="Spark"}};
        if (TabSymbols.Resolve(testTab,example)!="Spark") throw new Exception("Explicit icon failed");
        Log.Message("[LayoutProbe] Header art, 21 tab types, majority, fallback, override and wheel OK");
        // Measure the antialiased profile on a horizontal run. At the first
        // pixel of a steep fork the bend already covers neighbouring pixels.
        var straight=new Color32[8];
        Stroke.Rasterize(straight,1,0,0,new[]{new Vector2(0,4),new Vector2(1,4)},0,1);
        if (straight[3].a is <180 or >210 || straight[3].a!=straight[4].a ||
            straight[2].a>20 || straight[2].a!=straight[5].a)
            throw new Exception("Unexpected straight stroke weight");
        int crossings=0;
        int previous=ResearchLayoutMod.Options.gutter;
        for (int seed = 0; seed < 24; seed++)
        {
            ResearchLayoutMod.Options.gutter=(seed%3) switch {0=>40,1=>104,_=>140};
            var root=new Node("root",212,52,0,0);
            var fan=new List<Node> { root };
            for(int i=1;i<=7;i++)
            {
                var leaf=new Node("leaf"+i,212,52,1,i,seed%2);
                leaf.Require(root);
                fan.Add(leaf);
            }
            var spread=new Layout(fan,800,false);
            int start=seed%2==0 ? root.X+root.Width : spread.Separators[fan[1].X]+Layout.LeadIn;
            if (fan[1].X-start<=Layout.Gutter) throw new Exception("Crowded branch");
            if (seed%2==1)
            {
                var a=new Node("a",212,52,0,0);
                var b=new Node("b",212,52,1,0,1);
                b.Require(a);
                var simple=new Layout(new List<Node>{a,b},800,false);
                int simpleLead=simple.Separators[b.X]-a.X-a.Width;
                int fanLead=spread.Separators[fan[1].X]-root.X-root.Width;
                CheckEraGap(simpleLead,b.X-simple.Separators[b.X]-Layout.LeadIn);
                CheckEraGap(fanLead,fan[1].X-start);
                if (fanLead<=simpleLead || fanLead>=fan[1].X-spread.Separators[fan[1].X])
                    throw new Exception("Era spacing did not adapt to branching");
                if (b.X-simple.Separators[b.X] != Layout.LeadIn+Math.Max(54,Layout.Gutter))
                    throw new Exception("Unexpected turn space for a straight link");
            }
            if (seed<6)
            {
                int width=fan[1].X-start;
                var merged=new Color32[width*spread.Height];
                var single=new Color32[merged.Length];
                var expected=new byte[merged.Length];
                foreach (var leaf in fan.Skip(1))
                {
                    var fork=new VanillaResearchLayout.Page.Route(spread,root,leaf);
                    int from=fork.Ends.Count==1 ? 0 : fork.Ends[0];
                    Array.Clear(single,0,single.Length);
                    foreach(var mask in new[]{single,merged})
                        Stroke.Rasterize(mask,width,start,VanillaResearchLayout.Page.Header,
                            fork.Points,from,fork.Ends[^1]);
                    for(int i=0;i<single.Length;i++) expected[i]=Math.Max(expected[i],single[i].a);
                }
                int center=(spread.Height-1-root.Mid)*width;
                if (merged[center].a<straight[3].a)
                    throw new Exception("Missing stroke at fork");
                for(int i=0;i<merged.Length;i++)
                    if (merged[i].a!=expected[i]) throw new Exception("Uneven stroke at fork");
            }
            foreach(var leaf in fan.Skip(1))
            {
                var path=new VanillaResearchLayout.Page.Route(spread,root,leaf);
                for(int i=1;i<path.Points.Length;i++)
                    if (path.Points[i].x<=path.Points[i-1].x ||
                        (path.Points[i].y-path.Points[i-1].y)*(leaf.Mid-root.Mid)<0)
                        throw new Exception("Reversed bend");
            }
            var random = new System.Random(seed);
            var nodes = new List<Node>();
            for (int i = 0; i < 180; i++)
            {
                var n = new Node(i.ToString(),random.Next(140,200),random.Next(40,123),random.Next(14),random.Next(100),random.Next(5));
                nodes.Add(n);
                if (i>0 && i%5 != 0) n.Require(nodes[random.Next(i)]);
                if (i>2 && i%3 == 0) n.Require(nodes[random.Next(i)]);
            }
            if (seed % 2 == 0) { nodes[0].Require(nodes[1]); nodes[1].Require(nodes[0]); }
            var result = new Layout(nodes,650,false);
            crossings+=CheckCrossings(result);
            foreach (var lane in result.Paths.Values.SelectMany(p=>p))
                if (lane.Mid<0 || lane.Mid>=result.Height) throw new Exception("Lane outside tree");
            foreach (var a in nodes)
            foreach (var b in nodes)
            {
                if (a.Y < 0 || a.Y+a.Height > 650) throw new Exception("Overflow");
                if (a.Column == b.Column && a!=b && a.Y<=b.Y && a.Y+a.Height+Layout.Gap > b.Y)
                    throw new Exception("Overlap in seed " + seed);
                if (a.Column < b.Column && a.X + a.Width > b.X-Layout.Gutter)
                    throw new Exception("Gutter in seed " + seed);
            }
        }
        ResearchLayoutMod.Options.gutter=previous;
        if (crossings==0) throw new Exception("No crossings tested");
        Log.Message($"[LayoutProbe] 24 synthetic trees OK, {crossings} straight crossings OK");
    }

    private ResearchProjectDef goal,active;
    private ResearchProjectDef link;

    private static ResearchProjectDef CheckTab(VanillaResearchLayout.Page page,string tab)
    {
            ResearchProjectDef candidate=null;
            int longest=0;
            foreach (var p in page.Cards.Keys)
            {
                var expected=new HashSet<ResearchProjectDef>();
                void Walk(ResearchProjectDef q)
                {
                    if (q==null || !page.Cards.ContainsKey(q) || q.IsHidden || !expected.Add(q) || q.prerequisites==null) return;
                    foreach (var r in q.prerequisites) Walk(r);
                }
                Walk(p);
                page.UpdateChain(p);
                if (!expected.SetEquals(page.Chain)) throw new Exception("Chain mismatch "+p.defName);
                int count=expected.Count(q=>q!=p && !q.IsFinished);

                if (!p.IsFinished && count>longest) { candidate=p; longest=count; }
            }
            page.UpdateChain(null);
            Log.Message($"[LayoutProbe] {tab} chain OK for {page.Cards.Count} projects, longest pending list {longest}");
            return candidate;
    }

    private void CheckChain(Window w)
    {
        var page=Pages.Get(w,ResearchTabDefOf.Main);
        if (frame==226)
        {
            foreach (var tab in w.VisibleResearchProjects.Select(p=>p.tab).Distinct())
                if (tab!=null && tab!=ResearchTabDefOf.Main) CheckTab(Pages.Get(w,tab),tab.defName);
            goal=CheckTab(page,"Main");
            if (goal==null) throw new Exception("Missing multi-step chain");
            active=Find.ResearchManager.GetProject(null);
            w.Select(goal);
            Pages.Visit(w,goal,goal);
        }
        if (frame==229 || frame==252 || frame==274 || frame==292 || frame==311 || frame==329)
        {
            var current=Pages.Measured(w) ?? throw new Exception("Unmeasured destination");
            Traverse.Create(current).Field("started").SetValue(Time.realtimeSinceStartupAsDouble-.5);
            current.AnimateScroll(w);
        }
        if (frame==245) Shot("LayoutChain");
        if (frame==248 || frame==307)
        {
            var current=Pages.Measured(w);
            link=goal.prerequisites.First(p=>current.IsLink(w,p));
            if (frame==307 && (link.defName!="Smithing" || link.tab==goal.tab))
                throw new Exception("Expected Smithing on the other tab");
            pressLink=true;
        }
        if (frame==264 || frame==282 || frame==320 || frame==338)
        {
            bool returning=frame==282 || frame==338;
            var target=returning ? goal : link;
            var current=Pages.Measured(w);
            if (w.CurTab!=target.tab || Pages.Preview!=(returning ? null : link) ||
                pressLink || pressHome || pressed.width<150 || pressed.height<12 ||
                VanillaResearchLayout.Page.Selected(w)!=goal || Find.ResearchManager.GetProject(null)!=active)
                throw new Exception("Sidebar click/selection failed at "+frame+" for "+target.defName+" on "+w.CurTab);
            var card=current.Cards[target];
            float expected=Math.Clamp(card.X+(card.Width-current.ViewWidth)*.5f,0,Math.Max(0,current.Graph.Width-current.ViewWidth));
            if (Math.Abs(Offset(w).x-expected)>1 || Offset(w).y!=0)
                throw new Exception($"Invalid jump {Offset(w)} expected {expected}");
            Log.Message($"[LayoutProbe] Sidebar OK {goal.defName} -> {target.defName} ({w.CurTab.defName}), unchanged selection");
            Shot(frame==264 ? "LayoutLink" : frame==282 ? "LayoutReturn" : frame==320 ? "LayoutSmithing" : "LayoutCrossReturn");
        }
        if (frame==269 || frame==325) pressHome=true;
        if (frame==284) ResearchLayoutMod.Options.chain=false;
        if (frame==287)
        {
            if (page.Chain.Count!=0 || page.IsLink(w,link)) throw new Exception("Chain still active");
            ResearchLayoutMod.Options.chain=true;
            goal=w.VisibleResearchProjects.FirstOrDefault(p=>p.defName=="VFES_SiegeEquipment");
            if (goal==null) { frame=341; return; }
            var smithing=goal.prerequisites.Single(p=>p.defName=="Smithing");
            if (smithing.IsFinished)
            {
                if (!GenCommandLine.CommandLineArgPassed("quicktest")) throw new Exception("Requires test colony");
                Log.Message("[LayoutProbe] Setting Smithing to unfinished in quicktest only");
                AccessTools.FieldRefAccess<ResearchManager,Dictionary<ResearchProjectDef,float>>("progress")(Find.ResearchManager).Remove(smithing);
            }
            w.Select(goal);
            Pages.Visit(w,goal,goal);
        }
        if (frame==303) Shot("LayoutSiege");
    }

    private ResearchProjectDef[] rows;
    private float lastBottom;
    private void CheckRows(Window w)
    {
        if (frame==341)
        {
            if (!GenCommandLine.CommandLineArgPassed("quicktest")) throw new Exception("Test colony required");
            goal=w.VisibleResearchProjects.Single(p=>p.defName=="HeavyTurrets");
            rows=goal.prerequisites.Concat(goal.hiddenPrerequisites).ToArray();
            if (rows.Length!=3) throw new Exception("Unexpected row count");
            var progress=AccessTools.FieldRefAccess<ResearchManager,Dictionary<ResearchProjectDef,float>>("progress")(Find.ResearchManager);
            foreach (var p in rows) progress.Remove(p);
            w.Select(goal);
            Pages.Visit(w,goal,goal);
        }
        int i=(frame-341)/24,step=(frame-341)%24;
        if (i>=3) return;
        if (step==3) { skipRows=i; pressLink=true; }
        if (step==6 || step==17)
        {
            var current=Pages.Measured(w);
            Traverse.Create(current).Field("started").SetValue(Time.realtimeSinceStartupAsDouble-.5);
            current.AnimateScroll(w);
        }
        if (step==11 || step==21)
        {
            var target=step==11 ? rows[i] : goal;
            var current=Pages.Measured(w);
            var card=current.Cards[target];
            float x=Math.Clamp(card.X+(card.Width-current.ViewWidth)*.5f,0,Math.Max(0,current.Graph.Width-current.ViewWidth));
            if (pressHome || pressLink || Pages.Preview!=(step==11 ? target : null) ||
                VanillaResearchLayout.Page.Selected(w)!=goal || Find.ResearchManager.GetProject(null)!=active ||
                Math.Abs(Offset(w).x-x)>1 || Offset(w).y!=0) throw new Exception("Wrong row at "+frame);
            if (step==11)
            {
                if (pressed.y<lastBottom-.01f) throw new Exception("Overlapping sidebar links");
                lastBottom=pressed.yMax;
                Shot("LayoutRow"+(i+1));
            }
            Log.Message($"[LayoutProbe] Row {i+1} {target.defName} OK {pressed}");
        }
        if (step==14) pressHome=true;
    }

    // The test colony is paused. Exercise a partial project and completion
    // without advancing the simulation or granting unlocks to a real game.
    private void CheckProgress(Window w)
    {
        if (!GenCommandLine.CommandLineArgPassed("quicktest")) throw new Exception("Test colony required");
        var page=Pages.Measured(w);
        var project=rows[1];
        var manager=Find.ResearchManager;
        var progress=AccessTools.FieldRefAccess<ResearchManager,Dictionary<ResearchProjectDef,float>>("progress")(manager);
        if (frame==414)
        {
            foreach (var prerequisite in project.prerequisites)
                progress[prerequisite]=prerequisite.Cost;
            progress[rows[0]]=rows[0].Cost;
            progress[project]=project.Cost*.45f;
            AccessTools.FieldRefAccess<ResearchManager,ResearchProjectDef>("currentProj")(manager)=project;
            var n=page.Cards[project];
            Offset(w).x=Math.Clamp(n.X+(n.Width-page.ViewWidth)*.50f,0,Math.Max(0,page.Graph.Width-page.ViewWidth));
        }
        if (frame==433)
        {
            if (page.StepCount(w,goal)!=(1,3) || !manager.IsCurrentProject(project) ||
                Math.Abs(project.ProgressPercent-.45f)>.001f || page.IsLink(w,rows[0]) ||
                !page.IsLink(w,project) || VanillaResearchLayout.Page.Percent(.9999f)!=99 ||
                VanillaResearchLayout.Page.Percent(0)!=0) throw new Exception("Partial progress failed");
            Shot("LayoutProgress");
        }
        if (frame==436)
        {
            progress[project]=project.Cost;
            AccessTools.FieldRefAccess<ResearchManager,ResearchProjectDef>("currentProj")(manager)=active;
        }
        if (frame==440)
        {
            var flashes=Traverse.Create(page).Field("completedAt").GetValue<Dictionary<ResearchProjectDef,double>>();
            if (page.StepCount(w,goal)!=(2,3) || page.IsLink(w,project) || !flashes.ContainsKey(project))
                throw new Exception("Completion state failed");
            Shot("LayoutComplete");
            Log.Message("[LayoutProbe] Progress, completion and direct requirements 1/3 -> 2/3 OK");
        }
        if (frame==442)
        {
            ResearchLayoutMod.Options.pulses=false;
            ResearchLayoutMod.Options.colors=false;
        }
        if (frame==448)
        {
            if (Traverse.Create(page).Field("completedAt").GetValue<Dictionary<ResearchProjectDef,double>>().Count!=0)
                throw new Exception("Completion animation did not stop");
            Shot("LayoutNeutral");
        }
        if (frame==450)
        {
            ResearchLayoutMod.Options.pulses=true;
            ResearchLayoutMod.Options.colors=true;
            goal=w.VisibleResearchProjects.Single(p=>p.defName=="PrecisionRifling");
            var gas=rows.Single(p=>p.defName=="GasOperation");
            foreach (var prerequisite in gas.prerequisites)
                progress[prerequisite]=prerequisite.Cost;
            progress[gas]=gas.Cost*.65f;
            AccessTools.FieldRefAccess<ResearchManager,ResearchProjectDef>("currentProj")(manager)=gas;
            w.Select(goal);
            var a=page.Cards[gas];
            var b=page.Cards[goal];
            Offset(w).x=Math.Clamp((a.X+b.X+b.Width-page.ViewWidth)*.5f,0,Math.Max(0,page.Graph.Width-page.ViewWidth));
        }
        if (frame==485)
        {
            if (!page.Chain.Any(p=>p.IsFinished) || !page.Chain.Any(p=>p!=goal && !p.IsFinished))
                throw new Exception("Mixed chain failed");
            Shot("LayoutMixed");
            Log.Message("[LayoutProbe] Mixed completed and pending research OK");
        }
    }

    // Some mods (for example Semi-Random Research) let the Research tab open their own
    // window. Capture it, then switch to the standard research window through that mod's
    // own switcher so the layout checks still run with such mods enabled.
    private static void EnsureStandardWindow()
    {
        if (MainButtonDefOf.Research.TabWindow is Window) return;
        var other=MainButtonDefOf.Research.TabWindow;
        if (other==null) throw new Exception("Missing research tab window");
        Log.Message("[LayoutProbe] Research tab opens "+other.GetType().FullName);
        var switcher=AccessTools.TypeByName("CM_Semi_Random_Research.ResearchTabWindowSwitcher");
        var method=switcher==null ? null : AccessTools.Method(switcher,"SwitchToPreferredTree",new[]{typeof(Verse.Window)});
        if (method==null) throw new Exception("No known switch from "+other.GetType().FullName+" to the standard research window.");
        method.Invoke(null,new object[]{other});
        Log.Message("[LayoutProbe] Switched to standard research window via "+switcher.FullName+".SwitchToPreferredTree");
    }

    private void CheckNavigation(Window w)
    {
        void Expect(float x)
        {
            if (Math.Abs(Offset(w).x-x)>1 || Offset(w).y!=0)
                throw new Exception($"Position at {frame}: {Offset(w)} expected {x}");
        }
        if (frame==490)
        {
            foreach (int width in new[]{100,180,375,780,1400,2400})
            for (int count=1;count<=80;count++)
            for (int activeIndex=0;activeIndex<count;activeIndex++)
            {
                int slots=ResearchTabs.Slots(width,count);
                var ids=Enumerable.Range(0,slots).Select(i=>ResearchTabs.Index(i,slots,activeIndex)).ToArray();
                if (!ids.Contains(activeIndex) || ids.Distinct().Count()!=slots || ids.Any(i=>i<0 || i>=count))
                    throw new Exception("Invalid tab slots");
            }
            Offset(w)=new Vector2(411,0);
        }
        if (frame==496 && ModsConfig.AnomalyActive) w.CurTab=ResearchTabDefOf.Anomaly;
        if (frame==500 && ModsConfig.AnomalyActive) Offset(w)=new Vector2(213,0);
        if (frame==506 && ModsConfig.AnomalyActive) w.CurTab=ResearchTabDefOf.Main;
        if (frame==511)
        {
            Expect(411);
            if (ModsConfig.AnomalyActive) w.CurTab=ResearchTabDefOf.Anomaly;
        }
        if (frame==517)
        {
            Expect(ModsConfig.AnomalyActive ? 213 : 411);
            Find.MainTabsRoot.EscapeCurrentTab(false);
        }
        if (frame==522) Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Research,false);
        if (frame==528)
        {
            if (ModsConfig.AnomalyActive && w.CurTab!=ResearchTabDefOf.Anomaly)
                throw new Exception("Wrong tab after reopening");
            Expect(ModsConfig.AnomalyActive ? 213 : 411);
            Log.Message("[LayoutProbe] Adaptive tabs, independent offsets and reopen OK");
            ResearchLayoutMod.Options.chain=false;
            ResearchTabs.GoToCurrent(w);
        }
        if (frame==532)
        {
            var page=Pages.Measured(w);
            Traverse.Create(page).Field("started").SetValue(Time.realtimeSinceStartupAsDouble-.5);
            page.AnimateScroll(w);
        }
        if (frame==539)
        {
            var page=Pages.Measured(w);
            var target=Find.ResearchManager.GetProject(null);
            if (target==null || target!=VanillaResearchLayout.Page.Selected(w) || w.CurTab!=target.tab)
                throw new Exception("Current research focus failed");
            var n=page.Cards[target];
            Expect(Math.Clamp(n.X+(n.Width-page.ViewWidth)*.5f,0,Math.Max(0,page.Graph.Width-page.ViewWidth)));
            ResearchLayoutMod.Options.chain=true;
            Shot("LayoutCurrent");
            Log.Message("[LayoutProbe] Current research jump OK");
        }
        if (frame==543)
        {
            var raw=(System.Collections.IEnumerable)AccessTools.Field(typeof(Window),"tabs").GetValue(w);
            var tabs=raw.Cast<TabRecord>().ToList();
            if (tabs.Count<10) return;
            int activeIndex=tabs.FindIndex(t=>t.Selected);
            var menu=ResearchTabs.More(tabs,4,activeIndex,false);
            if (menu.Count!=tabs.Count-4) throw new Exception("Missing overflow options");
            var expected=Traverse.Create(tabs[^1]).Field("def").GetValue<ResearchTabDef>();
            AccessTools.FieldRefAccess<FloatMenuOption,Action>("action")(menu[^1])();
            if (w.CurTab!=expected) throw new Exception("Overflow action failed");
            Log.Message($"[LayoutProbe] {tabs.Count} tabs, overflow action OK");
        }
        if (frame==550) Shot("LayoutOverflow");
    }

    private static void CheckChanges(Window w)
    {
        var list=w.VisibleResearchProjects;
        var page=Pages.Get(w,ResearchTabDefOf.Main);
        var item=page.Cards.Keys.First(p=>!p.IsHidden);
        var test=new ResearchProjectDef { prerequisites=new(){ item }, hiddenPrerequisites=new(){ item } };
        if (page.StepCount(w,test).total!=1) throw new Exception("Duplicate direct requirements counted");
        int index=list.IndexOf(item);
        list.RemoveAt(index);
        try
        {
            var changed=Pages.Get(w,ResearchTabDefOf.Main);
            if (changed==page || changed.Cards.ContainsKey(item) || changed.StepCount(w,test).total!=0)
                throw new Exception("Stale research after in-place removal");
        }
        finally { list.Insert(index,item); }
        var restored=Pages.Get(w,ResearchTabDefOf.Main);
        if (!restored.Cards.ContainsKey(item) || restored.StepCount(w,test).total!=1)
            throw new Exception("Missing research after in-place restore");
        Log.Message("[LayoutProbe] Live project list and duplicate requirements OK");
    }

    public override void GameComponentUpdate()
    {
        if (frame == 0 || LongEventHandler.AnyEventNowOrWaiting) return;
        frame++;
        try
        {
            if (frame == 20)
            {
                Find.TickManager.Pause();
                foreach (var modal in Find.WindowStack.Windows.Where(x=>x.layer == WindowLayer.Dialog).ToList())
                    Find.WindowStack.TryRemove(modal,false);
                Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Research,false);
            }
            if (frame == 22 && MainButtonDefOf.Research.TabWindow is not Window) Shot("CompatSemiRandomWindow");
            if (frame == 24) EnsureStandardWindow();
            if (frame < 30) return;
            var w = (Window)MainButtonDefOf.Research.TabWindow;
            if (frame == 40)
            {
                if (draws == 0 || ProjectPatch.Active != null) throw new Exception("Scope error: "+draws);
                var mainPage=Pages.Get(w,ResearchTabDefOf.Main);
                Check(mainPage,"Main");
                // Optional replay input for the standalone layout benchmark.
                if (GenCommandLine.CommandLineArgPassed("layoutsample"))
                    foreach (var n in mainPage.Cards.Values)
                        Log.Message(FormattableString.Invariant(
                            $"[LayoutSample] {n.Id}|{n.Width}|{n.Height}|{n.HintX:R}|{n.HintY:R}|{n.Era}|{string.Join(",",n.Parents.Select(p=>p.Id))}"));
                int prevRight=-1;
                foreach (var band in (System.Collections.IEnumerable)AccessTools.Field(typeof(VanillaResearchLayout.Page),"bands").GetValue(mainPage))
                {
                    int left=(int)AccessTools.Field(band.GetType(),"HeaderLeft").GetValue(band);
                    int right=(int)AccessTools.Field(band.GetType(),"HeaderRight").GetValue(band);
                    if (right<=left) throw new Exception("Empty era header");
                    if (prevRight<0 ? left!=0 : left!=prevRight+1) throw new Exception("Gap between era headers: "+prevRight+" -> "+left);
                    prevRight=right;
                }
                if (prevRight!=mainPage.Graph.Width) throw new Exception("Era header does not reach the graph edge");
                Log.Message("[LayoutProbe] Era headers flush and contiguous");
                {
                    int total=0, readable=0, trimmed=0, missing=0;
                    foreach (var p in mainPage.Cards.Keys)
                    {
                        if (p.IsHidden) continue;
                        var icon=VanillaResearchLayout.Page.Resolve(p);
                        Texture2D tex=icon as Texture2D ?? (icon as BuildableDef)?.uiIcon;
                        total++;
                        if (tex==null) { missing++; Log.Message("[IconProbe] missing "+p.defName); continue; }
                        if (tex.isReadable) readable++;
                        var uv=VanillaResearchLayout.Page.IconBounds(tex);
                        if (uv.width<.999f || uv.height<.999f) trimmed++;
                        Log.Message($"[IconProbe] {p.defName} -> {(icon is Texture2D ? "tex:"+tex.name : ((BuildableDef)icon).defName)} {tex.width}x{tex.height} readable={tex.isReadable} uv={uv.x:F3},{uv.y:F3},{uv.width:F3},{uv.height:F3}");
                    }
                    Log.Message($"[IconProbe] total={total} readable={readable} trimmed={trimmed} missing={missing}");
                }
                Shot("LayoutMain");
            }
            if (frame == 41)
            {
                var page = Pages.Get(w,ResearchTabDefOf.Main);
                var fire = page.Cards.Keys.FirstOrDefault(p=>p.defName=="RR_Fire");
                if (fire != null) w.Select(fire);
            }
            if (frame == 42 && !finished && GenCommandLine.CommandLineArgPassed("layoutmovie"))
            {
                Capture(w);
                frame=41;
                return;
            }
            if (frame == 42) Shot("LayoutFlow");
            if (frame == 43)
            {
                var page = Pages.Get(w,ResearchTabDefOf.Main);
                AccessTools.FieldRefAccess<Window,ResearchProjectDef>("selectedProject")(w) = null;
                if (page.Graph.Bands.Count>2)
                {
                    float goal=Math.Min(page.Graph.Width-page.ViewWidth,page.Graph.Separators[page.Graph.Bands[2].Left]+1);
                    var slide=Traverse.Create(page);
                    Offset(w)=Vector2.zero;
                    page.JumpTo(w,2);
                    slide.Field("started").SetValue(Time.realtimeSinceStartupAsDouble-.17);
                    slide.Field("jumping").SetValue(true);
                    page.AnimateScroll(w);
                    if (Math.Abs(Offset(w).x - goal*.5f)>goal*.1f) throw new Exception("Jump interpolation failed");
                    slide.Field("started").SetValue(Time.realtimeSinceStartupAsDouble-.5);
                    page.AnimateScroll(w);
                    if (Math.Abs(Offset(w).x-goal)>1f) throw new Exception("Jump target failed");
                    Log.Message("[LayoutProbe] Era jump easing OK");
                }
            }
            if (frame == 46) Shot("LayoutIndustry");
            if (frame == 48)
            {
                var page = Pages.Get(w,ResearchTabDefOf.Main);
                if (page.Graph.Bands.Count>1) Offset(w).x = page.Graph.Bands[1].Left - page.ViewWidth * .4f;
            }
            if (frame == 55) Shot("LayoutEras");
            if (frame == 56)
            {
                var page=Pages.Get(w,ResearchTabDefOf.Main);
                foreach (var b in page.Graph.Bands)
                    if (b.Era==(int)TechLevel.Spacer)
                        Offset(w).x=Math.Clamp(b.Left-page.ViewWidth*.55f,0,Math.Max(0,page.Graph.Width-page.ViewWidth));
            }
            if (frame == 59) Shot("LayoutSpacer");
            if (frame == 60 || frame == 63)
            {
                var p=Pages.Get(w,ResearchTabDefOf.Main);
                var b=p.Graph.Bands.FirstOrDefault(b=>b.Era==(int)(frame==60?TechLevel.Industrial:TechLevel.Ultra));
                if (b.Left>0) Offset(w).x=Math.Clamp(b.Left-p.ViewWidth*.5f,0,Math.Max(0,p.Graph.Width-p.ViewWidth));
            }
            if (frame == 62) Shot("LayoutIndustrialBorder");
            if (frame == 65) Shot("LayoutUltra");
            if (frame == 66) w.windowRect.yMin += 170;
            if (frame == 71)
            {
                var main = Pages.Get(w,ResearchTabDefOf.Main);
                var project = main.Cards.OrderByDescending(pair=>pair.Value.Y+pair.Value.X*0.2).First();
                w.Select(project.Key);
                AccessTools.FieldRefAccess<Window,ScrollPositioner>("scrollPositioner")(w).Arm(true);
                Log.Message($"[LayoutProbe] Focus {project.Key.defName} at {project.Value.X},{project.Value.Y}");
            }
            if (frame == 87)
            {
                Log.Message($"[LayoutProbe] Scroll {Offset(w)} draws {draws}");
                if (Offset(w).y != 0) throw new Exception("Vertical shift");
                Check(Pages.Get(w,ResearchTabDefOf.Main),"Reduced height");
                Shot("LayoutFocus");
            }
            if (frame == 99)
            {
                var page=Pages.Measured(w);
                page.Resume(w,page.Graph.Width);
            }
            if (frame == 105)
            {
                var page=Pages.Measured(w);
                var cards=page.Cards.Values;
                float margin=Offset(w).x+page.ViewWidth-cards.Max(n=>n.X+n.Width);
                if (cards.Min(n=>n.X)!=Layout.SidePad || Math.Abs(margin-Layout.SidePad)>1)
                    throw new Exception("Unbalanced outer margins: "+margin);
                Log.Message($"[LayoutProbe] Outer margins {Layout.SidePad} / {margin}");
                Shot("LayoutEnd");
            }
            if (frame == 108) w.windowRect.yMin -= 170;
            if (frame == 115 && ModsConfig.AnomalyActive)
            {
                checkedCoords = false;
                var page = Pages.Get(w,ResearchTabDefOf.Anomaly);
                Check(page,"Anomaly");
                var anomaly = ResearchTabDefOf.Anomaly;
                Find.ResearchManager.TabInfoVisible(anomaly);
                AccessTools.FieldRefAccess<ResearchManager,DefMap<ResearchTabDef,bool>>("tabInfoVisibility")(Find.ResearchManager)[anomaly] = true;
                AccessTools.FieldRefAccess<Window,ResearchProjectDef>("selectedProject")(w) = null;
                var records=(System.Collections.IEnumerable)AccessTools.Field(typeof(Window),"tabs").GetValue(w);
                records.Cast<TabRecord>().Single(t=>Traverse.Create(t).Field("def").GetValue<ResearchTabDef>()==anomaly).clickedAction();
                if (w.CurTab!=anomaly) throw new Exception("Tab callback failed");
            }
            if (frame == 136 && ModsConfig.AnomalyActive) Shot("LayoutAnomaly");
            if (frame == 145)
            {
                foreach(var tab in DefDatabase<ResearchTabDef>.AllDefs)
                {
                    Log.Message($"[LayoutProbe] Symbol {tab.defName} = {TabSymbols.Resolve(tab,w.VisibleResearchProjects)}");
                    if (tab == ResearchTabDefOf.Main || (ModsConfig.AnomalyActive && tab == ResearchTabDefOf.Anomaly)) continue;
                    var extra = Pages.Get(w,tab);
                    if (extra.Cards.Count == 0) continue;
                    Check(extra,tab.defName);
                    if (w.CurTab == ResearchTabDefOf.Main || w.CurTab == ResearchTabDefOf.Anomaly) w.CurTab = tab;
                    checkedCoords=false;
                }
            }
            if (frame == 151 && w.CurTab != ResearchTabDefOf.Main && (!ModsConfig.AnomalyActive || w.CurTab != ResearchTabDefOf.Anomaly)) Shot("LayoutExtra");
            if (frame == 152) Stress();
            if (frame >=156) CheckSettings(frame);
            if (frame == 210 || frame==224)
            {
                var search=AccessTools.FieldRefAccess<Window,QuickSearchWidget>("quickSearchWidget")(w);
                search.filter.Text=frame==210 ? w.VisibleResearchProjects.First(p=>p.tab==ResearchTabDefOf.Main && !p.IsHidden).label : "";
                AccessTools.Method(typeof(Window),"UpdateSearchResults").Invoke(w,null);
            }
            if (frame==221)
            {
                if(AccessTools.FieldRefAccess<Window,HashSet<ResearchProjectDef>>("matchingProjects")(w).Count==0)
                    throw new Exception("No search matches");
                Shot("LayoutSearch");
                Log.Message("[LayoutProbe] Search OK");
            }
            if (frame>=226 && frame<341) CheckChain(w);
            if (frame>=341 && frame<414) CheckRows(w);
            if (frame>=414 && frame<490) CheckProgress(w);
            if (frame>=490 && frame<553) CheckNavigation(w);
            if (frame==554) w.CurTab=ResearchTabDefOf.Main;
            if (frame==590) sampling=true;
            if (frame >= 710)
            {
                sampling=false;
                if (ticks.Count<50) throw new Exception("Missing repaint samples");
                ticks.Sort();
                bytes.Sort();
                double us=1e6/System.Diagnostics.Stopwatch.Frequency;
                Log.Message(FormattableString.Invariant(
                    $"[LayoutProbe] Repaints {ticks.Count} median={ticks[ticks.Count/2]*us:F1}us p95={ticks[ticks.Count*95/100]*us:F1}us median alloc={bytes[bytes.Count/2]}B"));
                CheckChanges(w);
                Log.Message("[LayoutProbe] Done.");
                frame = 0;
                Application.Quit();
            }
        }
        catch (Exception e) { Log.Error("[LayoutProbe] "+e); frame=0; Application.Quit(); }
    }
}


