using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Window = RimWorld.MainTabWindow_Research;
using Project = Verse.ResearchProjectDef;

namespace VanillaResearchLayout;

internal sealed partial class Page
{
    private static readonly AccessTools.FieldRef<Window,Project> Selection =
        AccessTools.FieldRefAccess<Window,Project>("selectedProject");
    private static readonly Color Required=new(.46f,.88f,.93f);
    private static readonly Color Marker=new(1f,.81f,.46f);
    private static readonly Color Complete=new(.62f,.81f,.56f);
    private static readonly Color Neutral=new(.82f,.84f,.85f);
    internal static Color StepColor(bool done) => !ResearchLayoutMod.Options.colors ? Neutral :
        done ? Complete : Marker;
    internal readonly HashSet<Project> Chain=new();
    private readonly Stack<Project> work=new();
    private readonly Dictionary<Project,bool> states=new();
    private Project goal;
    private int checkedFrame=-1;

    // Track discovery while the window stays open. Hidden
    // projects are traversal boundaries, even when a mod creates a cycle.
    internal void UpdateChain(Project project)
    {
        if (!ResearchLayoutMod.Options.chain || project==null || !Cards.ContainsKey(project) || project.IsHidden)
            project=null;
        if (goal==project)
        {
            if (goal==null || checkedFrame==Time.frameCount) return;
            bool changed=false;
            foreach (var (p,state) in states)
                if (state!=p.IsHidden) { changed=true; break; }
            checkedFrame=Time.frameCount;
            if (!changed) return;
        }
        goal=project;
        Chain.Clear();
        states.Clear();
        if (goal==null) return;
        work.Push(goal);
        while (work.Count!=0)
        {
            var p=work.Pop();
            if (!states.TryAdd(p,p.IsHidden) || p.IsHidden) continue;
            Chain.Add(p);
            if (p.prerequisites==null) continue;
            foreach (var parent in p.prerequisites)
                if (parent!=null && Cards.ContainsKey(parent)) work.Push(parent);
        }
    }

    private static bool Visible(Window w,Project p) =>
        p?.tab!=null && !p.IsHidden && Find.ResearchManager.TabInfoVisible(p.tab)
            && Pages.Contains(w,p);

    internal static Project Selected(Window w) => Selection(w);

    internal bool IsLink(Window w,Project p)
    {
        var source=Selection(w);
        return ResearchLayoutMod.Options.chain && p!=null && source!=p && !p.IsFinished &&
            (source?.prerequisites?.Contains(p)==true || source?.hiddenPrerequisites?.Contains(p)==true)
            && Visible(w,source) && Visible(w,p);
    }

    internal void DrawLink(Window w,Project p,Rect row)
    {
        var old=GUI.color;
        try
        {
            GUI.color=Color.white;
            bool over=Mouse.IsOver(row);
            bool active=p==Pages.Preview;
            if (over || active) Box(row.x,row.y,row.width,row.height,active ? Marker : Required,over ? .14f : .07f);
            if (over)
            {
                string tip="VRL_Show".Translate(p.LabelCap);
                if (p.tab!=w.CurTab) tip+="\n"+p.tab.LabelCap;
                TooltipHandler.TipRegion(row,tip);
            }
            if (Widgets.ButtonInvisible(row)) Pages.Visit(w,Selection(w),p);
        }
        finally { GUI.color=old; }
    }

    internal static void DrawStep(float x,float y,bool done)
    {
        var old=GUI.color;
        try
        {
            GUI.color=Color.white;
            var tint=StepColor(done);
            if (done)
            {
                // One continuous tick, without a gap between rotated strokes.
                for (int i=0;i<4;i++) Box(x-5+i,y-1+i,2,2,tint,1);
                for (int i=1;i<=6;i++) Box(x-2+i,y+2-i,2,2,tint,1);
            }
            else
            {
                GUI.color=tint;
                Widgets.DrawBox(new Rect(x-3,y-3,7,7),1);
            }
        }
        finally { GUI.color=old; }
    }

    private readonly HashSet<Project> directSteps=new();
    internal (int done,int total) StepCount(Window w,Project source)
    {
        int done=0,total=0;
        directSteps.Clear();
        void Count(List<Project> list)
        {
            if (list==null) return;
            foreach (var p in list)
            {
                if (p==null || p==source || !directSteps.Add(p) || !Visible(w,p)) continue;
                total++;
                if (p.IsFinished) done++;
            }
        }
        Count(source.prerequisites);
        Count(source.hiddenPrerequisites);
        return (done,total);
    }

    internal void Sidebar(Window w,Rect area,float top,ref float y)
    {
        var source=Selection(w);
        if (!ResearchLayoutMod.Options.chain || !Visible(w,source)) return;
        var (done,total)=StepCount(w,source);
        bool show=Pages.Preview!=null || source.tab!=w.CurTab || done<total;
        if (!show && total==0) return;

        string home="VRL_Goal".Translate();
        string title="Prerequisites".Translate()+":";
        float width=show ? Math.Min(area.width,Math.Max(64,(float)Math.Ceiling(Text.CalcSize(home).x)+16)) : 0;
        float height=Text.LineHeight;
        float left=area.x+Text.CalcSize(title).x+12;
        string count=$"{done} / {total}";
        float countWidth=Text.CalcSize(count).x+4;
        float room=area.xMax-left;
        // Reserve a new row only for unusually long translated headings.
        if (show && room<width)
        {
            top=y;
            y+=height+2;
            left=area.x;
            room=area.width;
        }
        var r=new Rect(area.xMax-width,top,width,height);
        var color=GUI.color;
        var anchor=Text.Anchor;
        try
        {
            GUI.color=Color.white;
            if (total>0 && room>=countWidth+width+6)
            {
                GUI.color=StepColor(done==total);
                Text.Anchor=TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(left,top,countWidth,height),count);
                GUI.color=Color.white;
            }
            Box(area.x,y+3,area.width,1,Neutral,.19f);
            y+=8;
            if (!show) return;
            bool over=Mouse.IsOver(r);
            var homeTint=StepColor(false);
            Box(r.x,r.y,r.width,r.height,homeTint,over ? .20f : .075f);
            Text.Anchor=TextAnchor.MiddleCenter;
            GUI.color=over ? Color.white : homeTint;
            Widgets.Label(r,home);
            GUI.color=Color.white;
            if (over) TooltipHandler.TipRegion(r,"VRL_Show".Translate(source.LabelCap));
            if (Widgets.ButtonInvisible(r)) Pages.Visit(w,source,source);
        }
        finally { GUI.color=color; Text.Anchor=anchor; }
    }
}

// Navigation belongs to the research window, not to one tab's graph.
// Keep the original selection and change only the tab and viewport.
internal static partial class Pages
{
    internal static Project Preview { get; private set; }
    private static Project origin,pending;
    private static void ClearVisit() => origin=pending=Preview=null;

    internal static void Visit(Window w,Project source,Project project)
    {
        if (owner!=w || source==null || Page.Selected(w)!=source || project==null) return;
        origin=source;
        Preview=project==source ? null : project;
        pending=project;
        w.CurTab=project.tab;
    }

    // Resize runs after the links, including when a new tab has never been
    // drawn before. Only now are its actual row count and width known.
    internal static void FocusVisit(Window w,Page page)
    {
        if (origin==null) return;
        if (owner!=w || (!ResearchLayoutMod.Options.chain && Preview!=null) || Page.Selected(w)!=origin ||
            w.CurTab!=(Preview ?? origin).tab || origin.IsHidden || Preview?.IsHidden==true)
        {
            ClearVisit();
            return;
        }
        if (pending==null) return;
        var project=pending;
        pending=null;
        if (page.Cards.TryGetValue(project,out var card))
            page.ScrollTo(w,card.X+(card.Width-page.ViewWidth)*.5f);
        if (Preview==null) ClearVisit();
    }
}
