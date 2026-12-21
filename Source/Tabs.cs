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
    private static int revision=-1, countedFrame=-1, resultCount;
    private static string query;
    private static bool measuredProgress;
    private static void Count(Window w,bool searching)
    {
        Pages.Sync(w);
        bool progress=ResearchLayoutMod.Options.progress && !searching;
        string filter=searching ? Search(w).filter.Text : null;
        var matches=Results(w);
        int hits=searching ? matches.Count : 0;
        if (revision!=Pages.Revision)
        {
            revision=Pages.Revision;
            source=w.VisibleResearchProjects;
            counts.Clear();
        }
        else if (measuredProgress==progress && query==filter && resultCount==hits &&
                 (countedFrame==Time.frameCount || (!progress && !searching))) return;
        measuredProgress=progress;
        countedFrame=Time.frameCount;
        query=filter;
        resultCount=hits;
        foreach (var item in counts.Values) item.total=item.done=item.hits=0;
        foreach (var p in source)
        {
            if (p.tab==null) continue;
            if (!counts.TryGetValue(p.tab,out var item)) counts[p.tab]=item=new Summary();
            item.total++;
            if (progress && p.IsFinished) item.done++;
            if (searching && matches.Contains(p)) item.hits++;
        }
        foreach (var item in counts.Values) item.Refresh();
    }

    internal static float Height<T>(Rect area,List<T> tabs,float min,float max) where T:TabRecord =>
        ResearchLayoutMod.Options.styledTabs && tabs.Count>0 && area.width>=min ? 32f :
            TabDrawer.GetOverflowTabHeight(area,tabs,min,max);

    internal const int MoreWidth=64;
    internal static int Slots(float width,int count)
    {
        if (count<=1 || width>=count*148f) return count;
        return Math.Max(1,(int)((width-MoreWidth)/148f));
    }

    // Keep the tab order stable. Only the last slot changes when the
    // selected project is in a tab that would otherwise be hidden.
    internal static int Index(int slot,int slots,int active) =>
        slot==slots-1 && active>=slots ? active : slot;

    private static void Activate(TabRecord tab)
    {
        if (tab==null || tab.Selected) return;
        SoundDefOf.RowTabSelect.PlayOneShotOnCamera();
        tab.clickedAction?.Invoke();
    }

    internal static List<FloatMenuOption> More<T>(List<T> tabs,int slots,int active,bool searching) where T:TabRecord
    {
        var options=new List<FloatMenuOption>();
        for (int i=slots-1;i<tabs.Count;i++)
        {
            if (i==Index(slots-1,slots,active)) continue;
            var tab=tabs[i];
            var def=Definition(tab);
            string label=tab.label ?? def.defName;
            if (counts.TryGetValue(def,out var item) && Find.ResearchManager.TabInfoVisible(def))
            {
                if (searching) label+="   ("+item.matches+")";
                else if (ResearchLayoutMod.Options.progress) label+="   "+item.progress;
            }
            options.Add(new FloatMenuOption(label,()=>Activate(tab)));
        }
        return options;
    }

    internal static Project Current(Window w)
    {
        var manager=Find.ResearchManager;
        bool CanShow(Project p) => p?.tab!=null && !p.IsHidden && manager.TabInfoVisible(p.tab)
            && Pages.Contains(w,p);
        var main=manager.GetProject(null);
        if (!CanShow(main)) main=null;
        if (!ModsConfig.AnomalyActive) return main;
        var selected=Page.Selected(w);
        Project other=null;
        foreach (var entry in manager.CurrentAnomalyKnowledgeProjects)
        {
            var p=entry.project;
            if (!CanShow(p)) continue;
            if (p.tab==w.CurTab && p==selected) return p;
            other??=p;
        }
        return other!=null && other.tab==w.CurTab ? other : main ?? other;
    }

    internal static void GoToCurrent(Window w)
    {
        var p=Current(w);
        if (p==null) return;
        w.Select(p);
        Pages.Visit(w,p,p);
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
            var current=area.width>=220 ? Current(w) : null;
            float available=area.width-(current==null ? 0 : 36);
            int columns=Slots(available,tabs.Count);
            int active=tabs.FindIndex(t=>t.Selected);
            float more=columns<tabs.Count ? MoreWidth : 0;
            float cell=Math.Min(max+8,(float)Math.Floor((available-more)/columns));
            for (int i=0;i<columns;i++)
            {
                var tab=tabs[Index(i,columns,active)];
                var def=Definition(tab);
                var rect=new Rect(area.x+i*cell,area.y,cell-4,30);
                counts.TryGetValue(def,out var item);
                if (DrawTab(rect,tab,def,item,searching)) clicked=tab;
            }
            Text.Font=GameFont.Small;
            Text.Anchor=TextAnchor.MiddleCenter;
            if (more>0)
            {
                var r=new Rect(area.x+columns*cell,area.y,more-4,30);
                Widgets.DrawBoxSolid(r,new Color(.16f,.18f,.19f));
                Widgets.DrawHighlightIfMouseover(r);
                Widgets.Label(r,"+"+(tabs.Count-columns));
                if (Mouse.IsOver(r)) TooltipHandler.TipRegion(r,"VRL_MoreTabs".Translate());
                if (Widgets.ButtonInvisible(r))
                    Find.WindowStack.Add(new FloatMenu(More(tabs,columns,active,searching)));
            }
            if (current!=null)
            {
                var r=new Rect(area.xMax-34,area.y,30,30);
                Widgets.DrawHighlightIfMouseover(r);
                DrawTarget(r.center,Mouse.IsOver(r) ? Color.white : Page.Accent(4));
                if (Mouse.IsOver(r)) TooltipHandler.TipRegion(r,"VRL_Current".Translate(current.LabelCap));
                if (Widgets.ButtonInvisible(r)) GoToCurrent(w);
            }

            // Reuse the measured page only. Constructing it before the scroll
            // viewport has been measured would give it the wrong row count.
            if (settings.badges && Pages.Measured(w) is Page page && Find.ResearchManager.TabInfoVisible(w.CurTab))
            {
                float free=available-columns*cell-more-14;
                page.Shortcuts(w,area.x+available-6,area.y,free);
            }
        }
        finally
        {
            GUI.color=color; Text.Anchor=anchor; Text.Font=font; Text.WordWrap=wrap;
        }
        Activate(clicked);
        return clicked;
    }

    private static void DrawTarget(Vector2 center,Color tint)
    {
        float x=Mathf.Round(center.x), y=Mathf.Round(center.y);
        Widgets.DrawBoxSolid(new Rect(x-2,y-2,4,4),tint);
        for (int i=-1;i<=1;i+=2)
        for (int j=-1;j<=1;j+=2)
        {
            Widgets.DrawBoxSolid(new Rect(x+(i<0 ? -9 : 3),y+(j<0 ? -9 : 7),6,2),tint);
            Widgets.DrawBoxSolid(new Rect(x+(i<0 ? -9 : 7),y+(j<0 ? -7 : 3),2,4),tint);
        }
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
        bool muted=searching && (!unlocked || item==null || item.hits==0);
        if (muted) tint=Color.Lerp(tint,Color.gray,.8f);
        string count=item==null || !unlocked ? null : searching ? item.matches : s.progress ? item.progress : null;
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
                    b.UpdateProgress();
                    tip+="\n"+b.Counter;
                }
                TooltipHandler.TipRegion(rect,tip);
            }
            if (Widgets.ButtonInvisible(rect)) JumpTo(w,i);
        }
    }
}
