using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Gba;
namespace PokeCoop.Pokemon.Voyage;

/// <summary>
/// Déplace le joueur dans Pokémon Émeraude anglaise ou française, randomisée ou non. Le programme (source : tools/terrain-gba) est dans la copie
/// en mémoire de la cartouche, et c'est le jeu lui-même qui change de carte, comme pour l'attaque Téléport. Il porte aussi le Repousse permanent.
/// </summary>
public sealed class VoyageGen3 : ITravelGame
{
    const uint Place = 0x08FFA000, Magic = 0x31524554; const int Room = 0x2000;
    // Boîte partagée avec le programme : structure « Box » de terrain.c.
    internal const uint Box = 0x0203FF40; internal const uint Repel = Box + 8, Want = Box + 9, Step = Box + 10, Target = Box + 12;
    const byte Rally = 1, Home = 2, StepWaiting = 0, StepStarted = 1, StepLanded = 2, StepArrived = 3;
    // Jeu : mêmes adresses en mémoire vive pour toutes les langues. Tables de symboles publiques de pret/pokeemerald.
    const uint Main = 0x030022C0, Locked = 0x03000F2C, Script = 0x03000E38, Fade = 0x02037FD4, Avatar = 0x02037590, Objects = 0x02037350, SaveBlock1 = 0x03005D8C;
    const int SafariFlag = 0x88C, Flags = 0x1270, HealPlace = 0x1C;
    internal const int SpotSize = 12; const byte Version = 1, Underwater = 0x10;

    /// <summary>Nombre de cartes de chaque groupe (data/maps/map_groups.json de pret/pokeemerald).</summary>
    internal static readonly int[] GroupSizes = [57, 5, 5, 6, 7, 8, 9, 7, 7, 14, 8, 17, 10, 23, 13, 15, 15, 2, 2, 2, 3, 1, 1, 1, 108, 61, 89, 2, 1, 13, 1, 1, 3, 1];
    static int Key(int group, int map) => group << 8 | map;
    static IEnumerable<int> Keys(int group, params (int From, int To)[] maps) => maps.SelectMany(m => Enumerable.Range(m.From, m.To - m.From + 1)).Select(m => Key(group, m));

    /// <summary>
    /// Lieux qui ne vivent que par une partie du jeu en cours (Ligue, Parc Safari, salles de câble et de concours, camion, paquebot, bases secrètes,
    /// ascenseurs, épreuves de la Zone de Combat, Tour Dresseurs) : on n'y arrive pas et on n'en part pas de cette façon.
    /// </summary>
    static readonly HashSet<int> Closed =
    [
        .. Keys(5, (2, 3)), .. Keys(6, (1, 2)), .. Keys(9, (3, 4)), .. Keys(13, (5, 5), (22, 22)), .. Keys(16, (0, 9), (11, 11)), .. Keys(25, (0, 60)),
        .. Keys(26, (0, 3), (6, 8), (11, 13), (15, 17), (19, 21), (23, 24), (26, 27), (29, 30), (32, 33), (35, 39), (61, 65), (88, 88)),
    ];
    /// <summary>On peut en partir, mais personne n'y est amené : îles des billets, Zone de Combat, Maison Piège, lieux qui apparaissent et disparaissent, cartes inutilisées.</summary>
    static readonly HashSet<int> NoArrival =
    [
        .. Keys(24, (39, 41), (74, 76), (94, 97), (102, 105)), .. Keys(26, (4, 5), (9, 10), (14, 14), (18, 18), (22, 22), (25, 25), (28, 28), (31, 31), (34, 34), (40, 59), (66, 87)),
        .. Keys(27, (0, 1)), .. Keys(29, (1, 10)),
    ];

    /// <summary>Une carte : sa taille, son genre et ses cases où l'on ne tient pas.</summary>
    internal sealed record Map(int Width, int Height, byte Type, bool[] Solid);
    const byte UnderwaterMap = 5;

    readonly Map?[][] _maps; readonly EmeraldRom.Edition _edition;
    internal VoyageGen3(EmeraldRom.Edition edition, Map?[][] maps) => (_edition, _maps) = (edition, maps);

    /// <summary>Null si ce jeu ne sait pas faire, ou si ses cartes ne sont pas lisibles.</summary>
    public static VoyageGen3? Create(RomIdentity rom)
    {
        if (EmeraldRom.Of(rom) is not { } e) return null;
        using var image = new RomImage(rom.Path); return ReadMaps(image, e.Groups) is { } maps ? new(e, maps) : null;
    }

    public static byte[]? Prepare(byte[] rom, bool active) =>
        EmeraldRom.Of(rom) is { } e ? GbaProgram.Install(rom, GbaProgram.Load($"voyage.{e.Code.ToLowerInvariant()}.bin"), Place, Room, Magic, active) : null;

    // ---- Cartes de la cartouche -----------------------------------------------------------------
    internal static Map?[][]? ReadMaps(RomImage rom, int groups)
    {
        var all = new Map?[GroupSizes.Length][]; int read = 0;
        for (int g = 0; g < all.Length; g++)
        {
            all[g] = new Map?[GroupSizes[g]]; uint list = rom.U32(groups + g * 4L);
            for (int n = 0; n < all[g].Length; n++) if ((all[g][n] = ReadMap(rom, rom.Gba32(list + (uint)n * 4))) != null) read++;
        }
        return read > 400 ? all : null;                                                // 518 cartes ; un jeu trop transformé n'en montre presque aucune
    }
    static Map? ReadMap(RomImage rom, uint header)
    {
        if (!rom.IsGba(header, 0x1C)) return null; uint layout = rom.Gba32(header); if (!rom.IsGba(layout, 0x18)) return null;
        uint w = rom.Gba32(layout), h = rom.Gba32(layout + 4), blocks = rom.Gba32(layout + 12); if (w is 0 or > 512 || h is 0 or > 512 || !rom.IsGba(blocks, (int)(w * h * 2))) return null;
        var b = rom.Gba(blocks, (int)(w * h * 2)); var solid = new bool[w * h]; for (int i = 0; i < solid.Length; i++) solid[i] = (b[i * 2 + 1] & 0x0C) != 0;
        return new((int)w, (int)h, rom.Gba(header + 0x17, 1)[0], solid);
    }
    Map? At(int group, int map) => group >= 0 && group < _maps.Length && map >= 0 && map < _maps[group].Length ? _maps[group][map] : null;

    // ---- Partie en cours ------------------------------------------------------------------------
    public string Id => "emeraude-1";
    static bool Installed(IGameMemory m) => m.U32(Box) == Magic;
    static bool InRam(uint at) => at is >= 0x02000000 and < 0x0203C000 && (at & 3) == 0;

    /// <summary>Sur la carte, contrôles libres, sans script ni fondu, le pas en cours fini : mêmes conditions que dans terrain.c.</summary>
    public bool Ready(IGameMemory m)
    {
        if (!Installed(m) || m.U32(Main) != _edition.FieldInput || m.U32(Main + 4) != _edition.FieldLoop || m.U8(Locked) != 0 || m.U8(Script) == 0 || (m.U8(Fade + 7) & 0x80) != 0) return false;
        return m.U8(Avatar + 6) == 0 && m.U8(Avatar + 3) != 1 && InRam(m.U32(SaveBlock1)) && !(DuoMailbox.Present(m) && DuoMailbox.State(m) != DuoPhase.Free);
    }
    public string? Stuck(IGameMemory m)
    {
        uint s = m.U32(SaveBlock1); if (!InRam(s)) return null;
        return Closed.Contains(Key(m.U8(s + 4), m.U8(s + 5))) || (m.U8(s + Flags + SafariFlag / 8) >> SafariFlag % 8 & 1) != 0
            ? "Impossible de partir d'ici de cette façon : sors d'abord normalement de cet endroit." : null;
    }

    public byte[]? Here(IGameMemory m, out string? problem)
    {
        problem = null; if (!Ready(m)) return null; uint s = m.U32(SaveBlock1);
        if ((m.U8(Avatar) & Underwater) != 0) { problem = "Personne ne peut te rejoindre sous l'eau : personne n'est déplacé."; return null; }
        int who = m.U8(Avatar + 5); if (who >= 16) return null; uint me = Objects + (uint)who * 0x24;
        var b = new byte[SpotSize]; b[0] = Version; b[1] = (byte)(m.U8(me + 0x18) & 15); b[2] = m.U8(s + 4); b[3] = m.U8(s + 5); b[4] = m.U8(me + 0x0B);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(6), m.S16(s)); BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(8), m.S16(s + 2));
        if (Valid(b)) return b;
        problem = "Personne ne peut arriver à cet endroit : personne n'est déplacé."; return null;
    }

    /// <summary>Rien de ce qui vient d'un ami n'entre dans la mémoire du jeu sans passer par ici.</summary>
    public bool Valid(byte[] b)
    {
        if (b.Length != SpotSize || b[0] != Version || b[1] is < 1 or > 4 || b[5] != 0 || b[10] != 0 || b[11] != 0) return false;
        int key = Key(b[2], b[3]); if (Closed.Contains(key) || NoArrival.Contains(key) || At(b[2], b[3]) is not { } map || map.Type == UnderwaterMap) return false;
        int x = BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(6)), y = BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(8));
        return x >= 0 && y >= 0 && x < map.Width && y < map.Height && !map.Solid[y * map.Width + x];
    }

    public bool HasHome(IGameMemory m)
    {
        uint s = m.U32(SaveBlock1); if (!InRam(s) || At(m.U8(s + HealPlace), m.U8(s + HealPlace + 1)) is not { } map) return false;
        int x = m.S16(s + HealPlace + 4), y = m.S16(s + HealPlace + 6); return (x | y) != 0 && x >= 0 && y >= 0 && x < map.Width && y < map.Height;
    }

    // ---- Départ ---------------------------------------------------------------------------------
    public bool Go(IGameMemory m, byte[]? spot)
    {
        if (!Ready(m) || spot != null && !Valid(spot)) return false;
        if (spot != null) m.Write(Target, [spot[2], spot[3], spot[1], spot[4], spot[6], spot[7], spot[8], spot[9]]);
        m.W8(Step, StepWaiting); m.W8(Want, spot != null ? Rally : Home); return true;
    }
    public TravelPhase Phase(IGameMemory m) => !Installed(m) ? TravelPhase.None : m.U8(Want) != 0 ? TravelPhase.Asked :
        m.U8(Step) switch { StepStarted or StepLanded => TravelPhase.Moving, StepArrived => TravelPhase.Arrived, _ => TravelPhase.None };
    public void Clear(IGameMemory m) { if (!Installed(m) || m.U8(Step) is StepStarted or StepLanded) return; m.W8(Want, 0); m.W8(Step, StepWaiting); }

    // ---- Repousse permanent ---------------------------------------------------------------------
    /// <summary>Allume ou éteint le Repousse permanent ; n'écrit que si quelque chose change.</summary>
    internal static void SetRepel(IGameMemory m, bool on) { if (Installed(m) && m.U8(Repel) != 0 != on) m.W8(Repel, on ? (byte)1 : (byte)0); }
    internal static bool RepelOn(IGameMemory m) => Installed(m) && m.U8(Repel) != 0;
}
