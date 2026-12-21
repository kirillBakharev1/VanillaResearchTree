using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Window = RimWorld.MainTabWindow_Research;
using Project = Verse.ResearchProjectDef;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("LayoutProbe")]

namespace VanillaResearchLayout;

public sealed partial class ResearchLayoutMod : Mod
{
    internal const string Id = "kirillos.vanillaresearchlayout";
    public ResearchLayoutMod(ModContentPack pack) : base(pack)
    {
        Options=GetSettings<LayoutSettings>();
        // Use the same conflict list that RimWorld shows in its mod manager.
        var conflict=pack.ModMetaData?.IncompatibleWith?.FirstOrDefault(id=>ModsConfig.IsActive(id));
        if (conflict!=null)
        {
            Log.Warning($"[Vanilla Research Tree] Incompatible research UI {conflict} is active. Layout disabled.");
            return;
        }
        var harmony = new Harmony(Id);
        try
        {
            harmony.PatchAll(typeof(ResearchLayoutMod).Assembly);
            Log.Message("[Vanilla Research Tree] Enabled.");
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(Id);
            Log.Error("[Vanilla Research Tree] Unsupported research window. Using the original layout. " + ex);
        }
    }
}

[StaticConstructorOnStartup]
internal sealed partial class Page
{
    internal readonly Dictionary<Project,Node> Cards = new();
    internal readonly Layout Graph;
    private static readonly Func<Window,Project,string> Label =
        AccessTools.Method(typeof(Window),"GetLabel").CreateDelegate<Func<Window,Project,string>>();
    private static readonly Func<Project,float> IconWidth = IconMethod("GetProjectWidth");
    private static readonly Func<Project,float> IconSize = IconMethod("GetIconSize");

    private static Func<Project,float> IconMethod(string name)
    {
        if (!ModsConfig.IsActive("sk.researchicons")) return null;
        var method=AccessTools.TypeByName("Research_Icons.ResearchProjectIconResolver")?
            .GetMethod(name,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,
                null,new[]{typeof(Project)},null);
        if (method?.ReturnType==typeof(float) && !method.ContainsGenericParameters)
            return method.CreateDelegate<Func<Project,float>>();
        Log.Warning($"[Vanilla Research Tree] Research Icons {name} unavailable. Using default dimensions.");
        return null;
    }

    internal Page(Window window, ResearchTabDef tab,int height)
    {
        Available = height;
        Anomaly = ModsConfig.AnomalyActive && tab == ResearchTabDefOf.Anomaly;
        int body = Math.Max(1,height - Header - 10);
        var font = Text.Font;
        try
        {
            Text.Font = GameFont.Small;
            foreach (var p in window.VisibleResearchProjects)
            {
                if (p.tab != tab) continue;
                int strip = ModsConfig.AnomalyActive && p.knowledgeCategory != null ? 14 : 0;
                int w = External ? (int)Math.Ceiling(IconWidth?.Invoke(p) ?? 172) : CardWidth;
                int icon = External ? (int)Math.Ceiling(IconSize?.Invoke(p) ?? 0) : 32;
                string title = Label(window,p);
                int h;
                while (true)
                {
                    var label = new Rect(0,0,External ? 140 : w-Reserved,50);
                    Widgets.LabelCacheHeight(ref label,title,false,false);
                    var cost = label;
                    Widgets.LabelCacheHeight(ref cost," ",false,false);
                    h = (int)Math.Ceiling(label.height + cost.height - 4f) + (External ? 0 : Padding*2);
                    if (h <= body || w >= 800 || External) break;
                    w += 80;
                }
                int era = Anomaly ? (p.knowledgeCategory == KnowledgeCategoryDefOf.Advanced ? 1 : 0)
                    : (int)p.techLevel;
                Cards[p] = new Node(p.defName,w + strip,Math.Max(h,icon+4),
                    p.researchViewX,p.researchViewY,era);
            }
        }
        finally { Text.Font = font; }
        foreach (var entry in Cards)
        {
            if (entry.Key.prerequisites == null) continue;
            foreach (var p in entry.Key.prerequisites)
                if (p != null && Cards.TryGetValue(p, out var parent)) entry.Value.Require(parent);
        }
        Graph = new Layout(Cards.Values.ToList(),body,Anomaly);
        BuildBands();
    }
}

internal static partial class Pages
{
    private static Window owner;
    private static List<Project> projects;
    private static ResearchManager manager;
    private static readonly HashSet<Project> visible=new();
    private static readonly List<(Project project,ResearchTabDef tab)> snapshot=new();
    private static int checkedFrame=-1;
    internal static int Revision { get; private set; }

    // A mod can edit the same list in place, including swapping two entries
    // without changing its size. Share one membership index across the UI.
    internal static void Sync(Window w)
    {
        var list=w.VisibleResearchProjects;
        int frame=Time.frameCount;
        if (owner==w && manager==Find.ResearchManager && projects==list && snapshot.Count==list.Count)
        {
            if (checkedFrame==frame) return;
            checkedFrame=frame;
            int i=0;
            while (i<list.Count && snapshot[i].project==list[i] && snapshot[i].tab==list[i].tab) i++;
            if (i==list.Count) return;
        }
        ClearVisit();
        pages.Clear();
        visible.Clear();
        snapshot.Clear();
        foreach (var p in list)
        {
            visible.Add(p);
            snapshot.Add((p,p.tab));
        }
        projects=list;
        owner=w;
        manager=Find.ResearchManager;
        checkedFrame=frame;
        Revision++;
    }

    internal static bool Contains(Window w,Project p)
    {
        Sync(w);
        return visible.Contains(p);
    }
    private static int height;
    private static (int,int,bool,bool) signature;
    private static readonly Dictionary<ResearchTabDef,Page> pages = new();
    private static readonly AccessTools.FieldRef<Window,bool> Edit =
        AccessTools.FieldRefAccess<Window,bool>("editMode");
    internal static Page Measured(Window w) =>
        owner==w && !Edit(w) && w.CurTab!=null && pages.TryGetValue(w.CurTab,out var p) && p?.ViewWidth>0 ? p : null;
    internal static Page Get(Window w, ResearchTabDef tab, int available = 0)
    {
        if (tab == null || Edit(w)) return null;
        Sync(w);
        var settings=ResearchLayoutMod.Options;
        var current=(settings.gap,settings.gutter,settings.colors,settings.projectIcons);
        if (height != UI.screenHeight || signature != current)
        {
            pages.Clear();
            signature=current;
            height = UI.screenHeight;
        }
        if (!pages.TryGetValue(tab, out var page) || (available > 0 && page != null && page.Available != available))
        {
            try { page = new Page(w,tab,available > 0 ? available : UI.screenHeight-180); }
            catch (Exception e)
            {
                page=null;
                Log.ErrorOnce("[Vanilla Research Tree] Original layout restored for " + tab.defName + ". " + e, 197343);
            }
            pages[tab] = page;
        }
        return page;
    }
}

[HarmonyPatch(typeof(Window),"ViewSize")]
internal static class SizePatch
{
    static void Postfix(Window __instance, ResearchTabDef __0, ref Vector2 __result)
    {
        // The horizontal-only view uses all available vertical space.
        __result.y = Math.Max(__result.y,UI.screenHeight-70);
    }
}

// Limit coordinate substitution to the actual ListProjects call and its
// postfixes (including Research Icons). Defs, debug export and saves stay intact.
[HarmonyPatch(typeof(Window),"ListProjects")]
internal static class ProjectPatch
{
    [ThreadStatic] internal static Page Active;
    static void Prefix(Window __instance, out Page __state, Vector2 ___rightScrollPosition, Project ___selectedProject)
    {
        __state = Active;
        Active = Pages.Get(__instance,__instance.CurTab);
        Active?.DrawBands(__instance,___rightScrollPosition.x);
        Active?.BeginFlow(___rightScrollPosition.x,___selectedProject);
    }
    static void Postfix(Vector2 ___rightScrollPosition, Project ___selectedProject)
    {
        Active?.EndFlow();
        Active?.Decorate(___rightScrollPosition.x,___selectedProject);
    }
    static void Finalizer(Page __state) => Active = __state;

    [HarmonyPriority(Priority.Last)]
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        if (!ModsConfig.IsActive("sk.researchicons")) PrepareFrames(code);
        var loads = new List<CodeInstruction>();
        var output = new List<CodeInstruction>();
        foreach (var op in code)
        {
            if (op.operand is MethodInfo m && m.Name == "PosY" && m.DeclaringType == typeof(Window))
                loads.Add(output.Last());
            if (op.operand is MethodInfo draw && draw.Name == "DrawLine" && draw.DeclaringType == typeof(Widgets)
                && loads.Count == 2 && loads.All(x => x.IsLdloc()))
            {
                // Both the normal and the selected line use these same two projects.
                foreach (var load in loads) output.Add(new CodeInstruction(load.opcode,load.operand));
                output.Add(CodeInstruction.Call(typeof(ProjectPatch),nameof(DrawConnection)));
            }
            else
            {
                output.Add(op);
                // Tint only the active button in the research list. Let the
                // game clip its fill, apply search tint and draw the cost.
                if (op.opcode==OpCodes.Ldsfld && op.operand is FieldInfo field &&
                    field.FieldType==typeof(Color))
                {
                    if (field.DeclaringType==typeof(TexUI) && field.Name=="ActiveResearchColor")
                        output.Add(CodeInstruction.Call(typeof(ProjectPatch),nameof(ActiveFill)));
                    if (field.DeclaringType==typeof(Window) && field.Name=="ActiveProjectLabelColor")
                        output.Add(CodeInstruction.Call(typeof(ProjectPatch),nameof(ActiveText)));
                }
            }
        }
        return output;
    }

    private static Color ActiveFill(Color original)
    {
        if (Active==null || !ResearchLayoutMod.Options.progress) return original;
        return ResearchLayoutMod.Options.colors ? new Color(.035f,.31f,.33f,original.a) :
            new Color(.24f,.27f,.28f,original.a);
    }

    private static Color ActiveText(Color original) => Active!=null && ResearchLayoutMod.Options.progress ?
        new Color(.92f,.97f,.98f,original.a) : original;

    // Work on the exact Rect locals used by ListProjects. This keeps cost,
    // progress, hit testing, search and selection in sync with the enlarged frame.
    static void PrepareFrames(List<CodeInstruction> code)
    {
        int measure = code.FindIndex(o => o.operand is MethodInfo m && m.Name == "LabelCacheHeight");
        int start = code.FindLastIndex(measure,o => o.operand is MethodInfo m && m.Name == "PosY");
        int frame = code.FindIndex(start,o => o.operand is MethodInfo m && m.Name == "set_xMax");
        int end = code.FindIndex(measure,o => o.operand is MethodInfo m && m.Name == "set_yMax");
        if (start < 3 || frame < 0 || measure < 4 || end < 3 || !code[start-2].IsLdloc() ||
            code[start-1].opcode != OpCodes.Ldfld || code[measure-4].operand is not LocalBuilder ||
            code[end-3].operand is not LocalBuilder) throw new InvalidOperationException("Unknown research card format.");
        CodeInstruction Copy(int i) => new CodeInstruction(code[i].opcode,code[i].operand);
        var address = Copy(end-3);
        code.InsertRange(end+1,new []{Copy(end-3),CodeInstruction.Call(typeof(ProjectPatch),nameof(FinishFrame))});
        code.InsertRange(measure-4,new []{Copy(measure-4),CodeInstruction.Call(typeof(ProjectPatch),nameof(LabelArea))});
        code.InsertRange(frame+1,new []{address, Copy(start-2),Copy(start-1),CodeInstruction.Call(typeof(ProjectPatch),nameof(ExpandFrame))});
    }
    private static void ExpandFrame(ref Rect frame,Project project)
    {
        if (Active != null && Active.Cards.TryGetValue(project,out var n)) frame.width = n.Width;
    }
    private static void LabelArea(ref Rect label)
    {
        if (Active == null) return;
        label.x += 8;
        label.width -= Page.Reserved;
        label.y += Page.Padding;
    }
    private static void FinishFrame(ref Rect rect)
    {
        if (Active != null) rect.height += Page.Padding;
    }

    private static void DrawConnection(Vector2 end,Vector2 start, Color color, float thickness,Project child, Project parent)
    {
        var page = Active;
        if (page == null)
        {
            Widgets.DrawLine(end,start,color,thickness);
            return;
        }
        if (Event.current.type == EventType.Repaint)
            page.DrawFlow(parent,child,thickness > 3);
    }
}

[HarmonyPatch(typeof(Project),nameof(Project.ResearchViewX),MethodType.Getter)]
internal static class XCoord
{
    [HarmonyPriority(Priority.Last)]
    static void Postfix(Project __instance,ref float __result)
    {
        if (ProjectPatch.Active is Page page && page.Cards.TryGetValue(__instance,out var n)) __result = n.X / 190f;
    }
}

[HarmonyPatch(typeof(Project),nameof(Project.ResearchViewY),MethodType.Getter)]
internal static class YCoord
{
    [HarmonyPriority(Priority.Last)]
    static void Postfix(Project __instance,ref float __result)
    {
        if (ProjectPatch.Active is Page page && page.Cards.TryGetValue(__instance,out var n)) __result = (n.Y + Page.Header) / 100f;
    }
}
