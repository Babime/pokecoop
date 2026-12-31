using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon.Duo;

/// <summary>
/// Pokémon Noir 2 et Noir à deux. Le programme est posé en mémoire dès qu'il y a un partenaire (<see cref="Place"/>) ;
/// rien de ce qui vient de l'ami n'entre dans la mémoire du jeu sans passer par <see cref="Check"/>.
/// </summary>
public sealed class DuoGen5(string id, DuoRam.Edition game) : IDuoGame
{
    const int Head = DuoRam.HeadSize, Mon = MonCodec.Gen5Size, Party = 8 + 6 * Mon + 4, MaxOrder = 3000; const int Species = 649, Move = 559;
    /// <summary>Ce que transporte la liaison du combat : numéros du jeu, à partir de 0.</summary>
    enum Net : byte { Hello, Seed, Team, Ready, FoeTeam, Card, Foe, Order, Choice }
    public string Id => id;

    public bool Present(IGameMemory m) => DuoRam.Present(m);
    public bool Place(IGameMemory m) => !DuoRam.Placed(m) && DuoRam.Install(m);
    public DuoPhase Phase(IGameMemory m) => DuoRam.State(m);
    public bool Ready(IGameMemory m) => DuoRam.Ready(m);
    public void Allow(IGameMemory m, bool trainers, bool leaders, bool near, byte life, ushort wait) =>
        DuoRam.Allow(m, (trainers ? DuoAllow.Trainers : 0) | (leaders ? DuoAllow.Leaders : 0) | (near ? DuoAllow.PartnerNear : 0), life, wait);
    public List<byte[]> Take(IGameMemory m) => DuoRam.Take(m);
    public bool Give(IGameMemory m, byte[] message) => DuoRam.Give(m, message);
    public byte[] Refusal(byte[] ask) { var b = new byte[Head]; b[0] = (byte)Duo5Type.Refuse; b[1] = ask[1]; return b; }

    public DuoCheck Check(IGameMemory m, byte[] b)
    {
        if (!WellFormed(b, game)) return DuoCheck.Bad;
        var type = (Duo5Type)b[0]; if (type == Duo5Type.Ask) return DuoCheck.Ask; if (type == Duo5Type.Cancel) return DuoCheck.Cancel;
        if (b[1] != DuoRam.Battle(m)) return DuoCheck.Ignore;                                          // reste d'un combat précédent
        var phase = DuoRam.State(m); var role = DuoRam.Role(m); bool open = phase is DuoPhase.Joining or DuoPhase.Battle || phase == DuoPhase.Asking && type == Duo5Type.Sync;
        return type switch
        {
            Duo5Type.Accept or Duo5Type.Refuse => phase == DuoPhase.Asking,
            Duo5Type.Net => open && (Net)b[4] switch { Net.Seed or Net.FoeTeam or Net.Foe or Net.Order => role == DuoRole.Guest, Net.Choice => role == DuoRole.Lead, _ => true },
            Duo5Type.Result => role == DuoRole.Guest && phase is DuoPhase.Battle or DuoPhase.Ending,
            _ => open,
        } ? DuoCheck.Good : DuoCheck.Ignore;
    }

    static ushort R2(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    static uint R4(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);

    /// <summary>Taille exacte et valeurs dans les limites du jeu, quel que soit le moment.</summary>
    public static bool WellFormed(ReadOnlySpan<byte> b, DuoRam.Edition game)
    {
        if (b.Length < Head || R2(b, 2) != b.Length - Head || R2(b, 6) != 0) return false; var d = b[Head..]; var type = (Duo5Type)b[0];
        if (type == Duo5Type.Sync) return d.Length == 0 && b[4] < 16;
        if (type == Duo5Type.Result) return d.Length == 0 && b[4] < 6;                                // le meneur annonce l’issue du combat
        if (type != Duo5Type.Net) return b[4] == 0 && type switch
        {
            Duo5Type.Ask => d.Length == 12 && R2(d, 0) is > 0 and var a && a <= game.Trainers && R2(d, 2) <= game.Trainers && d[4] <= 1 && d[5] <= 2 && R2(d, 10) == 0,
            Duo5Type.Accept or Duo5Type.Refuse or Duo5Type.Cancel => d.Length == 0, _ => false,
        };
        return (Net)b[4] switch
        {
            Net.Hello => d.Length == 4 && R2(d, 0) == 100 && R2(d, 2) is 0 or 2,
            Net.Seed or Net.Card => d.Length == 32,
            Net.Team => Team(d, 3, game),
            Net.Ready => d.Length == 4,
            Net.FoeTeam => d.Length == 4 + Party && d[0] is 1 or 3 && R4(d, 0) >> 8 == Party && Team(d[4..], 6, game),    // place et taille servent d'adresse au jeu
            Net.Foe => d.Length == 108 && R4(d, 0) <= game.Trainers && R4(d, 4) < 256,
            Net.Order => d.Length is >= 4 and <= MaxOrder && R2(d, 0) < 64 && R2(d, 2) == d.Length - 4,
            Net.Choice => d.Length is >= 4 and <= 64 && d.Length % 4 == 0,
            _ => false,
        };
    }

    static bool Team(ReadOnlySpan<byte> d, int most, DuoRam.Edition game)
    {
        if (d.Length != Party || R4(d, 0) != 6 || R4(d, 4) is 0 || R4(d, 4) > most) return false;
        for (int i = 0; i < R4(d, 4); i++) if (!Whole(d.Slice(8 + i * Mon, Mon), game)) return false;
        return true;
    }
    /// <summary>Un Pokémon entier : somme juste, et rien qui sorte des tables du jeu.</summary>
    static bool Whole(ReadOnlySpan<byte> raw, DuoRam.Edition game)
    {
        Span<byte> m = stackalloc byte[Mon]; raw.CopyTo(m); if (!MonCodec.TryDecodeDs(m)) return false;
        for (int i = 0; i < 4; i++) if (R2(m, 0x28 + i * 2) > Move) return false;
        return R2(m, 8) is > 0 and <= Species && R2(m, 0x0A) <= game.Items && R2(m, 0x28) != 0 && (R4(m, 0x38) >> 30 & 1) == 0 && m[0x40] >> 3 < 28 && m[0x8C] is > 0 and <= 100 && R2(m, 0x90) is > 0 and <= 999 && R2(m, 0x8E) <= R2(m, 0x90);
    }
}
