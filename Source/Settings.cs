using System;
using UnityEngine;
using Verse;
using RimWorld;

namespace VanillaResearchLayout;

public sealed class LayoutSettings : ModSettings
{
    internal bool badges,colors,progress,projectIcons,hover,pulses,smooth,styledTabs,chain;
    internal int gap,gutter,brightness,pulseSpeed,scrollSpeed;
    internal const int DefaultGap=32, DefaultGutter=104;

    public LayoutSettings() => Reset();
    internal void Reset()
    {
        badges=colors=progress=projectIcons=hover=pulses=smooth=styledTabs=chain=true;
        gap=DefaultGap; gutter=DefaultGutter;
        brightness=pulseSpeed=scrollSpeed=100;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref badges,"eraIcons",true);
        Scribe_Values.Look(ref colors,"eraColors",true);
        Scribe_Values.Look(ref progress,"eraProgress",true);
        Scribe_Values.Look(ref projectIcons,"projectIcons",true);
        Scribe_Values.Look(ref hover,"hoverHighlight",true);
        Scribe_Values.Look(ref pulses,"animatedLinks",true);
        Scribe_Values.Look(ref smooth,"smoothNavigation",true);
        Scribe_Values.Look(ref styledTabs,"styledTabs",true);
        Scribe_Values.Look(ref chain,"requirementChain",true);
        Scribe_Values.Look(ref gap,"rowGap",DefaultGap);
        Scribe_Values.Look(ref gutter,"columnGap",DefaultGutter);
        Scribe_Values.Look(ref brightness,"linkBrightness",100);
        Scribe_Values.Look(ref pulseSpeed,"pulseSpeed",100);
        Scribe_Values.Look(ref scrollSpeed,"scrollSpeed",100);
        gap=Math.Clamp(gap,16,48);
        gutter=Math.Clamp(gutter,40,140);
        brightness=Math.Clamp(brightness,30,200);
        pulseSpeed=Math.Clamp(pulseSpeed,40,200);
        scrollSpeed=Math.Clamp(scrollSpeed,40,240);
    }
}

public sealed partial class ResearchLayoutMod
{
    internal static LayoutSettings Options { get; private set; }
    private static readonly Color Muted=new Color(.73f,.76f,.78f);
    private Vector2 settingsScroll;
    private static readonly string[] sampleEras={"Neolithic","Medieval","Industrial","Spacer","Ultra"};

    public override string SettingsCategory() => "Vanilla Research Tree";

    // Another mod (for example Semi-Random Research) may own the Research main button
    // with its own window while the standard window is still available from that mod.
    internal static bool OtherTabWindow
    {
        get
        {
            try
            {
                var button=MainButtonDefOf.Research;
                return button!=null && button.tabWindowClass!=null &&
                    !typeof(MainTabWindow_Research).IsAssignableFrom(button.tabWindowClass);
            }
            catch { return false; }
        }
    }

    private static string T(string key) => ("VRL_"+key).Translate();

    public override void DoSettingsWindowContents(Rect inRect)
    {
        var anchor=Text.Anchor;
        var font=Text.Font;
        var color=GUI.color;
        var wrap=Text.WordWrap;
        var enabled=GUI.enabled;
        const int contentH=534;
        bool scroll=inRect.height<contentH;
        if (scroll) Widgets.BeginScrollView(inRect,ref settingsScroll,new Rect(0,0,inRect.width-20,contentH),true);
        else GUI.BeginGroup(inRect);
        try
        {
            Text.Font=GameFont.Small; Text.Anchor=TextAnchor.MiddleLeft; Text.WordWrap=false;
            GUI.color=Color.white;
            var s=Options;
            float w=inRect.width-(scroll ? 20 : 0);
            Preview(w);
            float col=(w-32)/2, right=col+32;
            Section(0,90,col,"Appearance");
            Toggle(0,127,col,"Badges",ref s.badges);
            Toggle(0,163,col,"Colors",ref s.colors);
            Toggle(0,199,col,"Progress",ref s.progress);
            if (Page.External)
            {
                var note=new Rect(0,235,col,34);
                GUI.color=Muted;
                Widgets.Label(note,T("External"));
                GUI.color=Color.white;
                TooltipHandler.TipRegion(note,T("ExternalTip"));
            }
            else Toggle(0,235,col,"ProjectIcons",ref s.projectIcons);
            Toggle(0,271,col,"StyledTabs",ref s.styledTabs);

            Section(right,90,col,"Links");
            Toggle(right,127,col,"Hover",ref s.hover);
            Toggle(right,163,col,"Pulses",ref s.pulses);
            Slider(right,202,col,"PulseSpeed",ref s.pulseSpeed,40,200,10,true,s.pulses);
            Slider(right,254,col,"Brightness",ref s.brightness,30,200,10,true);

            Section(0,317,col,"Layout");
            Slider(0,355,col,"Gap",ref s.gap,16,48,2,false);
            Slider(0,412,col,"Gutter",ref s.gutter,40,140,2,false);

            Section(right,317,col,"Navigation");
            Toggle(right,353,col,"Smooth",ref s.smooth);
            Toggle(right,386,col,"Chain",ref s.chain);
            Slider(right,421,col,"ScrollSpeed",ref s.scrollSpeed,40,240,10,true);

            Widgets.DrawBoxSolid(new Rect(0,476,w,1),new Color(1,1,1,.17f));
            GUI.color=Muted;
            Text.WordWrap=true;
            Widgets.Label(new Rect(0,485,w-224,44),T(ModsConfig.IsActive("leo.cleanresearchsort")?"Conflict":OtherTabWindow?"OtherWindow":"SaveHint"));
            GUI.color=Color.white;
            Text.Anchor=TextAnchor.UpperLeft;
            if (Widgets.ButtonText(new Rect(w-210,489,210,36),T("Reset"))) s.Reset();
        }
        finally
        {
            GUI.enabled=enabled; Text.Anchor=anchor; Text.Font=font; GUI.color=color; Text.WordWrap=wrap;
            if (scroll) Widgets.EndScrollView();
            else GUI.EndGroup();
        }
    }

    private static void Preview(float width)
    {
        float step=(width+4)/sampleEras.Length;
        var s=Options;
        Text.Anchor=TextAnchor.MiddleCenter;
        for(int i=0;i<sampleEras.Length;i++)
        {
            float x=(float)Math.Round(step*i);
            float w=(float)Math.Round(step*(i+1))-x-4;
            var c=Page.Accent(i+2);
            Widgets.DrawBoxSolid(new Rect(x,4,w,72),new Color(c.r,c.g,c.b,.05f));
            Widgets.DrawBoxSolid(new Rect(x,75,w,1),new Color(c.r,c.g,c.b,.29f));
            if (s.progress)
            {
                float start=x+(float)Math.Round(w/2)-40;
                Widgets.DrawBoxSolid(new Rect(start,62,80,4),new Color(c.r,c.g,c.b,.18f));
                Widgets.DrawBoxSolid(new Rect(start,62,(float)Math.Round(80*(1-i*.21f)),4),c);
            }
            if (s.badges) Page.Paint(Page.Art(sampleEras[i]),new Rect(x+(float)Math.Round(w/2)-12,s.progress ? 9 : 13,24,24),c);
            GUI.color=c;
            string title=T("Era_"+sampleEras[i]);
            Text.Font=Text.CalcSize(title).x>w-6 ? GameFont.Tiny : GameFont.Small;
            Widgets.Label(new Rect(x,(s.badges ? 37 : 22)-(s.progress ? 6 : 0),w,28),title);
            Text.Font=GameFont.Small;
            GUI.color=Color.white;
        }
        Text.Anchor=TextAnchor.MiddleLeft;
    }

    private static void Section(float x,float y,float width,string key)
    {
        GUI.color=new Color(.91f,.82f,.62f);
        Widgets.Label(new Rect(x,y,width,26),T(key));
        GUI.color=Color.white;
        Widgets.DrawBoxSolid(new Rect(x,y+30,width,1),new Color(1,1,1,.20f));
    }

    private static void Toggle(float x,float y,float width,string key,ref bool value)
    {
        var area=new Rect(x,y,width,32);
        Widgets.DrawHighlightIfMouseover(area);
        Widgets.CheckboxLabeled(area,T(key),ref value);
        TooltipHandler.TipRegion(area,T(key+"Tip"));
    }

    private static void Slider(float x,float y,float width,string key,ref int value,int min,int max,int step,
        bool percent,bool enabled=true)
    {
        GUI.color=enabled ? Color.white : Muted;
        Widgets.Label(new Rect(x,y,width-65,22),T(key));
        Text.Anchor=TextAnchor.MiddleRight;
        Widgets.Label(new Rect(x+width-65,y,65,22),value+(percent ? "%" : ""));
        Text.Anchor=TextAnchor.MiddleLeft;
        bool old=GUI.enabled;
        GUI.enabled=enabled && old;
        var area=new Rect(x,y+23,width,22);
        float input=Widgets.HorizontalSlider(area,value,min,max,true,roundTo:step);
        if (enabled) value=(int)Math.Round(input);
        GUI.enabled=old;
        GUI.color=Color.white;
        TooltipHandler.TipRegion(new Rect(x,y,width,45),T(key+"Tip"));
    }
}
