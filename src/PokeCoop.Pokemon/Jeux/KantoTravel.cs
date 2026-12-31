using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;

namespace PokeCoop.Pokemon.Jeux;

/// <summary>Rassemblement et Unstuck dans Rouge Feu et Vert Feuille. Programme : tools/kanto-gba/travel.c.</summary>
sealed class KantoTravel : ITravelGame
{
    // Structure « Box » de travel.c.
    const uint Box = 0x0203FF50, Want = Box + 4, Step = Box + 5, Direction = Box + 6, Group = Box + 8, DuoBusy = Box + 10, X = Box + 12;
    const byte Rally = 1, Home = 2, StepWaiting = 0, StepStarted = 1, StepLanded = 2, StepArrived = 3;

    const uint ScriptStatus = 0x03000EA8, Fade = 0x02037AB8, Avatar = 0x02037078, Objects = 0x02036E38, QuestLog = 0x0203ADFA;
    const int Flags = 0xEE0, SafariFlag = 0x800, HealPlace = 0x1C;
    const int SpotSize = 12;
    const byte Version = 1;

    /// <summary>Nombre de cartes de chaque groupe (data/maps/map_groups.json de pret/pokefirered).</summary>
    static readonly int[] GroupSizes =
    [
        5, 123, 60, 66, 4, 6, 8, 10, 6, 8, 20, 10, 8, 2, 10, 4, 2, 2, 2, 1, 1, 2, 2, 3, 2, 3, 2, 1, 1, 1, 1, 7, 5, 5, 8, 8, 5, 5, 1, 1, 1, 2, 1,
    ];

    static int Key(int group, int map) => group << 8 | map;
    static IEnumerable<int> Keys(int group, int from, int to) => Enumerable.Range(from, to - from + 1).Select(map => Key(group, map));

    /// <summary>
    /// Lieux qui ne vivent que par une partie du jeu en cours : salles de câble, ascenseurs, Parc Safari, Ligue, étages de la Tour Dresseurs.
    /// On n'y arrive pas et on n'en part pas de cette façon.
    /// </summary>
    static readonly HashSet<int> Closed =
    [
        .. Keys(0, 0, 4),
        Key(1, 46), Key(1, 58), .. Keys(1, 63, 71), .. Keys(1, 75, 80),
        .. Keys(2, 1, 9), Key(2, 11),
        Key(10, 6),
    ];

    /// <summary>On peut en partir, mais personne n'y est amené : L'Océane, qui lève l'ancre, îles des billets, cartes inutilisées.</summary>
    static readonly HashSet<int> NoArrival =
    [
        .. Keys(1, 4, 29),
        Key(2, 0), .. Keys(2, 36, 56), Key(2, 58), Key(2, 59),
        .. Keys(3, 50, 53),
        Key(18, 1), Key(27, 0), Key(29, 0), Key(31, 5),
    ];

    sealed record Map(int Width, int Height, bool[] Solid);

    readonly Map?[][] _maps;
    KantoTravel(Map?[][] maps) => _maps = maps;

    public static KantoTravel? Create(RomIdentity rom)
    {
        if (!KantoRom.Supports(rom, KantoRom.Travel)) return null;
        using var image = new RomImage(rom.Path);
        return ReadMaps(image) is { } maps ? new(maps) : null;
    }

    // ---- Cartes de la cartouche -----------------------------------------------------------------

    static Map?[][]? ReadMaps(RomImage rom)
    {
        uint groups = rom.Gba32(KantoRom.MapGroupsPointer);
        int read = 0;
        var all = new Map?[GroupSizes.Length][];
        for (int group = 0; group < all.Length; group++)
        {
            all[group] = new Map?[GroupSizes[group]];
            uint list = rom.Gba32(groups + (uint)group * 4);
            for (int map = 0; map < all[group].Length; map++)
                if ((all[group][map] = ReadMap(rom, rom.Gba32(list + (uint)map * 4))) != null)
                    read++;
        }
        return read > 400 ? all : null; // 425 cartes ; un jeu trop transformé n'en montre presque aucune
    }

    static Map? ReadMap(RomImage rom, uint header)
    {
        if (!rom.IsGba(header, 0x1C)) return null;
        uint layout = rom.Gba32(header);
        if (!rom.IsGba(layout, 0x18)) return null;
        uint width = rom.Gba32(layout), height = rom.Gba32(layout + 4), blocks = rom.Gba32(layout + 12);
        if (width is 0 or > 512 || height is 0 or > 512 || !rom.IsGba(blocks, (int)(width * height * 2))) return null;

        var data = rom.Gba(blocks, (int)(width * height * 2));
        var solid = new bool[width * height];
        for (int i = 0; i < solid.Length; i++)
            solid[i] = (data[i * 2 + 1] & 0x0C) != 0;
        return new((int)width, (int)height, solid);
    }

    Map? At(int group, int map) => group >= 0 && group < _maps.Length && map >= 0 && map < _maps[group].Length ? _maps[group][map] : null;

    // ---- Partie en cours ------------------------------------------------------------------------

    /// <summary>Rouge Feu et Vert Feuille ont les mêmes cartes : on peut s'y rejoindre d'un jeu à l'autre.</summary>
    public string Id => "kanto-1";

    static bool Installed(IGameMemory m) => m.U32(Box) == KantoRom.Travel.Magic;
    static bool InRam(uint at) => at is >= 0x02000000 and < 0x0203C000 && (at & 3) == 0;

    /// <summary>Sur la carte, contrôles libres, sans script ni fondu, le pas en cours fini : mêmes conditions que dans travel.c.</summary>
    public bool Ready(IGameMemory m) =>
        Installed(m) && KantoGba.OnField(m) && m.U8(ScriptStatus) != 0 && (m.U8(Fade + 7) & 0x80) == 0 && m.U8(QuestLog) != 2
        && m.U8(Avatar + 6) == 0 && m.U8(Avatar + 3) != 1 && InRam(m.U32(KantoGba.SaveBlock1)) && m.U8(DuoBusy) == 0;

    public string? Stuck(IGameMemory m)
    {
        uint save = m.U32(KantoGba.SaveBlock1);
        if (!InRam(save)) return null;
        return Closed.Contains(Key(m.U8(save + 4), m.U8(save + 5))) || (m.U8(save + Flags + SafariFlag / 8) >> SafariFlag % 8 & 1) != 0
            ? "Impossible de partir d'ici de cette façon : sors d'abord normalement de cet endroit." : null;
    }

    public byte[]? Here(IGameMemory m, out string? problem)
    {
        problem = null;
        if (!Ready(m)) return null;
        int who = m.U8(Avatar + 5);
        if (who >= 16) return null;

        uint save = m.U32(KantoGba.SaveBlock1), me = Objects + (uint)who * 0x24;
        var spot = new byte[SpotSize];
        spot[0] = Version;
        spot[1] = (byte)(m.U8(me + 0x18) & 15);
        spot[2] = m.U8(save + 4);
        spot[3] = m.U8(save + 5);
        spot[4] = m.U8(me + 0x0B);
        BinaryPrimitives.WriteInt16LittleEndian(spot.AsSpan(6), m.S16(save));
        BinaryPrimitives.WriteInt16LittleEndian(spot.AsSpan(8), m.S16(save + 2));
        if (Valid(spot)) return spot;

        problem = "Personne ne peut arriver à cet endroit : personne n'est déplacé.";
        return null;
    }

    /// <summary>Rien de ce qui vient d'un ami n'entre dans la mémoire du jeu sans passer par ici.</summary>
    public bool Valid(byte[] spot)
    {
        if (spot.Length != SpotSize || spot[0] != Version || spot[1] is < 1 or > 4 || spot[5] != 0 || spot[10] != 0 || spot[11] != 0) return false;
        int key = Key(spot[2], spot[3]);
        if (Closed.Contains(key) || NoArrival.Contains(key) || At(spot[2], spot[3]) is not { } map) return false;
        int x = BinaryPrimitives.ReadInt16LittleEndian(spot.AsSpan(6)), y = BinaryPrimitives.ReadInt16LittleEndian(spot.AsSpan(8));
        return x >= 0 && y >= 0 && x < map.Width && y < map.Height && !map.Solid[y * map.Width + x];
    }

    public bool HasHome(IGameMemory m)
    {
        uint save = m.U32(KantoGba.SaveBlock1);
        if (!InRam(save) || At(m.U8(save + HealPlace), m.U8(save + HealPlace + 1)) is not { } map) return false;
        int x = m.S16(save + HealPlace + 4), y = m.S16(save + HealPlace + 6);
        return (x | y) != 0 && x >= 0 && y >= 0 && x < map.Width && y < map.Height;
    }

    // ---- Départ ---------------------------------------------------------------------------------

    public bool Go(IGameMemory m, byte[]? spot)
    {
        if (!Ready(m) || spot != null && !Valid(spot)) return false;
        if (spot != null)
        {
            m.Write(Direction, [spot[1], spot[4], spot[2], spot[3]]);
            m.Write(X, spot.AsSpan(6, 4));
        }
        m.W8(Step, StepWaiting);
        m.W8(Want, spot != null ? Rally : Home);
        return true;
    }

    public TravelPhase Phase(IGameMemory m)
    {
        if (!Installed(m)) return TravelPhase.None;
        if (m.U8(Want) != 0) return TravelPhase.Asked;
        return m.U8(Step) switch
        {
            StepStarted or StepLanded => TravelPhase.Moving,
            StepArrived => TravelPhase.Arrived,
            _ => TravelPhase.None,
        };
    }

    public void Clear(IGameMemory m)
    {
        if (!Installed(m) || m.U8(Step) is StepStarted or StepLanded) return;
        m.W8(Want, 0);
        m.W8(Step, StepWaiting);
    }
}
