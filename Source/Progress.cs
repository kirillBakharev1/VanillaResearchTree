using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Project = Verse.ResearchProjectDef;

namespace VanillaResearchLayout;

internal sealed partial class Page
{
    // Keep transient state local to this tab. Seeing a finished project for
    // the first time (e.g. loading a colony) must not trigger the flash.
    private readonly Dictionary<Project,int> researching=new();
    private readonly Dictionary<Project,double> completedAt=new();

    internal static int Percent(float fraction) => Math.Clamp((int)(fraction*100f),0,99);

    private void DrawResearchStatus(Project p,Node n,float y)
    {
        int frame=Time.frameCount;
        if (Find.ResearchManager.IsCurrentProject(p) && !p.IsFinished)
        {
            researching[p]=frame;
            completedAt.Remove(p);
            float fraction=Mathf.Clamp01(p.ProgressPercent);
            Color tint=ResearchLayoutMod.Options.colors ? Required : Neutral;
            // RimWorld already fills the button. Reinforce the progress
            // with a thin strip inside the frame, away from the label.
            float width=n.Width-4;
            Box(n.X+2,y+n.Height-5,width,3,tint,.14f);
            if (fraction>0) Box(n.X+2,y+n.Height-5,width*fraction,3,tint,.94f);
            if (!External && p.knowledgeCategory==null && p.TechprintCount==0 && p.RequiredAnalyzedThingCount==0)
                DrawPercent(n,y,p,fraction,tint);
            return;
        }

        if (researching.Remove(p,out int seen) && frame-seen<=1 && p.IsFinished)
            completedAt[p]=now;
        if (!completedAt.TryGetValue(p,out double start)) return;
        float remaining=1f-(float)(now-start)/.85f;
        if (remaining<=0 || !ResearchLayoutMod.Options.pulses || !p.IsFinished)
        {
            completedAt.Remove(p);
            return;
        }
        var rim=StepColor(true);
        rim.a=.85f*remaining*remaining;
        GUI.color=rim;
        Widgets.DrawBox(new Rect(n.X-2,y-2,n.Width+4,n.Height+4),2);
        GUI.color=Color.white;
    }

    private static void DrawPercent(Node n,float y,Project p,float fraction,Color tint)
    {
        // Leave the native cost, study icons and techprint counters intact.
        float free=(n.Width-Reserved-Text.CalcSize(p.CostApparent.ToString("F0")).x)*.5f-5;
        if (free<32) return;
        var font=Text.Font;
        var anchor=Text.Anchor;
        var color=GUI.color;
        try
        {
            float height=Text.LineHeight;
            Text.Font=GameFont.Tiny;
            Text.Anchor=TextAnchor.MiddleLeft;
            GUI.color=tint;
            string value=Percent(fraction)+"%";
            if (Text.CalcSize(value).x<=free)
                Widgets.Label(new Rect(n.X+8,y+n.Height-Padding-height,free,height),value);
        }
        finally { Text.Font=font; Text.Anchor=anchor; GUI.color=color; }
    }
}
