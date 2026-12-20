using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;
using Window = RimWorld.MainTabWindow_Research;
using Project = Verse.ResearchProjectDef;

namespace VanillaResearchLayout;

[HarmonyPatch(typeof(Window),"DrawResearchPrerequisites")]
internal static class SidebarPatch
{
    // Both prerequisite loops render names here. hiddenPrerequisites omits
    // graph edges, but a visible project can still have a clickable row.
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code=instructions.ToList();
        var label=AccessTools.Method(typeof(Widgets),nameof(Widgets.Label),
            new[]{typeof(Rect),typeof(float).MakeByRefType(),typeof(string),typeof(TipSignal)});
        var status=AccessTools.Method(typeof(Window),"SetPrerequisiteStatusColor");
        int patched=0;
        for (int draw=code.Count-1;draw>=0;draw--)
        {
            if (!code[draw].Calls(label)) continue;
            int previous=code.FindLastIndex(draw-1,op=>op.Calls(label));
            int name=code.FindLastIndex(draw-1,op=>op.operand is MethodInfo m && m.Name=="get_LabelCap");
            if (name<=0 || name<=previous || !code[name-1].IsLdloc() ||
                code.FindLastIndex(name,op=>op.Calls(status))<=previous) continue;
            var project=code[name-1];
            code[draw].operand=AccessTools.Method(typeof(SidebarPatch),nameof(Requirement));
            code.InsertRange(draw,new[]{new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(project.opcode,project.operand)});
            patched++;
        }
        if (patched<2) Log.Warning("[Vanilla Research Tree] Recognized "+patched+" prerequisite loops. Expected two.");
        return code;
    }

    internal static void Requirement(Rect rect,ref float y,string text,TipSignal tip,Window w,Project project)
    {
        var page=Pages.Measured(w);
        bool styled=page!=null && rect.width>=80 && ResearchLayoutMod.Options.chain &&
            project!=null && !project.IsHidden && text.StartsWith("- ",StringComparison.Ordinal);
        bool link=page!=null && rect.width>=80 && page.IsLink(w,project);
        float start=y;
        var label=rect;
        if (styled)
        {
            label.xMin+=16;
            text=text.Substring(2);
        }
        Widgets.Label(label,ref y,text,tip);
        if (styled && y>start && Event.current.type==EventType.Repaint)
            Page.DrawStep(rect.x+6,start+Text.LineHeight*.5f,project.IsFinished);
        if (link && y>start) page.DrawLink(w,project,new Rect(rect.x,start,rect.width,y-start));
    }

    static void Prefix(ref float __1,out float __state) => __state=__1;

    static void Postfix(Window __instance,Rect __0,ref float __1,float __state)
    {
        if (__1>__state) Pages.Measured(__instance)?.Sidebar(__instance,__0,__state,ref __1);
    }
}
