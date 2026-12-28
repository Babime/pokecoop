using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
namespace PokeCoop.Pokemon.Voyage;

/// <summary>
/// Déplace le joueur dans Pokémon Version Noire 2 anglaise (IREO v0), randomisée ou non. La cartouche n'est jamais modifiée : le programme
/// (source : tools/voyage-nds) est posé en mémoire inutilisée, et c'est le jeu lui-même qui change de carte, comme pour l'attaque Téléport.
/// Aucune instruction du jeu n'est remplacée : seul un pointeur l'est, le temps d'un départ.
/// </summary>
public sealed class VoyageGen5 : ITravelGame
{
    internal const uint Place = 0x023D8400, GameSystem = 0x021410F4;
    const uint Header = 0x023FFE0C, Magic = 0x31594F56; const int Room = 0x400;
    // Boîte partagée avec le programme : structure « Box » de voyage.c.
    const uint Entry = Place + 4, Original = Place + 8, Want = Place + 12, Step = Place + 13, Form = Place + 14, Arrival = Place + 16;
    const byte Rally = 1, Home = 2, StepWaiting = 0, StepStarted = 1, StepArrived = 2;
    const int SpawnSize = 28; internal const int SpotSize = 4 + SpawnSize;
    const byte Version = 1, OnFoot = 0, Bike = 1, Surf = 2;

    /// <summary>Fonctions qui proposent un évènement au jeu, selon le type de carte. Celle de la Salle Union n'y est pas : on n'en part pas.</summary>
    static readonly uint[] Providers = [0x0218185D, 0x02181A29, 0x02181CB1];
    /// <summary>Début de chaque fonction appelée par le programme (tools/voyage-nds/ireo.ld).</summary>
    internal static readonly uint[] Used =
    [
        0x02016D68, 0x02016EDC, 0x02016AD8, 0x02016AF0, 0x02027ACC, 0x021804F0, 0x0219A6AC, 0x0219A598, 0x0217DD54, 0x0217D2B0, 0x0215C6B0, 0x021B870C, 0x021B878C,
        0x020171F4, 0x0201749C, 0x0218055C, 0x020175A8, 0x0202FFC8, 0x02030000, 0x021B50C8, 0x02006254, 0x02017310, 0x02154EB0, 0x02154EC4, 0x020190C8, 0x020172BC,
    ];
    internal const uint Expected = 0x7E1C9532;

    /// <summary>
    /// Lieux qui ne vivent que par une partie du jeu en cours (métro, plateau de tournage, Entralink, Salle Union, étages tirés au sort, scènes…) :
    /// on n'y arrive pas et on n'en part pas de cette façon.
    /// </summary>
    static readonly HashSet<int> Closed =
    [
        52, 75, 76, 78, 148, 149, 150, 151, 193, .. Enumerable.Range(241, 8), 279, .. Enumerable.Range(280, 37), 422, .. Enumerable.Range(480, 8), 492, 493, 518,
        567, 568, 574, 586, .. Enumerable.Range(597, 5), 603, 606, 607,
    ];
    /// <summary>Cartes où l'on suit des rails au lieu de cases, et leur fichier.</summary>
    static readonly Dictionary<int, int> Rails = new()
    {
        [0] = 0, [28] = 1, [30] = 2, [36] = 3, [66] = 4, [114] = 5, [121] = 6, [137] = 7, [140] = 8, [141] = 9, [142] = 10, [143] = 11, [144] = 12, [209] = 13, [211] = 14,
        [214] = 15, [249] = 17, [255] = 18, [464] = 19, [338] = 20, [339] = 21, [340] = 22, [341] = 23, [424] = 24,
    };

    /// <summary>Plan d'une carte : morceaux de 32 cases, et la zone à laquelle chacun appartient si la carte en réunit plusieurs.</summary>
    internal sealed record Grid(int Width, int Height, uint[] Parts, uint[]? Zones);
    internal sealed record Maps(int[] MatrixOf, Grid?[] Grids, IReadOnlyDictionary<int, int[]> RailLengths);

    readonly byte[] _program; readonly Maps _maps; readonly uint _expected;
    internal VoyageGen5(byte[] program, Maps maps, uint expected)
    {
        if (program.Length is < 44 or > Room || U32(program, 0) != Magic || U32(program, 4) is < Place + 44 or >= Place + Room) throw new InvalidDataException("Programme de déplacement invalide.");
        (_program, _maps, _expected) = (program, maps, expected);
    }

    /// <summary>Pourquoi les déplacements n'existent pas dans cette partie ; null : ils marchent.</summary>
    public static string? UnavailableReason(RomIdentity rom, bool sharedGame) =>
        sharedGame ? "Indisponible en partie partagée : il n'y a qu'un seul personnage." :
        !NativeFieldOverlay.IsBlack2(rom) ? "Indisponible pour ce jeu ou cette version (pris en charge sur Noir 2 anglais, randomisé ou non)." : null;

    /// <summary>Null si ce jeu ne sait pas faire, ou si ses cartes ne sont pas lisibles.</summary>
    public static VoyageGen5? Create(RomIdentity rom) => UnavailableReason(rom, false) == null && ReadMaps(rom.Path) is { } maps ? new(LoadProgram(), maps, Expected) : null;

    internal static byte[] LoadProgram()
    {
        using var s = typeof(VoyageGen5).Assembly.GetManifestResourceStream("voyage.ireo.bin") ?? throw new InvalidOperationException("Programme de déplacement manquant.");
        var b = new byte[s.Length]; s.ReadExactly(b); return b;
    }

    // ---- Cartes de la cartouche -----------------------------------------------------------------
    static Maps? ReadMaps(string path)
    {
        using var rom = new RomImage(path);
        List<ArraySegment<byte>> Files(string p) => rom.NdsFile(p) is { } f ? RomImage.Narc(f) : [];
        var headers = Files("a/0/1/2"); var grids = Files("a/0/0/9"); var paths = Files("a/1/1/0"); var rails = Files("a/0/7/8");
        if (headers.Count == 0 || headers[0].Count < 48 || grids.Count == 0) return null;
        var lengths = new Dictionary<int, int[]>();
        foreach (var (zone, id) in Rails) if (id < paths.Count && paths[id].Count >= 2 && U16(paths[id], 0) is var file && file < rails.Count && ReadRail(rails[file]) is { } r) lengths[zone] = r;
        return new([.. Enumerable.Range(0, headers[0].Count / 48).Select(z => (int)U16(headers[0], z * 48 + 4))], [.. grids.Select(g => ReadGrid(g))], lengths);
    }
    internal static Grid? ReadGrid(ReadOnlySpan<byte> b)
    {
        if (b.Length < 8) return null; bool shared = U32(b, 0) != 0; int w = U16(b, 4), h = U16(b, 6); if (w is 0 or > 256 || h is 0 or > 256) return null; int n = w * h; if (b.Length < 8 + n * (shared ? 8 : 4)) return null;
        var parts = new uint[n]; for (int i = 0; i < n; i++) parts[i] = U32(b, 8 + i * 4); if (!shared) return new(w, h, parts, null);
        var zones = new uint[n]; for (int i = 0; i < n; i++) zones[i] = U32(b, 8 + (n + i) * 4); return new(w, h, parts, zones);
    }
    /// <summary>Longueur de chaque rail, en cases.</summary>
    internal static int[]? ReadRail(ReadOnlySpan<byte> b)
    {
        if (b.Length < 28) return null; uint from = U32(b, 12), to = U32(b, 16); if (from > to || to > b.Length || to - from > 72 * 512) return null;
        var r = new int[(to - from) / 72]; for (int i = 0; i < r.Length; i++) r[i] = (int)Math.Min(U32(b, (int)from + i * 72 + 20), 4096); return r;
    }

    // ---- Partie en cours ------------------------------------------------------------------------
    public string Id => "noir2-1-IREO";
    static uint Provider(IGameMemory m) => m.U32(m.U32(GameSystem) + 0x10);
    /// <summary>Fiche du joueur : zone, position, rail, angle, à pied ou en surf.</summary>
    static byte[]? Player(IGameMemory m, out uint data) { data = m.U32(m.U32(GameSystem) + 0x1C); return InRam(data) ? m.Bytes(data + 0x114, 0x44) : null; }

    public bool Ready(IGameMemory m)
    {
        Span<byte> head = stackalloc byte[0x13]; if (!m.Read(Header, head) || !head[..4].SequenceEqual("IREO"u8) || head[0x12] != 0) return false;
        if (!NativeFieldOverlay.Black2IsClear(m) || Player(m, out _) == null || DuoRam.Present(m) && DuoRam.State(m) != DuoPhase.Free) return false;
        return Provider(m) is var p && (Providers.Contains(p) || p == U32(_program, 4));
    }
    public string? Stuck(IGameMemory m) => Player(m, out _) is { } p && Closed.Contains(U16(p, 0)) ? "Impossible de partir d'ici de cette façon : sors d'abord normalement de cet endroit." : null;

    public byte[]? Here(IGameMemory m, out string? problem)
    {
        problem = null; if (!Ready(m) || Player(m, out _) is not { } p) return null;
        int zone = U16(p, 0), form = p[0x40]; if (form is not (OnFoot or Bike or Surf)) { problem = "Personne ne peut te rejoindre sous l'eau : personne n'est déplacé."; return null; }
        var b = new byte[SpotSize]; b[0] = Version; b[1] = (byte)(form == Surf ? Surf : OnFoot);                // un ami peut ne pas avoir de vélo
        // Fiche d'arrivée du jeu (ZoneSpawnInfo) : par position, zone, regard, puis case ou rail.
        W32(b, 4, 1); W16(b, 8, zone); W16(b, 10, 0xFFFF); W16(b, 12, (U16(p, 0x18) + 0x2000 >> 14 & 3) switch { 0 => 1, 1 => 3, 2 => 2, _ => 4 });
        if (p[0x1B] != 0) { if (p[0x12] == 0) return null; W32(b, 16, 1); p.AsSpan(0x10, 8).CopyTo(b.AsSpan(20)); }       // sur un croisement de rails : attendre un pas de plus
        else { if (!Centred(U32(p, 4)) || !Centred(U32(p, 12))) return null; p.AsSpan(4, 12).CopyTo(b.AsSpan(20)); }
        if (Valid(b)) return b;
        problem = "Personne ne peut arriver à cet endroit : personne n'est déplacé."; return null;
    }

    static bool Centred(uint x) => (x & 0xFFFF) == 0x8000;
    /// <summary>Rien de ce qui vient d'un ami n'entre dans la mémoire du jeu sans passer par ici.</summary>
    public bool Valid(byte[] b)
    {
        if (b.Length != SpotSize || b[0] != Version || b[1] is not (OnFoot or Surf) || U16(b, 2) != 0 || U32(b, 4) != 1 || U16(b, 10) != 0xFFFF || U16(b, 12) is < 1 or > 4 || U16(b, 14) != 0) return false;
        int zone = U16(b, 8); if (zone >= _maps.MatrixOf.Length || Closed.Contains(zone)) return false;
        if (U32(b, 16) == 1)
            return U32(b, 28) == 0 && b[22] == 1 && b[23] <= 4 && Math.Abs((int)(short)U16(b, 24)) <= 64 && _maps.RailLengths.TryGetValue(zone, out var rails) && U16(b, 20) < rails.Length && U16(b, 26) <= rails[U16(b, 20)];
        uint x = U32(b, 20), z = U32(b, 28); int matrix = _maps.MatrixOf[zone];
        if (U32(b, 16) != 0 || !Centred(x) || !Centred(z) || (int)U32(b, 24) is < -0x1000000 or > 0x1000000 || matrix >= _maps.Grids.Length || _maps.Grids[matrix] is not { } g) return false;
        uint cx = x >> 21, cz = z >> 21; if (cx >= g.Width || cz >= g.Height) return false; long at = cz * g.Width + cx;
        return g.Parts[at] != uint.MaxValue && (g.Zones == null || g.Zones[at] == zone);
    }

    public bool HasHome(IGameMemory m) => Player(m, out var data) != null && m.U32(data + 0x15C) is var save && InRam(save) && m.U16(save + 0x70) is >= 1 and <= 0x52;

    // ---- Départ ---------------------------------------------------------------------------------
    public bool Go(IGameMemory m, byte[]? spot)
    {
        if (!Ready(m) || !Install(m)) return false; uint system = m.U32(GameSystem), provider = Provider(m), entry = U32(_program, 4);
        if (provider != entry) W32(m, Original, provider);
        if (spot != null) { m.W8(Form, spot[1]); m.Write(Arrival, spot.AsSpan(4)); }
        m.W8(Step, StepWaiting); m.W8(Want, spot != null ? Rally : Home); W32(m, system + 0x10, entry); return true;
    }
    public TravelPhase Phase(IGameMemory m)
    {
        if (m.U32(Place) != Magic) return TravelPhase.None;
        if (m.U8(Want) != 0) return Provider(m) == m.U32(Entry) ? TravelPhase.Asked : TravelPhase.None;
        return m.U8(Step) switch { StepStarted => TravelPhase.Moving, StepArrived => TravelPhase.Arrived, _ => TravelPhase.None };
    }
    public void Clear(IGameMemory m)
    {
        if (m.U32(Place) != Magic || m.U8(Step) == StepStarted) return;
        if (Provider(m) == m.U32(Entry) && Providers.Contains(m.U32(Original))) W32(m, m.U32(GameSystem) + 0x10, m.U32(Original));
        m.W8(Want, 0); m.W8(Step, StepWaiting);
    }

    /// <summary>Pose le programme si la place est libre et si le jeu contient bien les fonctions attendues.</summary>
    bool Install(IGameMemory m)
    {
        if (m.Bytes(Place, Room) is not { } room || Sum(m) != _expected) return false;
        if (U32(room, 0) == Magic && room.AsSpan(44, _program.Length - 44).SequenceEqual(_program.AsSpan(44)) && U32(room, 4) == U32(_program, 4)) return true;
        // Place libre, ou programme d'une autre version resté dans un état enregistré ; jamais pendant qu'il est appelé.
        if (U32(room, 0) == Magic ? Provider(m) == U32(room, 4) : room.AsSpan().ContainsAnyExcept((byte)0)) return false;
        return m.Write(Place, new byte[Room]) && m.Write(Place, _program);
    }
    internal static uint Sum(IGameMemory m)
    {
        uint sum = 2166136261; foreach (var at in Used) { if (m.Bytes(at, 16) is not { } code) return 0; foreach (var x in code) sum = (sum ^ x) * 16777619; }
        return sum;
    }

    static bool InRam(uint at) => at is >= 0x02000000 and < 0x023E0000 && (at & 3) == 0;
    static uint U32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);
    static ushort U16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    static void W32(byte[] b, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(o), v);
    static void W16(byte[] b, int o, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o), (ushort)v);
    static void W32(IGameMemory m, uint at, uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); m.Write(at, b); }
}
