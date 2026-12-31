using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Duo;

/// <summary>Pokémon Émeraude à deux. Rien de ce qui vient de l'ami n'entre dans la mémoire du jeu sans passer par <see cref="Check"/>.</summary>
public sealed class DuoGame : IDuoGame
{
    const int Head = DuoMailbox.HeadSize, Mon = DuoMailbox.MonSize, BMon = 88; const int Species = 411, Move = 354, Item = 376, Trainers = 855;
    public string Id { get; }
    DuoGame(string id) => Id = id;
    /// <summary>Null si ce jeu ne sait pas faire. <paramref name="prepared"/> : le moteur tourne sur la copie préparée.</summary>
    public static IDuoGame? Create(RomIdentity rom, bool prepared) => Jeux.GameSupports.For(rom) is { } own ? own.Duo(rom, prepared) : rom.GameCode == DuoRam.Black2.Code ? new DuoGen5("noir2-1-IREO", DuoRam.Black2) : prepared && DuoRom.Known(rom.GameCode) ? new DuoGame("emeraude-2-" + rom.GameCode) : null;

    public bool Present(IGameMemory m) => DuoMailbox.Present(m);
    public bool Place(IGameMemory m) => false;                                                          // déjà dans la copie de la cartouche
    public DuoPhase Phase(IGameMemory m) => DuoMailbox.State(m);
    public bool Ready(IGameMemory m) => DuoMailbox.Ready(m);
    public void Allow(IGameMemory m, bool trainers, bool leaders, bool near, byte life, ushort wait) =>
        DuoMailbox.Allow(m, (trainers ? DuoAllow.Trainers : 0) | (leaders ? DuoAllow.Leaders : 0) | (near ? DuoAllow.PartnerNear : 0), life, wait);
    public List<byte[]> Take(IGameMemory m) => DuoMailbox.Take(m);
    public bool Give(IGameMemory m, byte[] message) => DuoMailbox.Give(m, message);
    public byte[] Refusal(byte[] ask) { var b = new byte[Head]; b[0] = (byte)DuoType.Refuse; b[1] = ask[1]; return b; }

    public DuoCheck Check(IGameMemory m, byte[] b)
    {
        if (!WellFormed(b)) return DuoCheck.Bad;
        var type = (DuoType)b[0]; if (type == DuoType.Ask) return DuoCheck.Ask; if (type == DuoType.Cancel) return DuoCheck.Cancel;
        if (b[1] != DuoMailbox.Battle(m)) return DuoCheck.Ignore;                                      // reste d'un combat précédent
        var phase = DuoMailbox.State(m); var role = DuoMailbox.Role(m);
        return type switch
        {
            DuoType.Accept or DuoType.Refuse => phase == DuoPhase.Asking,
            DuoType.Choice or DuoType.ExpDone => role == DuoRole.Lead && phase == DuoPhase.Battle,
            DuoType.Item => phase == DuoPhase.Battle,                                                  // le sac : dans les deux sens
            DuoType.Start => phase == DuoPhase.Joining,
            _ => phase == DuoPhase.Joining || role == DuoRole.Guest && phase == DuoPhase.Battle,
        } ? DuoCheck.Good : DuoCheck.Ignore;
    }

    static ushort R2(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    static uint R4(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);

    /// <summary>Taille exacte et valeurs dans les limites du jeu, quel que soit le moment.</summary>
    public static bool WellFormed(ReadOnlySpan<byte> b)
    {
        if (b.Length < Head || R2(b, 4) != b.Length - Head || b[2] > 3 || b[3] > 15) return false; var d = b[Head..];
        return (DuoType)b[0] switch
        {
            DuoType.Order => Order(d),
            DuoType.Exp => d.Length == 4 + 4 * BMon && d[0] <= 3 && Fighter(d[4..]) && Fighter(d[(4 + BMon)..]) && Fighter(d[(4 + 2 * BMon)..]) && Fighter(d[(4 + 3 * BMon)..]),
            DuoType.End => d.Length == 2 && d[0] is 1 or 2 or 3,
            DuoType.Choice => d.Length == 12 && d[1] is >= 0x12 and <= 0x16,
            DuoType.ExpDone => d.Length == 3 * Mon + BMon && Team(d[..(3 * Mon)], 0) && Fighter(d[(3 * Mon)..]),
            DuoType.Fight => d.Length == 4 * BMon + 4 && Staged(d[..BMon]) && Staged(d.Slice(BMon, BMon)) && Staged(d.Slice(2 * BMon, BMon)) && Staged(d.Slice(3 * BMon, BMon)) && R4(d, 4 * BMon) <= 5,
            DuoType.Item => d.Length == 4 + Mon + BMon && d[0] < 6 && d[1] <= 5 && Whole(d.Slice(4, Mon)) && Staged(d[(4 + Mon)..]),
            DuoType.Ask => d.Length == 8,
            DuoType.Accept => d.Length == DuoMailbox.AcceptSize && Team(d[28..], 0),
            DuoType.Refuse or DuoType.Cancel => d.Length == 0,
            DuoType.Start => Start(d),
            _ => false,
        };
    }

    static bool Order(ReadOnlySpan<byte> d)
    {
        if (d.Length is < 1 or > 0x200) return false;
        return d[0] switch
        {
            1 or 3 => d.Length >= 3 && d[1] + d[2] <= Mon,                                              // lecture ou écriture dans un Pokémon : jamais à côté
            0x1E or 0x37 => false,                                                                     // copie libre en mémoire, fin de combat par câble : jamais utiles ici
            5 or 6 => d.Length >= 2 && d[1] < 6,                                                       // entrée d'un Pokémon : sa place
            0x0F => d.Length >= 3 && R2(d, 1) <= Move,
            0x10 or 0x11 => d.Length >= 4 && (R2(d, 2) < 5 || R2(d, 2) is >= 12 and < 12 + 369),       // phrase du jeu
            0x34 => d.Length >= 2 && d[1] <= 33,
            <= 0x38 => true, _ => false,
        };
    }
    static bool Start(ReadOnlySpan<byte> d) => d.Length == DuoMailbox.StartSize && R2(d, 0) is > 0 and < Trainers && R2(d, 2) is > 0 and < Trainers && d[4] <= 1 && d[5] <= 1 && d[4] != d[5]
        && d[6] <= 8 && d[7] <= 9 && d[8] < 42 && (R4(d, 16) == 0 || R4(d, 16) is >= 0x08000000 and < 0x09000000 - 64) && Team(d.Slice(52, 3 * Mon), 0) && Team(d.Slice(352, 6 * Mon), 0) && !Empty(d.Slice(352 + 3 * Mon, Mon))
        && d.Slice(952, 256).Contains((byte)0xFF) && d.Slice(1208, 256).Contains((byte)0xFF);

    /// <summary>Place vide : ni identité, ni espèce, ni niveau (le jeu y laisse parfois un reste sans effet).</summary>
    static bool Empty(ReadOnlySpan<byte> m) => R4(m, 0) == 0 && R4(m, 4) == 0 && m[0x13] == 0 && m[0x54] == 0;
    static bool Team(ReadOnlySpan<byte> mons, int needed)
    {
        for (int i = 0; i < mons.Length / Mon; i++) { var m = mons.Slice(i * Mon, Mon); if (Empty(m)) { if (i <= needed) return false; } else if (!Whole(m)) return false; }
        return true;
    }
    /// <summary>Un Pokémon entier : somme juste, et rien qui sorte des tables du jeu.</summary>
    static bool Whole(ReadOnlySpan<byte> m)
    {
        Span<byte> s = stackalloc byte[48]; if (!MonCodec.TryDecodeGen3(m, s, out var plain) || plain) return false;
        for (int i = 0; i < 4; i++) if (R2(s, 12 + i * 2) > Move) return false;
        return R2(s, 0) is > 0 and <= Species && R2(s, 2) <= Item && R2(s, 12) != 0 && (m[0x13] & 1) == 0 && m[0x54] is > 0 and <= 100 && R2(m, 0x58) is > 0 and <= 999 && R2(m, 0x56) <= R2(m, 0x58);
    }
    /// <summary>Un combattant dont les huit crans de statistiques restent entre 0 et 12, les bornes du jeu.</summary>
    static bool Staged(ReadOnlySpan<byte> m) => Fighter(m) && m.Slice(0x18, 8).IndexOfAnyExceptInRange((byte)0, (byte)12) < 0;
    static bool Fighter(ReadOnlySpan<byte> m) { for (int i = 0; i < 4; i++) if (R2(m, 12 + i * 2) > Move) return false; return R2(m, 0) <= Species && R2(m, 0x28) <= 999 && R2(m, 0x2C) <= 999 && m[0x2A] <= 100; }
}
