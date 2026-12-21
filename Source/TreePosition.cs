using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Window = RimWorld.MainTabWindow_Research;

namespace VanillaResearchLayout;

// Only retain positions for the current colony. Do not write to the save
// or mod settings. Restore after measuring so a changed viewport is safe.
[HarmonyPatch(typeof(Window),nameof(Window.PreOpen))]
internal static class TreePosition
{
    private static readonly Dictionary<ResearchTabDef,float> positions=new();
    private static ResearchManager manager;
    private static ResearchTabDef last;
    private static Page displayed;
    private static readonly AccessTools.FieldRef<Window,ScrollPositioner> Positioner=
        AccessTools.FieldRefAccess<Window,ScrollPositioner>("scrollPositioner");

    static void Postfix(Window __instance)
    {
        displayed=null;
        if (manager==Find.ResearchManager && last!=null && manager.TabInfoVisible(last) &&
            __instance.CurTab!=last)
            __instance.CurTab=last;
    }

    internal static void Restore(Window w,Page page)
    {
        if (manager!=Find.ResearchManager)
        {
            manager=Find.ResearchManager;
            last=null;
            displayed=null;
            positions.Clear();
        }
        if (!manager.TabInfoVisible(w.CurTab))
        {
            displayed=null;
            return;
        }
        if (displayed==page) return;
        displayed=page;
        last=w.CurTab;
        if (!positions.TryGetValue(last,out var saved)) return;
        // Suppress vanilla's one-shot centering on reopen. Deliberate
        // prerequisite and active-project jumps still run after this.
        Positioner(w).Arm(false);
        // The game can change pane height when reopening (notably on
        // Anomaly). A fraction of the new range would drift every time.
        page.Resume(w,saved);
    }

    internal static void Remember(Window w,float x)
    {
        if (displayed==null || w.CurTab!=last || Pages.Measured(w)!=displayed) return;
        int range=Math.Max(0,displayed.Graph.Width-displayed.ViewWidth);
        positions[last]=Math.Clamp(x,0,range);
    }
}
