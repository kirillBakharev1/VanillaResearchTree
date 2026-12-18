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
        // Keep the card geometry intact. Era washes run from the pane edge
        // across the gap to the next era; headers stay contiguous. The seam
        // cross-fade grows with both adjacent eras (more technologies and
        // columns give more room for the colour to turn over) yet never eats
        // more than 24% of either era's span, so a narrow era still keeps a
        // solid core and neighbouring blends can never collide.
        for (int i=0;i<bands.Count;i++)
        {
            var band=bands[i];
            band.HeaderLeft=i==0 ? 0 : Graph.Separators[band.Left]+1;
            band.HeaderRight=i==bands.Count-1 ? Graph.Width : Graph.Separators[bands[i+1].Left];
        }
        seamHalf.Clear();
        for (int i=0;i+1<bands.Count;i++) seamHalf.Add(SeamHalf(bands[i],bands[i+1]));
    }

    // The colour cross-fade around a seam is earned by the eras that meet
    // there: eras with more technologies (more columns, wider spans) turn the
    // wash over gradually instead of switching at one fixed line. Both sides
    // keep a solid tinted core and the fade stays under a quarter of the
    // narrower era, so neighbouring blends can never collide.
    private static float SeamHalf(Band a,Band b)
    {
        float span=Mathf.Min(a.Right-a.Left,b.Right-b.Left);
        if (span<=0) return MinBlendHalf;
        float tech=Mathf.Min(a.Projects.Length,b.Projects.Length);
        float byTech=Mathf.Lerp(44f,MaxBlendHalf,Mathf.Sqrt(Mathf.Clamp01(tech/60f)));
        float bySpan=span*.24f;
        return Mathf.Clamp(Mathf.Min(byTech,bySpan),MinBlendHalf,MaxBlendHalf);
    }

    private static void Box(float x,float y,float width,float height,Color c,float alpha)
    {
        c.a = alpha;
        Widgets.DrawBoxSolid(new Rect(x,y,width,height),c);
    }

    // Soft vertical wash for era headers: tinted at the very top edge of the
    // pane and fading above the first row of cards, instead of a hard-edged bar.
    // Text sits lower so it also clears the dev-mode controls in the corner.
    private const int FadeHeight=70, HeaderInset=6, HeaderHitTop=18, HeaderHeight=39;
    private const float WashPeak=.27f;
    private static Texture2D wash;
    private static readonly Dictionary<(long,int),Texture2D> washBlends=new(), railBlends=new();
    // Width of the colour cross-fade on each side of an era seam. The minimum
    // covers the column gutter; wider, tech-heavy eras stretch the fade so a
    // large tree dissolves gradually instead of snapping at one line.
    private const float MinBlendHalf=43f, MaxBlendHalf=300f;
    private readonly List<float> seamHalf=new();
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

    private static long PairKey(Color a,Color b)
    {
        Color32 x=a,y=b;
        return ((long)x.r<<56)|((long)x.g<<48)|((long)x.b<<40)|((long)x.a<<32)|
               ((long)y.r<<24)|((long)y.g<<16)|((long)y.b<<8)|y.a;
    }

    private static Texture2D MakeTexture(string name,int width,int height,Color32[] pixels)
    {
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false)
        {
            name=name,
            filterMode=FilterMode.Bilinear,
            wrapMode=TextureWrapMode.Clamp,
            hideFlags=HideFlags.HideAndDontSave
        };
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        return texture;
    }

    private static int PeakKey(float left,float right) =>
        (Mathf.RoundToInt(Mathf.Clamp01(left)*255f)<<8)|Mathf.RoundToInt(Mathf.Clamp01(right)*255f);

    // A seam tile: rgb sweeps from the left era tint to the right one, while
    // alpha fades vertically and interpolates the two highlight peaks so the
    // hover glow stays continuous across the seam as well.
    private static Texture2D WashBlend(Color a,Color b,float peakLeft,float peakRight)
    {
        var key=(PairKey(a,b),PeakKey(peakLeft,peakRight));
        if (washBlends.TryGetValue(key,out var texture)) return texture;
        const int width=256, height=64;
        Color32 ca=a,cb=b;
        var pixels=new Color32[width*height];
        for (int y=0;y<height;y++)
        {
            float profile=(float)Math.Pow(y/(float)(height-1),1.85f);
            for (int x=0;x<width;x++)
            {
                float t=x/(float)(width-1);
                // Smoothstep eases both ends of the fade so its edges never
                // read as a second, softer seam inside the tinted core.
                t=t*t*(3f-2f*t);
                float alpha=profile*(peakLeft+(peakRight-peakLeft)*t);
                pixels[y*width+x]=new Color32(
                    (byte)Math.Round(ca.r+(cb.r-ca.r)*t),
                    (byte)Math.Round(ca.g+(cb.g-ca.g)*t),
                    (byte)Math.Round(ca.b+(cb.b-ca.b)*t),
                    (byte)Math.Round(Mathf.Clamp01(alpha)*255f));
            }
        }
        texture=MakeTexture("VRL_EraWashBlend",width,height,pixels);
        washBlends[key]=texture;
        return texture;
    }

    private static Texture2D RailBlend(Color a,Color b,float alphaLeft,float alphaRight)
    {
        var key=(PairKey(a,b),PeakKey(alphaLeft,alphaRight));
        if (railBlends.TryGetValue(key,out var texture)) return texture;
        const int width=256;
        Color32 ca=a,cb=b;
        var pixels=new Color32[width];
        for (int x=0;x<width;x++)
        {
            float t=x/(float)(width-1);
            t=t*t*(3f-2f*t);
            pixels[x]=new Color32(
                (byte)Math.Round(ca.r+(cb.r-ca.r)*t),
                (byte)Math.Round(ca.g+(cb.g-ca.g)*t),
                (byte)Math.Round(ca.b+(cb.b-ca.b)*t),
                (byte)Math.Round(Mathf.Clamp01(alphaLeft+(alphaRight-alphaLeft)*t)*255f));
        }
        texture=MakeTexture("VRL_EraRailBlend",width,1,pixels);
        railBlends[key]=texture;
        return texture;
    }

    private static void DrawWash(float x,float width,Color c,float peak)
    {
        if (width<=0 || Event.current.type!=EventType.Repaint) return;
        var old=GUI.color;
        GUI.color=new Color(c.r,c.g,c.b,peak);
        GUI.DrawTexture(new Rect(x,0,width,FadeHeight),Wash(),ScaleMode.StretchToFill,true);
        GUI.color=old;
    }

    private static void DrawWashBlend(float x,float width,Color left,Color right,float peakLeft,float peakRight)
    {
        if (width<=0 || Event.current.type!=EventType.Repaint) return;
        var old=GUI.color;
        GUI.color=Color.white;
        GUI.DrawTexture(new Rect(x,0,width,FadeHeight),WashBlend(left,right,peakLeft,peakRight),ScaleMode.StretchToFill,true);
        GUI.color=old;
    }

    private static void DrawRail(float x,float width,Color c,float alpha)
    {
        if (width>0) Box(x,0,width,2,c,alpha);
    }

    private static void DrawRailBlend(float x,float width,Color left,Color right,float alphaLeft,float alphaRight)
    {
        if (width<=0 || Event.current.type!=EventType.Repaint) return;
        var old=GUI.color;
        GUI.color=Color.white;
        GUI.DrawTexture(new Rect(x,0,width,2),RailBlend(left,right,alphaLeft,alphaRight),ScaleMode.StretchToFill,true);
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
        int count=bands.Count;
        var over=new bool[count];
        var jump=new bool[count];
        var visible=new bool[count];
        var starts=new float[count];
        var ends=new float[count];
        var peaks=new float[count];
        var rails=new float[count];
        try
        {
            Text.Font = GameFont.Small;
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleLeft;
            for (int i=0;i<count;i++)
            {
                var b=bands[i];
                float start=Math.Max(b.HeaderLeft,scroll);
                float end=Math.Min(b.HeaderRight,scroll + ViewWidth);
                starts[i]=start;
                ends[i]=end;
                float width=Math.Max(0f,end-start);
                bool canJump=Graph.Width>ViewWidth && width>=40;
                var region=new Rect(start,HeaderHitTop,width,FadeHeight-HeaderHitTop);
                over[i]=width>0 && Mouse.IsOver(region);
                jump[i]=canJump;
                bool bright=over[i] && canJump;
                // Seam tiles interpolate between full-band peaks, so keep the
                // base values even for bands currently outside the viewport.
                peaks[i]=WashPeak*(bright ? 1.55f : 1f);
                rails[i]=bright ? .9f : .5f;
                if (end<=start) continue;
                visible[i]=true;
            }

            if (Event.current.type==EventType.Repaint)
            {
                // Era washes fill the full-bled pane; adjacent eras cross-fade
                // their tint across the gap instead of meeting at a hard seam.
                for (int i=0;i<count;i++)
                {
                    if (!visible[i]) continue;
                    var b=bands[i];
                    // Snap shared edges to whole pixels so a seam never leaves
                    // a one-pixel unpainted column between blend and core.
                    float coreLeft=i==0 ? 0 : Mathf.Round(b.HeaderLeft-1+seamHalf[i-1]);
                    float coreRight=i==count-1 ? Graph.Width : Mathf.Round(b.HeaderRight-seamHalf[i]);
                    if (coreRight<=coreLeft) continue;
                    float width=coreRight-coreLeft;
                    DrawWash(coreLeft,width,b.Tint,peaks[i]);
                    DrawRail(coreLeft,width,b.Tint,rails[i]);
                }
                for (int i=0;i+1<count;i++)
                {
                    float seam=bands[i].HeaderRight; // == bands[i+1].HeaderLeft - 1
                    float left=Mathf.Round(seam-seamHalf[i]);
                    float right=Mathf.Round(seam+seamHalf[i]);
                    if (right<=left || right<scroll || left>scroll+ViewWidth) continue;
                    float width=right-left;
                    DrawWashBlend(left,width,bands[i].Tint,bands[i+1].Tint,
                        peaks[i],peaks[i+1]);
                    DrawRailBlend(left,width,bands[i].Tint,bands[i+1].Tint,
                        rails[i],rails[i+1]);
                }
            }

            for (int i=0;i<count;i++)
            {
                if (!visible[i]) continue;
                DrawBand(window,i,bands[i],starts[i],ends[i],settings,over[i],jump[i]);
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
    private void DrawBand(Window w,int i,Band b,float start,float end,LayoutSettings s,bool over,bool canJump)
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
        var region=new Rect(start,HeaderHitTop,width,FadeHeight-HeaderHitTop);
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
            Widgets.Label(new Rect(right-counter,HeaderInset,counter,HeaderHeight),b.Counter);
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
        Widgets.Label(new Rect(left,HeaderInset,space,HeaderHeight),space<labelWidth ? b.Title.Truncate(space) : b.Title);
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
                float cy = y + n.Height * .5f;
                // The icon column reads as a recessed vanilla-style tile: a tinted
                // strip, a vertical rule, and a rounded well shaped like the icon
                // it holds so wide and tall sprites do not swim in empty frames.
                Box(x,y+1,42,n.Height-2,c,p == Hover ? .16f : .065f);
                Box(x,y+7,1,n.Height-14,c,.18f);
                if (!Icons.TryGetValue(p,out var icon))
                    Icons[p]=icon=Resolve(p);
                Texture2D texture = icon as Texture2D ?? (icon as BuildableDef)?.uiIcon;
                bool usable = texture != null && texture != BaseContent.BadTex;
                var well = WellRect(usable ? texture : null,x+21f,cy);
                DrawWell(well,c,p==Hover);
                if (usable)
                {
                    try
                    {
                        DrawIcon(texture,well.ContractedBy(3));
                        continue;
                    }
                    catch (Exception e)
                    {
                        Icons[p]=null;
                        Log.WarningOnce("[Vanilla Research Tree] Icon fallback for "+p.defName+": "+e.Message,p.shortHash+942100);
                    }
                }
                GUI.color=c;
                float pad=Mathf.Min(7f,Mathf.Min(well.width,well.height)*.22f);
                Widgets.DrawTextureFitted(well.ContractedBy(pad),TexButton.IconBook,1f);
                GUI.color=Color.white;
            }
        }
        finally { GUI.color=old; }
    }

    // Rounded dark tiles behind the icons keep differently shaped vanilla
    // sprites in one visual rhythm. Each tile is baked at its real pixel size
    // (the well follows the trimmed sprite's aspect) and cached by shape.
    private static readonly Dictionary<(int,int,bool),Texture2D> wellTiles=new();
    private const float WellSize=34f, WellMinSide=18f, WellAspectMin=.55f, WellAspectMax=1.9f;
    private static Texture2D WellTile(int width,int height,bool rim)
    {
        if (wellTiles.TryGetValue((width,height,rim),out var cached)) return cached;
        float radius=Mathf.Min(5f,Mathf.Min(width,height)*.25f);
        var pixels=new Color32[width*height];
        for (int y=0;y<height;y++)
        for (int x=0;x<width;x++)
        {
            float dx=Math.Abs(x+.5f-width*.5f)-(width*.5f-radius);
            float dy=Math.Abs(y+.5f-height*.5f)-(height*.5f-radius);
            float outside=(float)Math.Sqrt(Math.Max(dx,0)*Math.Max(dx,0)+Math.Max(dy,0)*Math.Max(dy,0));
            float dist=outside+Math.Min(Math.Max(dx,dy),0)-radius;
            float cover=Mathf.Clamp01(.5f-dist);
            float inner=Mathf.Clamp01(.5f-(dist+1f));
            float alpha=rim ? Math.Max(0f,cover-inner) : cover;
            pixels[y*width+x]=new Color32(255,255,255,(byte)Math.Round(alpha*255f));
        }
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false)
        {
            name=rim ? "VRL_WellRim" : "VRL_WellFill",
            filterMode=FilterMode.Bilinear,
            wrapMode=TextureWrapMode.Clamp,
            hideFlags=HideFlags.HideAndDontSave
        };
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        wellTiles[(width,height,rim)]=texture;
        return texture;
    }

    // Aspect of the visible sprite pixels, clamped so an accidental one-pixel
    // line can never collapse the well into a sliver.
    internal static float IconAspect(Texture2D tex)
    {
        if (tex==null) return 1f;
        try
        {
            var uv=IconBounds(tex);
            float w=uv.width*tex.width,h=uv.height*tex.height;
            if (w<=0f || h<=0f) return 1f;
            return Mathf.Clamp(w/h,WellAspectMin,WellAspectMax);
        }
        catch (Exception) { return 1f; }
    }

    // A square well for square sprites, a wide one for wide sprites and a
    // narrow one for tall sprites, always centred in the 42px icon strip.
    private static Rect WellRect(Texture2D tex,float cx,float cy)
    {
        float aspect=IconAspect(tex);
        float w,h;
        if (aspect>=1f)
        {
            w=WellSize;
            h=Mathf.Clamp(Mathf.Round(WellSize/aspect),WellMinSide,WellSize);
        }
        else
        {
            h=WellSize;
            w=Mathf.Clamp(Mathf.Round(WellSize*aspect),WellMinSide,WellSize);
        }
        return new Rect(Mathf.Round(cx-w*.5f),Mathf.Round(cy-h*.5f),w,h);
    }

    private static void DrawWell(Rect rect,Color tint,bool hover)
    {
        if (Event.current.type!=EventType.Repaint) return;
        var old=GUI.color;
        int w=Mathf.Max(1,Mathf.RoundToInt(rect.width)),h=Mathf.Max(1,Mathf.RoundToInt(rect.height));
        GUI.color=new Color(.02f,.03f,.04f,.34f);
        GUI.DrawTexture(rect,WellTile(w,h,false),ScaleMode.StretchToFill,true);
        GUI.color=new Color(tint.r,tint.g,tint.b,hover ? .58f : .32f);
        GUI.DrawTexture(rect,WellTile(w,h,true),ScaleMode.StretchToFill,true);
        GUI.color=old;
    }

    // Trim transparent margins once per texture so every vanilla sprite fills
    // the same central box regardless of the padding baked into its file.
    private static readonly Dictionary<Texture2D,Rect> iconBounds=new();
    internal static Rect IconBounds(Texture2D tex)
    {
        if (iconBounds.TryGetValue(tex,out var cached)) return cached;
        var bounds=new Rect(0,0,1,1);
        try
        {
            if (tex != null && tex.isReadable && tex.width>1 && tex.height>1 &&
                tex.width<=512 && tex.height<=512)
            {
                int w=tex.width,h=tex.height;
                var pixels=tex.GetPixels32();
                int minX=w,minY=h,maxX=-1,maxY=-1;
                for (int y=0;y<h;y++)
                {
                    int row=y*w;
                    for (int x=0;x<w;x++)
                    {
                        if (pixels[row+x].a<=16) continue;
                        if (x<minX) minX=x;
                        if (x>maxX) maxX=x;
                        if (y<minY) minY=y;
                        if (y>maxY) maxY=y;
                    }
                }
                if (maxX>=minX && maxY>=minY)
                {
                    int x0=Math.Max(0,minX-1),y0=Math.Max(0,minY-1);
                    int x1=Math.Min(w-1,maxX+1),y1=Math.Min(h-1,maxY+1);
                    bounds=new Rect(x0/(float)w,y0/(float)h,(x1-x0+1)/(float)w,(y1-y0+1)/(float)h);
                }
            }
        }
        catch (Exception) { bounds=new Rect(0,0,1,1); }
        if (tex!=null) iconBounds[tex]=bounds;
        return bounds;
    }

    private static void DrawIcon(Texture2D texture,Rect box)
    {
        if (Event.current.type!=EventType.Repaint) return;
        var uv=IconBounds(texture);
        float pixelsWide=uv.width*texture.width,pixelsHigh=uv.height*texture.height;
        if (pixelsWide<=0 || pixelsHigh<=0) return;
        float scale=Math.Min(box.width/pixelsWide,box.height/pixelsHigh);
        float width=Math.Max(1f,Mathf.Round(pixelsWide*scale));
        float height=Math.Max(1f,Mathf.Round(pixelsHigh*scale));
        var dest=new Rect(Mathf.Round(box.center.x-width*.5f),Mathf.Round(box.center.y-height*.5f),width,height);
        var old=GUI.color;
        GUI.color=Color.white;
        GUI.DrawTextureWithTexCoords(dest,texture,uv,true);
        GUI.color=old;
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
