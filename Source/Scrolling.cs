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

namespace VanillaResearchLayout;

[HarmonyPatch(typeof(Window),"DrawRightRect")]
internal static class ScrollPatch
{
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var output = new List<CodeInstruction>();
        bool resized = false, wheel = false, focus = false;
        CodeInstruction address = null;
        foreach (var op in code)
        {
            if (op.operand is FieldInfo field && field.Name == "rightViewWidth")
                address = output.Last(o => (o.opcode == OpCodes.Ldloca || o.opcode == OpCodes.Ldloca_S)
                    && o.operand is LocalBuilder l && l.LocalType == typeof(Rect));
            if (address != null && op.opcode == OpCodes.Call && op.operand is ConstructorInfo ctor && ctor.DeclaringType == typeof(Rect))
            {
                output.Add(op);
                output.Add(new CodeInstruction(address.opcode,address.operand));
                output.Add(new CodeInstruction(OpCodes.Ldarg_0));
                output.Add(new CodeInstruction(OpCodes.Ldarg_1));
                output.Add(CodeInstruction.Call(typeof(ScrollPatch),nameof(Resize)));
                address = null;
                resized = true;
                continue;
            }
            if (op.operand is MethodInfo m)
            {
                if (m.DeclaringType == typeof(TabDrawer) && m.Name == "DrawTabsOverflow" && m.IsGenericMethod)
                {
                    // Keep the original record list, callbacks and row height. Only
                    // this call in the research window gets the custom renderer.
                    output.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    op.operand=AccessTools.Method(typeof(ResearchTabs),nameof(ResearchTabs.Draw))
                        .MakeGenericMethod(m.GetGenericArguments());
                }
                if (m.Name == "ScrollHorizontal" && m.DeclaringType == typeof(Widgets))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(ScrollPatch),nameof(Wheel));
                    wheel = true;
                }
                if (m.Name == "ScrollHorizontally" && m.DeclaringType == typeof(ScrollPositioner))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(ScrollPatch),nameof(Focus));
                    focus = true;
                }
            }
            output.Add(op);
            if (op.opcode == OpCodes.Ldc_R4 && (float)op.operand == 830f)
            {
                output.Add(new CodeInstruction(OpCodes.Ldarg_0));
                output.Add(CodeInstruction.Call(typeof(ScrollPatch),nameof(Divider)));
            }
        }
        if (!resized || !wheel || !focus) throw new InvalidOperationException("Unknown DrawRightRect structure");
        return output;
    }

    private static void Resize(ref Rect content, Window window, Rect outer)
    {
        // Use the *actual* inner height, after tab wrapping and game UI scaling.
        // Leave room for the original horizontal scrollbar and the two group margins.
        var page = Pages.Get(window,window.CurTab,(int)content.height - 42);
        if (page == null) return;
        page.ViewWidth = (int)outer.width - 42;
        Pages.FocusVisit(window,page);
        page.AnimateScroll(window);
        content.width = Math.Max(outer.width - 2,page.Graph.Width + 42);
    }

    private static float Divider(float original, Window w) => Pages.Get(w,w.CurTab)?.Graph.Divider ?? original;

    internal static void Wheel(Rect viewport, ref Vector2 scroll, Rect content, float speed)
    {
        scroll.y = 0;
        var e = Event.current;
        if (e.type != EventType.ScrollWheel || !Mouse.IsOver(viewport)) return;
        scroll = Move(viewport,scroll,content,e.delta * speed * (ResearchLayoutMod.Options.scrollSpeed/100f) * (e.shift ? 3f : 1.8f));
        e.Use();
    }

    internal static Vector2 Move(Rect viewport, Vector2 scroll, Rect content, Vector2 delta)
    {
        float max = Math.Max(0,content.width - viewport.width);
        float step = Math.Abs(delta.x) > Math.Abs(delta.y) ? delta.x : delta.y;
        return new Vector2(Math.Clamp(scroll.x + step,0,max),0);
    }

    private static void Focus(ScrollPositioner positioner,ref Vector2 scroll,Vector2 size)
    {
        positioner.ScrollHorizontally(ref scroll,size);
        scroll.y = 0;
    }
}
