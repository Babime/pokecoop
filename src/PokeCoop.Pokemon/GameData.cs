using System.Text;
using PKHeX.Core;
namespace PokeCoop.Pokemon;

/// <summary>Noms français, types, lieux et lignées d'évolution (tables de PKHeX).</summary>
static class GameData
{
    static readonly GameStrings Fr = Strings("fr");
    /// <summary>PKHeX prépare une langue à la première demande, sans verrou : deux demandes en même temps abîment ses noms. Le verrou est le même que dans la banque (Mons).</summary>
    internal static GameStrings Strings(string lang) { lock (typeof(GameInfo)) return GameInfo.GetStrings(lang); }
    static readonly Lazy<Dictionary<string, ushort>> ByName = new(() =>
    {
        var d = new Dictionary<string, ushort>();
        foreach (var lang in new[] { "en", "fr", "de", "es", "it" })
        {
            var l = Strings(lang).specieslist;
            for (int i = 1; i < l.Length; i++) { var n = Normalize(l[i]); if (n.Length > 1) { d.TryAdd(n, (ushort)i); if (n.Length > 10) d.TryAdd(n[..10], (ushort)i); } }
        }
        return d;
    });

    public static int MaxSpecies => Fr.specieslist.Length - 1;
    public static string Species(int dex) => dex > 0 && dex < Fr.specieslist.Length ? Fr.specieslist[dex] : "";
    /// <summary>Type dans l'ordre moderne : 0 Normal … 16 Ténèbres, 17 Fée.</summary>
    public static string Type(int t) => t >= 0 && t < 18 ? Fr.types[t] : "";
    /// <summary>Les générations 1 à 3 ont un type « ??? » (9) au milieu de la liste.</summary>
    public static int TypeFromGen3(int raw) => raw switch { < 9 => raw, > 9 and <= 17 => raw - 1, 18 or 23 => 17, _ => -1 };

    static string Normalize(string s)
    {
        var b = new StringBuilder();
        foreach (var c in s.Replace('♀', 'F').Replace('♂', 'M').Normalize(NormalizationForm.FormD)) if (char.IsAsciiLetterOrDigit(c)) b.Append(char.ToUpperInvariant(c));
        return b.ToString();
    }
    /// <summary>Numéro national d'après un nom lu dans une ROM (même tronqué à 10 lettres), ou 0.</summary>
    public static ushort DexFromName(string name)
    {
        var n = Normalize(name);
        return n.Length > 1 && ByName.Value.TryGetValue(n, out var d) ? d : (ushort)0;
    }

    public static string Location(int gen, int id, bool b2w2 = true) => Location(Fr, gen, id, b2w2);
    internal static string Location(GameStrings lang, int gen, int id, bool b2w2)
    {
        if (id < 0 || id > ushort.MaxValue) return "";
        try
        {
            var v = gen switch { 2 => GameVersion.C, 3 => GameVersion.FR, 4 => GameVersion.Pt, _ => b2w2 ? GameVersion.B2 : GameVersion.B };
            return lang.GetLocationName(false, (ushort)id, (byte)gen, (byte)gen, v) ?? "";
        }
        catch (Exception) { return ""; }
    }

    public static string Move(int id) => id > 0 && id < Fr.movelist.Length ? Fr.movelist[id] : "";
    /// <summary>Nom d'une attaque dans la langue du jeu, donnée par la dernière lettre de son code : celui que le joueur lit à l'écran.</summary>
    public static string Move(int id, string gameCode) => id <= 0 || id >= Fr.movelist.Length ? "" : gameCode is { Length: 4 } c && c[3] switch { 'E' or 'O' or 'P' => "en", 'D' => "de", 'S' => "es", 'I' => "it", _ => null } is { } lang ? Strings(lang).movelist[id] : Fr.movelist[id];
    /// <summary>Nom d'un objet, dans la langue choisie : les jeux GBA ont leur propre numérotation.</summary>
    public static string Item(EntityContext context, int id) => (Names.English ? Strings("en") : Fr).GetItemStrings(context, GameVersion.Any) is var l && id > 0 && id < l.Length ? l[id] : "";
    /// <summary>Numéros des types d'après leurs noms.</summary>
    public static int[] TypeIds(IEnumerable<string> names) => [.. names.Select(n => Array.IndexOf(Fr.types, n))];

    internal static IPersonalTable Table(int gen, bool alt) => gen switch
    {
        1 => alt ? PersonalTable.Y : PersonalTable.RB, 2 => PersonalTable.C, 3 => PersonalTable.E,
        4 => alt ? PersonalTable.HGSS : PersonalTable.Pt, _ => alt ? PersonalTable.B2W2 : PersonalTable.BW,
    };
    public static string[] Types(int gen, ushort dex, byte form = 0, bool alt = false)
    {
        var t = Table(gen, alt);
        if (dex == 0 || dex > t.MaxSpeciesID) return [];
        var p = t.GetFormEntry(dex, form);
        // Les tables de la génération 1 gardent la numérotation d'origine.
        int a = p.Type1, b = p.Type2;
        return a == b ? [Type(a)] : [Type(a), Type(b)];
    }
    /// <summary>Seuil de sexe : 0 mâle, 254 femelle, 255 sans sexe, sinon femelle si valeur &lt; seuil.</summary>
    public static byte GenderRatio(int gen, ushort dex)
    {
        if (dex == 0 || dex > PersonalTable.SV.MaxSpeciesID) return 127;
        IPersonalTable t = gen <= 3 && dex <= 386 ? PersonalTable.E : dex <= 649 ? PersonalTable.B2W2 : PersonalTable.SV;
        return t.GetFormEntry(dex, 0).Gender;
    }

    /// <summary>Dans les jeux officiels, Meltan n'évolue que sur téléphone : PKHeX ne relie pas les deux.</summary>
    const ushort Melmetal = 809;
    /// <summary>Premier membre de la lignée d'évolution : deux Pokémon de même racine sont des doublons.</summary>
    public static ushort LineRoot(ushort dex)
    {
        if (dex == 0) return 0; if (dex == Melmetal) return Melmetal - 1;
        foreach (var ctx in new[] { EntityContext.Gen9, EntityContext.Gen8, EntityContext.Gen8a, EntityContext.Gen7, EntityContext.Gen4 })
        {
            try { var (s, _) = EvolutionTree.GetEvolutionTree(ctx).GetBaseSpeciesForm(dex, 0); if (s != 0 && s != dex) return s; }
            catch (Exception) { }
        }
        return dex;
    }

    public static bool IsLegendary(ushort dex) => dex != 0 && (SpeciesCategory.IsLegendary(dex) || SpeciesCategory.IsSubLegendary(dex) || SpeciesCategory.IsMythical(dex));

    public static string Status(uint s) => (s & 7) != 0 ? "SOM" : (s & 0x88) != 0 ? "PSN" : (s & 0x10) != 0 ? "BRU" : (s & 0x20) != 0 ? "GEL" : (s & 0x40) != 0 ? "PAR" : "";
}
