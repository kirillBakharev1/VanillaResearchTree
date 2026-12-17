using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using Window = RimWorld.MainTabWindow_Research;
using Project = Verse.ResearchProjectDef;

namespace VanillaResearchLayout;

internal static class ResearchTabs
{
    private static readonly AccessTools.FieldRef<object,ResearchTabDef> Definition =
        AccessTools.FieldRefAccess<ResearchTabDef>(AccessTools.Inner(typeof(Window),"ResearchTabRecord"),"def");
    private static readonly AccessTools.FieldRef<Window,QuickSearchWidget> Search =
        AccessTools.FieldRefAccess<Window,QuickSearchWidget>("quickSearchWidget");
    private static readonly AccessTools.FieldRef<Window,HashSet<Project>> Results =
        AccessTools.FieldRefAccess<Window,HashSet<Project>>("matchingProjects");

    private sealed class Summary
    {
        internal int total,done,hits;
        internal int lastDone=-1,lastTotal=-1,lastHits=-1;
        internal string progress,matches,symbol;
        internal Texture2D icon;
        internal void Refresh()
        {
            if (done!=lastDone || total!=lastTotal)
            {
                lastDone=done; lastTotal=total;
                progress=done+" / "+total;
            }
            if (hits!=lastHits)
            {
                lastHits=hits;
                matches=hits.ToString();
            }
        }
    }

    private static readonly Dictionary<ResearchTabDef,Summary> counts=new();
    private static List<Project> source;
    private static void Count(Window w,bool searching)
    {
        if (source!=w.VisibleResearchProjects)
        {
            source=w.VisibleResearchProjects;
            counts.Clear();
        }
        foreach (var item in counts.Values) item.total=item.done=item.hits=0;
        var matches=Results(w);
        foreach (var p in w.VisibleResearchProjects)
        {
            if (p.tab==null) continue;
            if (!counts.TryGetValue(p.tab,out var item)) counts[p.tab]=item=new Summary();
            item.total++;
            if (p.IsFinished) item.done++;
            if (searching && matches.Contains(p)) item.hits++;
        }
        foreach (var item in counts.Values) item.Refresh();
    }

    internal static TabRecord Draw<T>(Rect area,List<T> tabs,float min,float max,Window w) where T:TabRecord
    {
        var settings=ResearchLayoutMod.Options;
        if (!settings.styledTabs || tabs.Count==0 || area.width<min)
            return TabDrawer.DrawTabsOverflow(area,tabs,min,max);

        var anchor=Text.Anchor;
        var font=Text.Font;
        var wrap=Text.WordWrap;
        var color=GUI.color;
        TabRecord clicked=null;
        try
        {
            Text.Font=GameFont.Small;
            Text.WordWrap=false;
            GUI.color=Color.white;
            bool searching=Search(w).filter.Active;
            Count(w,searching);
            // Match the exact row budget already reserved by RimWorld.
            int rows=Math.Max(1,Mathf.CeilToInt(tabs.Count*min/area.width));
            int columns=(tabs.Count+rows-1)/rows;
            float cell=Math.Min(max+8,(float)Math.Floor(area.width/columns));
            for (int i=0;i<tabs.Count;i++)
            {
                var tab=tabs[i];
                var def=Definition(tab);
                var rect=new Rect(area.x+i%columns*cell,area.y+i/columns*31,cell-4,30);
                counts.TryGetValue(def,out var item);
                if (DrawTab(rect,tab,def,item,searching)) clicked=tab;
            }

            // Reuse the measured page only. Constructing it before the scroll
            // viewport has been measured would give it the wrong row count.
            if (settings.badges && Pages.Measured(w) is Page page && Find.ResearchManager.TabInfoVisible(w.CurTab))
            {
                float free=area.width-columns*cell-14;
                page.Shortcuts(w,area.xMax-6,area.y,free);
            }
        }
        finally
        {
            GUI.color=color; Text.Anchor=anchor; Text.Font=font; Text.WordWrap=wrap;
        }
        if (clicked!=null && !clicked.Selected)
        {
            SoundDefOf.RowTabSelect.PlayOneShotOnCamera();
            clicked.clickedAction?.Invoke();
        }
        return clicked;
    }

    private static bool DrawTab(Rect r,TabRecord tab,ResearchTabDef def,Summary item,bool searching)
    {
        var s=ResearchLayoutMod.Options;
        bool active=tab.Selected;
        bool over=Mouse.IsOver(r);
        bool unlocked=Find.ResearchManager.TabInfoVisible(def);
        if (unlocked && item!=null && item.symbol==null)
        {
            item.symbol=TabSymbols.Resolve(def,source);
            item.icon=null;
        }
        string symbol=item?.symbol ?? (def==ResearchTabDefOf.Anomaly ? "Advanced" : "Layers");
        var tint=Page.Accent(TabSymbols.ColorLevel(symbol));
        bool muted=searching && (item==null || item.hits==0);
        if (muted) tint=Color.Lerp(tint,Color.gray,.8f);
        string count=item==null ? null : searching ? item.matches : s.progress && unlocked ? item.progress : null;
        GUI.color=Color.white;
        Widgets.DrawBoxSolid(r,new Color(.16f,.17f,.18f));
        Widgets.DrawBoxSolid(r,new Color(tint.r,tint.g,tint.b,(active ? .15f : .015f)+(over ? .10f : 0)));
        var edge=tint;
        edge.a=active ? 1f : over ? .7f : .24f;
        Widgets.DrawBoxSolid(new Rect(r.x,r.yMax-(active ? 2 : 1),r.width,active ? 2 : 1),edge);

        float margin=r.width<170 ? 7 : 10;
        float left=r.x+margin,right=r.xMax-margin;
        Text.Font=GameFont.Small;
        string title=tab.label ?? "";
        float titleWidth=Text.CalcSize(title).x;
        Text.Font=r.width<184 ? GameFont.Tiny : GameFont.Small;
        float counter=count==null ? 0 : (float)Math.Ceiling(Text.CalcSize(count).x)+7;
        // A tab's name takes precedence over decorations on narrow screens.
        bool showCount=counter>0 && right-left-counter>=(searching ? Math.Min(titleWidth,58) : titleWidth);
        if (showCount)
        {
            Text.Anchor=TextAnchor.MiddleRight;
            GUI.color=muted ? Color.gray : searching ? new Color(1f,.84f,.47f) : active ? tint : new Color(.75f,.78f,.8f);
            Widgets.Label(new Rect(right-counter,r.y,counter,30),count);
            right-=counter;
        }
        // A slightly smaller symbol keeps long titles readable in a second
        // row of tabs. Never shorten a title just to fit the symbol.
        bool compact=right-left<25+titleWidth;
        if (s.badges && item!=null && (right-left>=20+titleWidth ||
            (right-left>=108 && right-left>=20+Text.CalcSize(title).x)))
        {
            GUI.color=Color.white;
            item.icon ??= Page.Art(TabSymbols.Texture(symbol));
            int size=compact ? 16 : 20;
            Page.Paint(item.icon,new Rect(left,r.y+(30-size)/2,size,size),tint);
            left+=compact ? 20 : 25;
        }
        float space=right-left;
        Text.Font=GameFont.Small;
        if (titleWidth>space)
        {
            Text.Font=GameFont.Tiny;
            if (Text.CalcSize(title).x>space) title=CompactTitle(title,space);
        }
        Text.Anchor=TextAnchor.MiddleLeft;
        GUI.color=over ? Color.white : tab.labelColor ?? (active ? Color.white : new Color(.82f,.84f,.85f));
        Widgets.Label(new Rect(left,r.y,space,30),title);
        GUI.color=Color.white;
        if (!tab.TutorTag.NullOrEmpty()) UIHighlighter.HighlightOpportunity(r,tab.TutorTag);
        if (over)
        {
            MouseoverSounds.DoRegion(r,SoundDefOf.Mouseover_Tab);
            string tip=tab.GetTip();
            string full=tab.label ?? "";
            if (string.IsNullOrEmpty(tip)) tip=full;
            else if (!tip.Contains(full)) tip=full+"\n"+tip;
            if (count!=null) tip+=(searching ? "\n"+"VRL_Matches".Translate() : "")+"  "+count;
            TooltipHandler.TipRegion(r,tip);
        }
        return Widgets.ButtonInvisible(r,false);
    }

    // Mod families often share a long prefix. Keep a distinguishing suffix
    // and avoid splitting rich text tags, surrogate pairs or combining marks.
    private static string CompactTitle(string title,float width)
    {
        if (title.Contains('<') || width<36) return title.Truncate(width);
        var starts=System.Globalization.StringInfo.ParseCombiningCharacters(title);
        for (int i=Math.Min(8,starts.Length-1);i>0;i--)
        {
            string suffix=title.Substring(starts[^i]);
            float tail=Text.CalcSize(suffix).x;
            if (tail>width*.48f) continue;
            return title.Substring(0,starts[^i]).Truncate(width-tail-2)+suffix;
        }
        return title.Truncate(width);
    }
}

internal sealed partial class Page
{
    internal void Shortcuts(Window w,float right,float y,float free)
    {
        if (bands.Count<2 || free<bands.Count*30 || Graph.Width<=ViewWidth) return;
        int step=Math.Min(44,(int)free/bands.Count);
        float scroll=Scroll(w).x;
        GUI.color=Color.white;
        for (int i=0;i<bands.Count;i++)
        {
            var b=bands[i];
            float x=right-(bands.Count-i)*step;
            var rect=new Rect(x,y,step,30);
            bool over=Mouse.IsOver(rect);
            var tint=b.Tint;
            float visibleLeft=Math.Max(scroll,b.HeaderLeft),visibleRight=Math.Min(scroll+ViewWidth,b.HeaderRight);
            bool visible=visibleLeft<visibleRight;
            float center=x+step/2;
            if (i>0 && step>=36)
                Box(center-step/2-4,y+14,8,1,Color.white,.22f);
            if (over || visible) Box(center-14,y,28,30,tint,over ? .20f : .09f);
            if (visible)
            {
                float scale=28f/(b.HeaderRight-b.HeaderLeft);
                Box(center-14+(visibleLeft-b.HeaderLeft)*scale,y+28,Math.Max(1,(visibleRight-visibleLeft)*scale),2,tint,.95f);
            }
            tint.a=visible || over ? 1f : .71f;
            Paint(b.Badge,new Rect(center-10,y+5,20,20),over ? Color.white : tint);
            if (over)
            {
                string tip="VRL_Jump".Translate(b.Title);
                if (ResearchLayoutMod.Options.progress)
                {
                    int done=0;
                    foreach(var project in b.Projects) if(project.IsFinished) done++;
                    tip+="\n"+done+" / "+b.Projects.Length;
                }
                TooltipHandler.TipRegion(rect,tip);
            }
            if (Widgets.ButtonInvisible(rect)) JumpTo(w,i);
        }
    }
}
