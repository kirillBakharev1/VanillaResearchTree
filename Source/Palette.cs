using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Window = RimWorld.MainTabWindow_Research;
using Project = Verse.ResearchProjectDef;

namespace VanillaResearchLayout;

// Optional XML integration. Use MayRequire="kirillos.vanillaresearchlayout"
// on the extension to keep a content pack independent from this UI mod.
public sealed class ProjectIcon : DefModExtension
{
    public ThingDef thing;
    public string texturePath;
}

internal sealed partial class Page
{
    internal const int Header = 62, Padding = 6;
    internal static int CardWidth => ResearchLayoutMod.Options.projectIcons ? 212 : 174;
    internal static int Reserved => ResearchLayoutMod.Options.projectIcons ? 54 : 16;
    internal static readonly bool External = ModsConfig.IsActive("sk.researchicons");
    internal readonly int Available;
    internal int ViewWidth;
    internal readonly bool Anomaly;
    internal Project Hover;
    internal readonly Dictionary<Project,object> Icons = new();
    private readonly List<Band> bands = new();
    private static readonly AccessTools.FieldRef<Window,Vector2> Scroll =
        AccessTools.FieldRefAccess<Window,Vector2>("rightScrollPosition");

    private sealed class Band
    {
        internal int Left,Right,HeaderLeft,HeaderRight;
        internal Color Tint;
        internal Texture2D Badge;
        internal string Title;
        internal Project[] Projects;
        internal int Done = -1;
        internal string Counter;
    }

    internal static Color Accent(int level) => !ResearchLayoutMod.Options.colors ? new Color(.82f,.84f,.85f) : level switch
    {
        0 => new Color(.73f,.75f,.8f),
        1 => new Color(.78f,.69f,.49f),
        2 => new Color(.64f,.81f,.56f),
        3 => new Color(.94f,.72f,.42f),
        4 => new Color(.43f,.80f,.86f),
        5 => new Color(.55f,.71f,1f),
        6 => new Color(.79f,.66f,.96f),
        _ => new Color(.94f,.60f,.70f)
    };
    private Color Tint(int era) => Anomaly ? Accent(era == 0 ? 6 : 7) : Accent(era);

    private void BuildBands()
    {
        foreach (var b in Graph.Bands)
        {
            string key = Anomaly ? (b.Era == 0 ? "Basic" : "Advanced") :
                Enum.IsDefined(typeof(TechLevel),(TechLevel)b.Era) ? ((TechLevel)b.Era).ToString() : "Undefined";
            string title = ("VRL_Era_"+key).Translate();
            var projects = Cards.Where(p=>p.Value.Era == b.Era).Select(pair=>pair.Key).ToArray();
            bands.Add(new Band {Left=b.Left,Right=b.Right,Title=title,Tint=Tint(b.Era),Projects=projects,Badge=Art(key)});
        }
        // Keep the card geometry intact. Era washes run from the pane edge to
        // the 1px separator so neighbouring eras meet without empty gaps.
        for (int i=0;i<bands.Count;i++)
        {
            var band=bands[i];
            band.HeaderLeft=i==0 ? 0 : Graph.Separators[band.Left]+1;
            band.HeaderRight=i==bands.Count-1 ? Graph.Width : Graph.Separators[bands[i+1].Left];
        }
    }

    private static void Box(float x,float y,float width,float height,Color c,float alpha)
    {
        c.a = alpha;
        Widgets.DrawBoxSolid(new Rect(x,y,width,height),c);
    }

    // Soft vertical wash for era headers: tinted at the very top edge of the
    // pane and fading above the first row of cards, instead of a hard-edged bar.
    // Text sits lower so it also clears the dev-mode controls in the corner.
    private const int FadeHeight=70, HeaderInset=14;
    private const float WashPeak=.27f;
    private static Texture2D wash;
    private static Texture2D Wash()
    {
        if (wash != null) return wash;
        const int steps=64;
        var pixels=new Color32[steps];
        for (int i=0;i<steps;i++)
        {
            float t=i/(float)(steps-1);
            pixels[i]=new Color32(255,255,255,(byte)Math.Round(Math.Pow(t,1.85f)*255f));
        }
        wash=new Texture2D(1,steps,TextureFormat.RGBA32,false)
        {
            name="VRL_EraWash",
            filterMode=FilterMode.Bilinear,
            wrapMode=TextureWrapMode.Clamp,
            hideFlags=HideFlags.HideAndDontSave
        };
        wash.SetPixels32(pixels);
        wash.Apply(false,true);
        return wash;
    }

    private static void DrawWash(float x,float width,Color c,float peak)
    {
        if (width<=0 || Event.current.type!=EventType.Repaint) return;
        var old=GUI.color;
        GUI.color=new Color(c.r,c.g,c.b,peak);
        GUI.DrawTexture(new Rect(x,0,width,FadeHeight),Wash(),ScaleMode.StretchToFill,true);
        GUI.color=old;
    }

    internal static Texture2D Art(string key) => ContentFinder<Texture2D>.Get("VRL/Badges/"+key);
    internal static void Paint(Texture2D tex,Rect rect,Color color)
    {
        if (Event.current.type == EventType.Repaint)
            GUI.DrawTexture(rect,tex,ScaleMode.ScaleToFit,true,0,color,0,0);
    }

    private float from, target;
    private double started;
    private bool jumping;
    internal void AnimateScroll(Window window)
    {
        if (!jumping) return;
        var e = Event.current;
        if (e.type == EventType.ScrollWheel || e.type == EventType.MouseDown || e.type == EventType.MouseDrag)
        {
            jumping=false;
            return;
        }
        float t = (float)Math.Clamp((Time.realtimeSinceStartupAsDouble-started)/.34,0,1);
        Scroll(window) = new Vector2(from+(target-from)*t*t*(3-2*t),0);
        if (t >= 1) jumping=false;
    }

    internal void JumpTo(Window window,int index) => ScrollTo(window,bands[index].HeaderLeft);

    internal void ScrollTo(Window window,float x)
    {
        from=Scroll(window).x;
        target=Math.Clamp(x,0,Math.Max(0,Graph.Width-ViewWidth));
        started=Time.realtimeSinceStartupAsDouble;
        jumping=ResearchLayoutMod.Options.smooth;
        if (!jumping) Scroll(window)=new Vector2(target,0);
    }

    internal void DrawBands(Window window,float scroll)
    {
        var old = GUI.color;
        var anchor = Text.Anchor;
        var font = Text.Font;
        var wrap = Text.WordWrap;
        Hover = null;
        var settings=ResearchLayoutMod.Options;
        try
        {
            Text.Font = GameFont.Small;
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleLeft;
            for (int i = 0; i < bands.Count; i++)
            {
                var b = bands[i];
                float start = Math.Max(b.HeaderLeft,scroll);
                float end = Math.Min(b.HeaderRight,scroll + ViewWidth);
                Color tint = b.Tint;
                GUI.color = Color.white;
                if (Graph.Separators.TryGetValue(b.Left,out int separator) &&
                    separator+1 >= scroll && separator < scroll+ViewWidth)
                    Box(separator,0,1,Available,tint,.24f);
                if (end <= start) continue;
                DrawBand(window,i,b,start,end,settings);
            }

            if (!settings.hover) return;
            foreach (var entry in Cards)
            {
                var n = entry.Value;
                if (Mouse.IsOver(new Rect(n.X,n.Y+Header,n.Width,n.Height))) { Hover=entry.Key; break; }
            }
        }
        finally
        {
            GUI.color=old;
            Text.Anchor=anchor;
            Text.WordWrap=wrap;
            Text.Font=font;
        }
    }

    // Keep progress beside the counter even when most of the era is off screen.
    private void DrawBand(Window w,int i,Band b,float start,float end,LayoutSettings s)
    {
        Color c=b.Tint;
        float width=end-start;
        if (s.progress)
        {
            int done=0;
            foreach (var p in b.Projects) if (p.IsFinished) done++;
            if (done!=b.Done)
            {
                b.Done=done;
                b.Counter=done+" / "+b.Projects.Length;
            }
        }
        // Keep hit testing below the dev-mode buttons in the pane's top-right corner.
        var region=new Rect(start,HeaderInset+6,width,FadeHeight-HeaderInset-6);
        bool over=Mouse.IsOver(region);
        bool canJump=Graph.Width>ViewWidth && width>=40;
        DrawWash(b.HeaderLeft,b.HeaderRight-b.HeaderLeft,c,WashPeak*(over && canJump ? 1.55f : 1f));
        Box(b.HeaderLeft,0,b.HeaderRight-b.HeaderLeft,2,c,over && canJump ? .9f : .5f);
        if (over)
        {
            string tip=canJump ? "VRL_Jump".Translate(b.Title).ToString() : b.Title;
            if (s.progress) tip+="  "+b.Counter;
            TooltipHandler.TipRegion(region,tip);
        }
        if (canJump && Widgets.ButtonInvisible(region)) JumpTo(w,i);
        if (width<40 || (width<94 && !s.badges)) return;
        if (width<94)
        {
            Paint(b.Badge,new Rect((float)Math.Round(region.center.x)-11,HeaderInset+9,22,22),c);
            return;
        }
        float inset=width>=240 ? 15 : 10;
        float left=start+inset,right=end-inset;
        if (s.badges)
        {
            Paint(b.Badge,new Rect((float)Math.Round(left),HeaderInset+7,25,25),c);
            left+=33;
        }
        Text.Font=GameFont.Small;
        float labelWidth=Text.CalcSize(b.Title).x;
        float counter=s.progress ? (float)Math.Ceiling(Text.CalcSize(b.Counter).x)+2 : 0;
        bool showCount=s.progress && right-left>=labelWidth+counter+12;
        float textEnd=right;
        if (showCount)
        {
            GUI.color=Color.Lerp(c,Color.white,.45f);
            Text.Anchor=TextAnchor.MiddleRight;
            Widgets.Label(new Rect(right-counter,HeaderInset,counter,39),b.Counter);
            textEnd=right-counter-12;
            GUI.color=Color.white;
            float meter=Math.Min(128,(float)Math.Floor(textEnd-left-labelWidth-20));
            if (meter>=40)
            {
                Box(textEnd-meter,HeaderInset+18,meter,4,c,.18f);
                if (b.Done>0)
                    Box(textEnd-meter,HeaderInset+18,Math.Max(1,(float)Math.Round(meter*b.Done/b.Projects.Length)),4,c,.95f);
                textEnd-=meter+10;
            }
        }
        float space=textEnd-left;
        Text.Anchor=TextAnchor.MiddleLeft;
        GUI.color=c;
        if (space<labelWidth) Text.Font=GameFont.Tiny;
        Widgets.Label(new Rect(left,HeaderInset,space,39),space<labelWidth ? b.Title.Truncate(space) : b.Title);
        Text.Font=GameFont.Small;
        GUI.color=Color.white;
    }

    internal void Decorate(float scroll,Project selected)
    {
        if (Event.current.type != EventType.Repaint) return;
        var old = GUI.color;
        try
        {
            foreach (var (p,n) in Cards)
            {
                if (n.X+n.Width < scroll-24 || n.X > scroll+ViewWidth+24 || p.IsHidden) continue;
                Color c = Tint(n.Era);
                float y = n.Y + Header;
                GUI.color = Color.white;
                if (p==Pages.Preview || (p==goal && Chain.Count>1))
                {
                    GUI.color=Marker;
                    Widgets.DrawBox(new Rect(n.X-3,y-3,n.Width+6,n.Height+6),2);
                    GUI.color=Color.white;
                }
                else if (p == selected || p == Hover)
                    Box(n.X,y-3,n.Width,2,c,.95f);
                else if (Chain.Contains(p))
                    Box(n.X+1,y+1,3,n.Height-2,Required,p.IsFinished ? .45f : 1f);
                else if (p.IsFinished) Box(n.X+1,y+1,3,n.Height-2,c,.73f);
                if (External || !ResearchLayoutMod.Options.projectIcons) continue;
                float x = n.X + n.Width - 43;
                Box(x,y+1,42,n.Height-2,c,p == Hover ? .16f : .065f);
                Box(x,y+7,1,n.Height-14,c,.18f);
                var rect = new Rect(x+6,y+(n.Height-30)*.5f,30,30);
                if (!Icons.TryGetValue(p,out var icon))
                    Icons[p]=icon=Resolve(p);
                if (icon != null)
                {
                    try
                    {
                        if (icon is Texture2D texture) Widgets.DrawTextureFitted(rect,texture,1f);
                        else Widgets.DefIcon(rect,(BuildableDef)icon);
                        continue;
                    }
                    catch (Exception e)
                    {
                        Icons[p]=null;
                        Log.WarningOnce("[Vanilla Research Tree] Icon fallback for "+p.defName+": "+e.Message,p.shortHash+942100);
                    }
                }
                GUI.color=c;
                Widgets.DrawTextureFitted(rect.ContractedBy(3),TexButton.IconBook,1f);
            }
        }
        finally { GUI.color=old; }
    }

    // Pick a representative game definition. No external icon pack or copied textures.
    internal static object Resolve(Project p)
    {
        static bool Usable(BuildableDef d) => d != null && d.uiIcon != null && d.uiIcon != BaseContent.BadTex;
        try
        {
            var ext = p.GetModExtension<ProjectIcon>();
            if (Usable(ext?.thing)) return ext.thing;
            if (!string.IsNullOrEmpty(ext?.texturePath))
            {
                var image = ContentFinder<Texture2D>.Get(ext.texturePath,false);
                if (image != null && image != BaseContent.BadTex) return image;
            }
            var preferred = Preferred(p.defName);
            if (preferred != null)
            {
                var thing = DefDatabase<ThingDef>.GetNamedSilentFail(preferred);
                if (Usable(thing)) return thing;
            }
            if (ModsConfig.AnomalyActive)
                foreach (var ritual in DefDatabase<PsychicRitualDef>.AllDefsListForReading)
                    if (ritual.researchPrerequisite == p && ritual.uiIcon != null && ritual.uiIcon != BaseContent.BadTex)
                        return ritual.uiIcon;
            Texture2D recipeIcon = null;
            BuildableDef best = null;
            int score = -1;
            foreach (var def in p.UnlockedDefs)
            {
                BuildableDef candidate = def as BuildableDef;
                if (def is RecipeDef recipe)
                {
                    if (recipe.products?.Count > 0) candidate = recipe.products[0].thingDef;
                    else if (recipe.UIIconThing != null) candidate = recipe.UIIconThing;
                    else if (recipe.UIIcon != null && recipe.UIIcon != BaseContent.BadTex) recipeIcon = recipe.UIIcon;
                }
                if (!Usable(candidate)) continue;
                int value = candidate.defName == p.defName ? 100 :
                    candidate is ThingDef t && t.building != null ? 5 :
                    candidate is ThingDef ? 4 : 2;
                if (value > score) { best=candidate; score=value; }
            }
            return (object)best ?? recipeIcon;
        }
        catch (Exception e)
        {
            Log.WarningOnce("[Vanilla Research Tree] Could not resolve "+p.defName+": "+e.Message,p.shortHash+742100);
            return null;
        }
    }

    private static string Preferred(string id) => id switch
    {
        "RR_Fire" => "Campfire",
        "RR_Organization" => "Table1x2c",
        "RR_LateralThinking" => "SimpleResearchBench",
        "RR_Agriculture" => "RawCorn",
        "RR_BasicHerbLore" => "MedicineHerbal",
        "RR_BasicFoodPrep" => "MealSimple",
        "RR_BasicStructures" => "Wall",
        "RR_BasicApparel" => "Apparel_TribalA",
        "RR_BasicFurniture" => "Stool",
        "RR_BasicCraftingFacilities" => "CraftingSpot",
        "RR_Trapping" => "TrapSpike",
        "RR_HeatingElements" => "Heater",
        "RR_PowerGenerators" => "WoodFiredGenerator",
        "RR_ElectricityBasics" => "PowerConduit",
        "Bioregeneration" => "BiosculpterPod",
        "Archogenetics" => "ArchiteCapsule",
        "FertilityProcedures" => "HumanEmbryo",
        "BlissLobotomy" => "MindNumbSerum",
        "GhoulInfusion" => "GhoulResurrectionSerum",
        "Fishing" => "Fish_Salmon",
        "TreeSowing" => "Plant_TreeOak",
        "Cocoa" => "Chocolate",
        "Devilstrand" => "Plant_Devilstrand",
        "Brewing" => "Beer",
        "Electricity" => "ComponentIndustrial",
        "DrugProduction" => "DrugLab",
        "ComplexFurniture" => "Bed",
        "ComplexClothing" => "HandTailoringBench",
        "Smithing" => "FueledSmithy",
        "Stonecutting" => "BlocksGranite",
        "CarpetMaking" => "Cloth",
        "MicroelectronicsBasics" => "HiTechResearchBench",
        "AdvancedFabrication" => "ComponentSpacer",
        _ => null
    };
}
