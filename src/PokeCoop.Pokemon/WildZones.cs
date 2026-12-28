using System.Reflection;
using System.Text.RegularExpressions;
using PKHeX.Core;
namespace PokeCoop.Pokemon;

/// <param name="Rate">Chance en %, la plus haute si elle dépend de l'étage ou de la saison ; 0 si elle n'est pas connue.</param>
/// <param name="UpTo">La chance n'est pas la même partout ou toute l'année.</param>
/// <param name="Seasons">Saisons où il se montre ; vide : toute l'année.</param>
public sealed record WildMon(ushort Dex, string Species, int MinLevel, int MaxLevel, int Rate = 0, bool UpTo = false, string Seasons = "");
public sealed record WildGroup(string Method, IReadOnlyList<WildMon> Mons);
/// <param name="Exact">Lu dans le jeu lui-même ; sinon, ce sont les données de la version d'origine.</param>
public sealed record WildZone(IReadOnlyList<WildGroup> Groups, bool Exact);

/// <summary>
/// Pokémon sauvages d'un lieu. Génération 5 : lus dans la ROM, mélangée ou non. Générations 3 et 4 : journal du randomizer pour un jeu mélangé, tables de PKHeX pour les autres.
/// </summary>
public static class WildZones
{
    /// <param name="place">Nom français du lieu, celui du tableau.</param>
    /// <param name="slot">Clé de la zone dans le tableau : elle contient souvent le numéro du lieu, plus sûr que son nom.</param>
    /// <returns>Null si ce lieu ou ce jeu n'est pas connu.</returns>
    public static WildZone? Read(string romPath, string gameCode, string place, bool mixed, string slot = "")
    {
        int Zone(int gen, bool b2w2) => slot.StartsWith("route:") && int.TryParse(slot.AsSpan(6), out var n) && GameData.Location(gen, n, b2w2) == place ? n : Enumerable.Range(0, 256).Where(i => GameData.Location(gen, i, b2w2) == place).DefaultIfEmpty(-1).First();
        if (gameCode.Length < 3 || place.Length == 0) return null; string game = gameCode[..3];
        if (game is "IRB" or "IRA" or "IRE" or "IRD") return Zone(5, game is "IRE" or "IRD") is >= 0 and var id ? ReadGen5(romPath, id, game is "IRE" or "IRD") : null;
        if (!Tables.TryGetValue(game, out var t)) return null;
        if (mixed) return File.Exists(romPath + ".log") ? FromLog(File.ReadLines(romPath + ".log"), t.Gen, place) : null;
        return Zone(t.Gen, true) is >= 0 and var zone ? FromTables(t.Class, t.Field, zone) : null;
    }
    static WildZone? Wrap(IEnumerable<WildGroup> groups, bool exact) => groups.Where(g => g.Mons.Count > 0).ToList() is { Count: > 0 } l ? new(l, exact) : null;

    // ---- Génération 5 : un fichier par endroit, ou quatre à la suite, un par saison -----------------------
    const int Size = 232; static readonly int[] Grass = [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1], Water = [60, 30, 5, 4, 1];
    static readonly string[] SeasonNames = ["printemps", "été", "automne", "hiver"];
    static readonly (string Name, int First, int[] Chances)[] Methods =
    [
        ("Hautes herbes et grottes", 0, Grass), ("Herbes sombres", 12, Grass), ("Herbes agitées, poussière", 24, Grass), ("Surf", 36, Water), ("Surf, eau agitée", 41, Water), ("Pêche", 46, Water), ("Pêche, eau agitée", 51, Water),
    ];
    static WildZone? ReadGen5(string romPath, int zone, bool b2w2)
    {
        using var rom = new RomImage(romPath); return rom.NdsFile("a/0/1/2") is { } headers && rom.NdsFile(b2w2 ? "a/1/2/7" : "a/1/2/6") is { } wild ? Gen5(headers, wild, zone) : null;
    }
    /// <param name="zones">En-têtes des zones : 48 octets, fichier des rencontres à +20 (255 : aucune), nom du lieu à +26.</param>
    internal static WildZone? Gen5(byte[] zones, byte[] encounters, int zone)
    {
        if (RomImage.Narc(zones) is not { Count: > 0 } headers) return null; var h = headers[0]; var wild = RomImage.Narc(encounters); var files = new SortedSet<int>(); for (int i = 0; i + 48 <= h.Count; i += 48) if (h[i + 26] == zone && h[i + 20] < wild.Count) files.Add(h[i + 20]);
        return Wrap(Methods.Select((m, k) =>
        {
            // Une liste par endroit et par saison ; la même espèce y occupe souvent plusieurs cases.
            var lists = new List<(int File, int Season, Dictionary<ushort, (int Min, int Max, int Rate)> Mons)>();
            foreach (int f in files) for (int s = 0; (s + 1) * Size <= wild[f].Count; s++)
            {
                var b = wild[f].Slice(s * Size, Size); if (b[k] == 0) continue; var l = new Dictionary<ushort, (int Min, int Max, int Rate)>();
                for (int i = 0; i < m.Chances.Length; i++)
                {
                    int at = 8 + (m.First + i) * 4; ushort dex = (ushort)((b[at] | b[at + 1] << 8) & 0x7FF); if (dex == 0) continue; int min = b[at + 2], max = Math.Max(min, (int)b[at + 3]);
                    l[dex] = l.TryGetValue(dex, out var o) ? (Math.Min(o.Min, min), Math.Max(o.Max, max), o.Rate + m.Chances[i]) : (min, max, m.Chances[i]);
                }
                lists.Add((f, wild[f].Count >= 4 * Size ? s : -1, l));
            }
            return new WildGroup(m.Name, [.. lists.SelectMany(l => l.Mons.Keys).Distinct().Select(dex =>
            {
                var here = lists.Where(l => l.Mons.ContainsKey(dex)).ToList(); int best = here.Max(l => l.Mons[dex].Rate); var seasons = here.Select(l => l.Season).Distinct().Order().ToArray();
                return new WildMon(dex, GameData.Species(dex), here.Min(l => l.Mons[dex].Min), here.Max(l => l.Mons[dex].Max), best, lists.Any(l => !l.Mons.TryGetValue(dex, out var x) || x.Rate != best),
                    seasons.Contains(-1) || seasons.Length == 4 ? "" : string.Join(", ", seasons.Select(s => SeasonNames[s])));
            }).OrderByDescending(x => x.Rate)]);
        }), true);
    }

    // ---- Générations 3 et 4 -----------------------------------------------------------------------------------
    static readonly Dictionary<string, (int Gen, string Class, string Field)> Tables = new()
    {
        ["AXV"] = (3, "Encounters3RSE", "SlotsR"), ["AXP"] = (3, "Encounters3RSE", "SlotsS"), ["BPE"] = (3, "Encounters3RSE", "SlotsE"), ["BPR"] = (3, "Encounters3FRLG", "SlotsFR"), ["BPG"] = (3, "Encounters3FRLG", "SlotsLG"),
        ["ADA"] = (4, "Encounters4DPPt", "SlotsD"), ["APA"] = (4, "Encounters4DPPt", "SlotsP"), ["CPU"] = (4, "Encounters4DPPt", "SlotsPt"), ["IPK"] = (4, "Encounters4HGSS", "SlotsHG"), ["IPG"] = (4, "Encounters4HGSS", "SlotsSS"),
    };
    static string Method(string type) => type.Replace("Safari_", "") switch
    {
        "Grass" => "Hautes herbes et grottes", "Surf" => "Surf", "Old_Rod" => "Canne", "Good_Rod" => "Super Canne", "Super_Rod" => "Méga Canne", "Rock_Smash" => "Éclate-Roc", "Headbutt" or "HeadbuttSpecial" => "Coup d'Boule",
        "HoneyTree" => "Arbre à miel", "BugContest" => "Concours de capture", _ => "Apparition massive",
    };
    /// <summary>Les tables de PKHeX ne sont pas publiques : elles se lisent par leur nom, et un essai vérifie qu'elles sont toujours là.</summary>
    static WildZone? FromTables(string type, string field, int zone)
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        if (typeof(PKM).Assembly.GetType("PKHeX.Core." + type)?.GetField(field, Any)?.GetValue(null) is not Array areas || areas.GetType().GetElementType() is not { } area) return null;
        object? Get(object o, string name) => area.GetProperty(name, Any)?.GetValue(o) ?? area.GetField(name, Any)?.GetValue(o);
        var found = from object a in areas where Convert.ToInt32(Get(a, "Location")) == zone from object s in (Array)Get(a, "Slots")! let e = (IEncounterable)s select (Method: Method(Get(a, "Type")!.ToString()!), e.Species, e.LevelMin, e.LevelMax);
        return Wrap(Group(found.Select(x => (x.Method, x.Species, (int)x.LevelMin, (int)x.LevelMax))), false);
    }
    static IEnumerable<WildGroup> Group(IEnumerable<(string Method, ushort Dex, int Min, int Max)> l) =>
        l.GroupBy(x => x.Method).Select(g => new WildGroup(g.Key, [.. g.GroupBy(x => x.Dex).Select(s => new WildMon(s.Key, GameData.Species(s.Key), s.Min(x => x.Min), s.Max(x => x.Max)))]));

    /// <summary>« Area #11 - Route 20 Grass/Cave (rate=1) », puis une ligne « Patrat Lvs2-4 » par case.</summary>
    internal static WildZone? FromLog(IEnumerable<string> lines, int gen, string place)
    {
        // Un nom peut en commencer un autre : « Mt. Moon » et « Mt. Moon Square ». Le plus long qui convient l'emporte.
        var names = Enumerable.Range(0, 256).Select(i => (Fr: GameData.Location(gen, i), En: GameData.Location(GameInfo.GetStrings("en"), gen, i, true))).Where(n => n.En.Length > 0).OrderByDescending(n => n.En.Length).ToArray();
        var l = new List<(string, ushort, int, int)>(); bool wild = false; string? method = null;
        foreach (var line in lines)
        {
            if (line.StartsWith("( ")) { if (wild) break; wild = line.StartsWith("( Wild Pokemon {"); continue; } if (!wild) continue;
            if (Regex.Match(line, @"^Area #\d+ - (.+?)(?: \(rate=\d+\))?$") is { Success: true } a)
            {
                var title = a.Groups[1].Value; var at = names.FirstOrDefault(n => title.StartsWith(n.En + " ", StringComparison.OrdinalIgnoreCase)); method = at.Fr == place ? LogMethod(title[at.En.Length..]) : null; continue;
            }
            if (method != null && Regex.Match(line, @"^(.+) Lvs?(\d+)(?:-(\d+))?$") is { Success: true } m && GameData.DexFromName(m.Groups[1].Value) is > 0 and var dex) { int min = int.Parse(m.Groups[2].Value); l.Add((method, dex, min, m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : min)); }
        }
        return Wrap(Group(l), true);
    }
    static string LogMethod(string s)
    {
        bool Has(string x) => s.Contains(x, StringComparison.OrdinalIgnoreCase);
        return Has("Old Rod") ? "Canne" : Has("Good Rod") ? "Super Canne" : Has("Super Rod") ? "Méga Canne" : Has("Fishing") ? "Pêche" : Has("Surf") ? "Surf" : Has("Smash") ? "Éclate-Roc" : Has("Headbutt") ? "Coup d'Boule" : Has("Grass") || Has("Cave") ? "Hautes herbes et grottes" : "Autres rencontres";
    }
}
