using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;

namespace PokeCoop.Pokemon.Jeux;

public sealed partial class RadicalRed
{
    // GetCurrentMapWildMonHeader (090C3550) : une liste de 17 h à 4 h, une autre
    // la journée, puis celle de Rouge Feu pour ce qui manque dans la première.
    const int Night = 0x1166428, Day = 0x1166AB8, Always = 0x72C984;
    static readonly string[] Hours = ["le jour, de 4 h à 17 h", "de 17 h à 4 h"];

    static readonly int[] Grass = [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1], Water = [60, 30, 5, 4, 1];
    static readonly (string Name, int Pointer, int First, int[] Chances)[] Methods =
    [
        ("Hautes herbes et grottes", 4, 0, Grass), ("Surf", 8, 0, Water), ("Éclate-Roc", 12, 0, Water),
        ("Canne", 16, 0, [70, 30]), ("Super Canne", 16, 2, [60, 20, 20]), ("Méga Canne", 16, 5, [40, 40, 15, 4, 1]),
    ];

    /// <summary>Les tables de cette révision sont à leur place, quel que soit leur contenu.</summary>
    static bool SameTables(RomImage image) => image.Length == 0x2000000 && image.U32(0x82990) == 0x08000000 + Always
        && image.U32(Groups) == 0x08352004 && image.U32(0x138) == 0x097FE6CC && image.U32(0x1BC) == 0x097B98EC;

    public override WildZone? Wild(string romPath, string place, string slot, bool mixed)
    {
        using var image = new RomImage(romPath);
        if (!SameTables(image)) return null;
        int zone = slot.StartsWith("route:") && int.TryParse(slot.AsSpan(6), out int n) && GameData.Location(3, n) == place
            ? n : Enumerable.Range(0, 256).FirstOrDefault(i => GameData.Location(3, i) == place, -1);
        return zone < 0 ? null : Wild(image, zone);
    }

    static Dictionary<int, int> Headers(RomImage image, int table)
    {
        var maps = new Dictionary<int, int>();
        // La Grotte Métamorphe a neuf fiches : le jeu n'emploie que la première.
        for (int i = 0; i < 512 && image.At(table + i * 20, 2) is [not 255, _] h; i++) maps.TryAdd(h[0] << 8 | h[1], table + i * 20);
        return maps;
    }

    internal static WildZone? Wild(RomImage image, int zone)
    {
        var always = Headers(image, Always);
        Dictionary<int, int>[] timed = [Headers(image, Day), Headers(image, Night)];
        int[] here = [.. timed.SelectMany(t => t.Keys).Concat(always.Keys).Distinct().Where(id =>
        {
            uint group = image.Gba32((uint)(0x08000000 + Groups + 4 * (id >> 8)));
            return image.Gba(image.Gba32(group + 4u * (uint)(id & 255)), 28) is { IsEmpty: false } m && m[20] == zone;
        })];

        // Même espèce sur plusieurs étages : niveaux réunis, plus haute chance retenue.
        var groups = new List<WildGroup>();
        foreach (var method in Methods)
        {
            var lists = new List<(int Time, Dictionary<ushort, (int Min, int Max, int Rate)> Mons)>();
            foreach (int map in here)
                for (int time = 0; time < 2; time++)
                {
                    uint info = timed[time].TryGetValue(map, out int at) ? image.U32(at + method.Pointer) : 0;
                    if (info == 0 && always.TryGetValue(map, out at)) info = image.U32(at + method.Pointer);
                    if (Read(image, info, method.First, method.Chances) is { Count: > 0 } mons) lists.Add((time, mons));
                }
            if (lists.Count == 0) continue;
            groups.Add(new(method.Name, [.. lists.SelectMany(l => l.Mons.Keys).Distinct().Select(dex =>
            {
                var found = lists.Where(l => l.Mons.ContainsKey(dex)).ToList();
                int best = found.Max(l => l.Mons[dex].Rate);
                int[] times = [.. found.Select(l => l.Time).Distinct()];
                return new WildMon(dex, GameData.Species(dex), found.Min(l => l.Mons[dex].Min), found.Max(l => l.Mons[dex].Max), best,
                    lists.Where(l => times.Contains(l.Time)).Any(l => !l.Mons.TryGetValue(dex, out var x) || x.Rate != best),
                    times.Length == 2 ? "" : Hours[times[0]]);
            }).OrderByDescending(m => m.Rate)]));
        }
        return groups.Count > 0 ? new(groups, true) : null;
    }

    static Dictionary<ushort, (int Min, int Max, int Rate)>? Read(RomImage image, uint info, int first, int[] chances)
    {
        if (image.Gba(info, 8) is not { IsEmpty: false } h || h[0] == 0) return null;
        uint list = image.Gba32(info + 4);
        var mons = new Dictionary<ushort, (int Min, int Max, int Rate)>();
        for (int i = 0; i < chances.Length; i++)
        {
            if (image.Gba(list + 4 * (uint)(first + i), 4) is not { IsEmpty: false } b) break;
            ushort dex = National(image, (ushort)(b[2] | b[3] << 8));
            if (dex == 0) continue;
            int min = Math.Min(b[0], b[1]), max = Math.Max(b[0], b[1]);
            mons[dex] = mons.TryGetValue(dex, out var o) ? (Math.Min(o.Min, min), Math.Max(o.Max, max), o.Rate + chances[i]) : (min, max, chances[i]);
        }
        return mons;
    }

    public override Func<ushort, SpriteImage?>? Icons(IGameMemory memory, string romPath)
    {
        // Les pages déjà lues restent en mémoire partagée : le lecteur vit aussi longtemps que l'écran de jeu.
        var image = new RomImage(romPath);
        if (!SameTables(image)) { image.Dispose(); return null; }
        var species = new Dictionary<ushort, ushort>();
        // La première espèce d'un numéro est sa forme de base.
        for (ushort s = 1; s < SpeciesCount; s++) if (National(image, s) is > 0 and var dex) species.TryAdd(dex, s);
        return dex => species.TryGetValue(dex, out ushort s) ? Icon(image, s) : null;
    }

    internal static SpriteImage? Icon(RomImage image, ushort species)
    {
        if (image.Gba(image.U32(0x13C) + species, 1) is not [< 3 and var bank]) return null;
        var tiles = image.Gba(image.Gba32(image.U32(0x138) + 4u * species), 512);
        var palette = image.Gba(image.Gba32(image.U32(0x140) + 8u * bank), 32);
        return tiles.IsEmpty || palette.IsEmpty ? null : SpeciesIcon.Decode(tiles, palette);
    }
}
