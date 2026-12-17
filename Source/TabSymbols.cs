using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RimWorld;
using Verse;

namespace VanillaResearchLayout;

// Optional XML override for custom ResearchTabDefs. Use MayRequire on the
// extension so a content mod remains independent of this interface.
public sealed class TabIcon : DefModExtension
{
    public string symbol;
}

internal static class TabSymbols
{
    // The rule names are also the supported XML override values.
    private static readonly (string name,string words)[] groups={
        ("Gene","dna gene genes genet* genome* biotech* xenotype* cloning ген генет* биотех* ксенотип* днк клонир*"),
        ("Health","health medical medicine medic* surgery surgical hospital* bionic* prosthe* pharma* drug* heal* медиц* больниц* хирург* протез* лекар* биони*"),
        ("Brew","brew* alcohol* beer beers wine drink* beverage* distill* liquor пиво пивова* напит* винодел* алкогол*"),
        ("Food","cook* culinar* kitchen* food* meal* sushi baking bakery chef* cuisine кулинар* готовка приготовлен* кухн* еда пищи пищев* выпеч*"),
        ("Animal","animal* pet pets tame taming wildlife fauna ranch* livestock insect* dinosaur* животн* фаун* скот* прируч*"),
        ("Leaf","farm* plant* agricultur* crop* harvest* garden* hydroponic* botany flora forestry земледел* сельск* растен* фермер* агроном* гидропон*"),
        ("Energy","power energy electric* nuclear solar battery batteries reactor* энергет* электрич* электроэнерг* электропит* ядер* батаре* реактор*"),
        ("Chip","ai electron* chip chips cyber* robot* mech* automat* computer* android* drone* электроник* микросхем* кибер* робот* механоид* автоматиз* компьютер*"),
        ("Cloth","cloth* apparel* tailor* textil* fabric fabrics fashion одежд* пошив* ткан* текстил*"),
        ("Shield","security defen* combat military weapon* armor armour armed firearm* turret* fortif* безопасн* защит* оборон* военн* оруж* боевая брон*"),
        ("House","build* architect* construct* furniture decor* house* wall walls structure* architectur* строит* архитект* мебел* декор* постро*"),
        ("Crate","storage stockpile* warehouse* logistic* cargo торгов* склад* хранен* логист* груз*"),
        ("Plant","industr* produc* factory factories manufactur* resource* mining machining crafting smithing smelting material* переработ* производ* промышлен* ресурс* материал* ремесл* добыч*"),
        ("Spacer","space spacer ship ships spaceship* shuttle* orbital starship* косм* корабл* орбит*"),
        ("Compass","travel* transport* explor* vehicle* caravan* flight* navigation road roads транспорт* путешеств* разведк* караван* полет* полёт*"),
        ("Spark","psy* psion* magic* mystic* occult* ritual* religion* ideology arcane royal* spiritual* пси* маги* мисти* ритуал* религи* идеолог*"),
        ("Medieval","medieval feudal средневек* феодал*"),
        ("Neolithic","tribal neolithic primitive племен* неолит* первобыт*"),
        ("Flask","science scientific lab labs laborator* chemistry alchemy наук* науч* лаборатор* химия алхими*")
    };
    private static readonly Regex boundary=new(@"(?<=[a-zа-яё0-9])(?=[A-ZА-ЯЁ])|(?<=[A-ZА-ЯЁ])(?=[A-ZА-ЯЁ][a-zа-яё])");
    private static readonly Regex separators=new("[^a-zа-яё0-9]+");
    private static readonly Dictionary<string,string> exact=new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<(string prefix,string name)> stems=new();
    static TabSymbols()
    {
        foreach (var (name,words) in groups)
            foreach (string word in words.Split(' '))
                if (word.EndsWith('*')) stems.Add((word[..^1],name));
                else exact.TryAdd(word,name);
    }

    internal static string Topic(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var words=separators.Split(boundary.Replace(text," ").ToLowerInvariant());
        // A specific final word takes precedence over a mod family's prefix.
        for (int i=words.Length-1;i>=0;i--)
        {
            if (exact.TryGetValue(words[i],out var match)) return match;
            foreach (var (prefix,name) in stems)
                if (words[i].StartsWith(prefix,StringComparison.Ordinal)) return name;
        }
        return null;
    }

    internal static string Resolve(ResearchTabDef tab,List<ResearchProjectDef> projects)
    {
        if (tab==ResearchTabDefOf.Main) return "Undefined";
        if (tab==ResearchTabDefOf.Anomaly) return "Advanced";
        string preferred=tab.GetModExtension<TabIcon>()?.symbol;
        if (!string.IsNullOrEmpty(preferred))
        {
            if (preferred.Equals("Layers",StringComparison.OrdinalIgnoreCase)) return "Layers";
            foreach (var (name,_) in groups)
                if (name.Equals(preferred,StringComparison.OrdinalIgnoreCase)) return name;
        }
        if (tab.defName.Equals("VanillaExpanded",StringComparison.OrdinalIgnoreCase)) return "Layers";
        string topic=Topic(tab.defName) ?? Topic(tab.label);
        if (topic!=null) return topic;
        // Only infer a type from projects when a strict majority agrees.
        int total=0,best=0;
        var votes=new Dictionary<string,int>();
        foreach (var p in projects)
        {
            if (p.tab!=tab || p.IsHidden) continue;
            total++;
            string key=Topic(p.defName) ?? Topic(p.label);
            if (key==null) continue;
            votes.TryGetValue(key,out var count);
            votes[key]=++count;
            if (count>best) { best=count; topic=key; }
        }
        return best*2>total ? topic : "Layers";
    }

    internal static string Texture(string symbol) => symbol switch {
        "Undefined" or "Advanced" or "Animal" or "Medieval" or "Neolithic" or "Spacer" => symbol,
        _ => "Tab"+symbol
    };
    internal static int ColorLevel(string symbol) => symbol switch {
        "Leaf" or "Animal" or "Compass" => 2,
        "Food" or "Brew" or "Plant" or "Energy" or "Medieval" => 3,
        "Undefined" or "Chip" or "Flask" => 4,
        "Layers" or "Shield" or "Spacer" => 5,
        "Advanced" or "Gene" or "Spark" => 6,
        "Health" or "Cloth" => 7,
        _ => 1
    };
}
