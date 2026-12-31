using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon.Duo;

public enum Duo5Type : byte { Ask = 1, Accept, Refuse, Cancel, Net, Sync, Result }

/// <summary>
/// Le programme du combat à deux de Noir 2 et de Noir (source : tools/duo-nds) : pose en mémoire pendant que le jeu tourne, et boîte aux lettres.
/// La cartouche n'est jamais modifiée. Mêmes positions que la structure « Duo » de tools/duo-nds/duo.c.
/// </summary>
public static class DuoRam
{
    const uint Header = 0x023FFE0C, Place = 0x023D0000, Room = 0x8000, Keep = Place + 0x1E00, Magic = 0x354F5544; public const uint At = 0x023D2000;
    const uint Tx = At + 100, Rx = Tx + 8 + Ring; const int Ring = 8192; public const int HeadSize = 8;

    /// <summary>Ce qui change d'un jeu à l'autre. Les messages et la boîte aux lettres, eux, sont les mêmes.</summary>
    /// <param name="Trainers">Numéro du dernier dresseur.</param>
    /// <param name="Items">Numéro du dernier objet.</param>
    /// <param name="Expected">Somme des 12 premiers octets de chaque fonction détournée, dans l'ordre de la table : le jeu doit être exactement celui attendu.</param>
    public sealed record Edition(string Code, int Trainers, int Items, uint[] Expected)
    {
        internal byte[] Program = DuoRom.Program(Code.ToLowerInvariant() + ".bin");
        uint P4(uint at) => BinaryPrimitives.ReadUInt32LittleEndian(Program.AsSpan((int)(at - Place)));
        internal uint Count => P4(Place + 8);
        internal (uint Kind, uint At, uint To, uint Back) HookAt(uint i) { uint h = Place + 16 + i * 16; return (P4(h), P4(h + 4), P4(h + 8), P4(h + 12)); }
    }
    /// <summary>Noir 2 anglais (IREO).</summary>
    public static readonly Edition Black2 = new("IREO", 813, 638, [0x2435E2B9, 0x54EBD005, 0x3347D08E, 0xB7C1B66F, 0x61506F0D, 0xDA8C08D9, 0x0E196C41, 0xD7220518, 0xED085FC4, 0xAFD5993A]);
    /// <summary>Noir français (IRBF v0).</summary>
    public static readonly Edition Black = new("IRBF", 615, 632, [0x2435E2B9, 0x4CB1003F, 0x1994B79C, 0x7BECDBD5, 0x611444E5, 0xAB4378E8, 0xDE3481F6, 0xBCF96E1F, 0xED085FC4, 0xC025DFAE]);
    public static readonly IReadOnlyList<Edition> Editions = [Black2, Black];
    /// <summary>Le jeu en mémoire ; null : pas encore chargé, ou pas pris en charge.</summary>
    public static Edition? Of(IGameMemory m) => m.Bytes(Header, 4) is { } code ? Known(System.Text.Encoding.ASCII.GetString(code)) : null;

    internal static uint Sum(ReadOnlySpan<byte> b) { uint s = 2166136261; foreach (var x in b) s = (s ^ x) * 16777619; return s; }

    public static Edition? Known(string code) => Editions.FirstOrDefault(e => e.Code == code);
    /// <summary>Ce programme-ci est en place et le jeu passe par lui.</summary>
    public static bool Placed(IGameMemory m)
    {
        if (m.U32(Place) != Magic || Of(m) is not { } game || m.U32(Keep) != Sum(game.Program)) return false;
        for (uint i = 0; i < game.Count; i++) { var h = game.HookAt(i); var jump = Jump(h.Kind, h.To); if (m.Bytes(h.At, jump.Length) is not { } now || !now.AsSpan().SequenceEqual(jump)) return false; }
        return true;
    }
    /// <summary>Le programme a commencé à tourner.</summary>
    public static bool Present(IGameMemory m) => m.U32(At) == Magic;

    static byte[] Jump(uint kind, uint to)
    {
        if (kind >= 3) { var arm = new byte[8]; BinaryPrimitives.WriteUInt32LittleEndian(arm, 0xE51FF004); BinaryPrimitives.WriteUInt32LittleEndian(arm.AsSpan(4), to | 1); return arm; }  // depuis du code ARM : ldr pc
        var b = new byte[kind == 1 ? 8 : 12]; void W(int at, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at), v);
        if (kind == 1) { W(0, 0x4B00); W(2, 0x4718); } else { W(0, 0xB403); W(2, 0x4801); W(4, 0x9001); W(6, 0xBD01); }   // ldr r3 ; bx r3 — ou push {r0,r1} ; ldr r0 ; str r0,[sp,#4] ; pop {r0,pc}
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(b.Length - 4), to | 1); return b;
    }

    /// <summary>
    /// Pose le programme, ou remplace celui d'une autre version resté dans un état rapide. Faux si le jeu n'est pas encore en mémoire, n'est pas celui attendu,
    /// ou se bat à deux. Après un vrai, le moteur doit oublier le code qu'il a déjà traduit : <see cref="LibretroCore.SaveState"/> puis <see cref="LibretroCore.LoadState"/>.
    /// </summary>
    public static bool Install(IGameMemory m) => Install(m, null);
    /// <param name="expected">Pour les tests : les sommes d'un faux jeu.</param>
    internal static bool Install(IGameMemory m, uint[]? expected)
    {
        if (Of(m) is not { } game || BinaryPrimitives.ReadUInt32LittleEndian(game.Program) != Magic || game.Program.Length > Keep - Place) return false;
        var program = game.Program; uint count = game.Count; expected ??= game.Expected;
        bool again = m.U32(Place) == Magic; if (m.Bytes(Place, (int)Room) is not { } room || !again && room.AsSpan().ContainsAnyExcept((byte)0) || again && Present(m) && State(m) != DuoPhase.Free) return false;
        // Le code détourné est gardé à côté du programme : c'est lui qu'on détourne de nouveau, jamais un détournement.
        var kept = new byte[4 + count * 12]; BinaryPrimitives.WriteUInt32LittleEndian(kept, Sum(program)); var writes = new List<(uint At, byte[] B)>();
        for (uint i = 0; i < count; i++)
        {
            var h = game.HookAt(i); if (m.Bytes(h.At, 12) is not { } old) return false;
            if (Sum(old) != expected[i]) { if (!again || room.AsSpan((int)(Keep - Place) + 4 + (int)i * 12, 12).ToArray() is var o && Sum(o) != expected[i]) return false; old = o; }
            old.CopyTo(kept, 4 + (int)i * 12);
            if (h.Kind == 0) { var slot = new byte[24]; old.CopyTo(slot, 0); Jump(0, h.At + 12).CopyTo(slot, 12); writes.Add((h.Back, slot)); }
            if (h.Kind == 4)
            {
                // Appelée en Thumb : « bx pc » passe en ARM, puis les deux instructions remplacées et la suite de la fonction.
                var slot = new byte[20]; BinaryPrimitives.WriteUInt32LittleEndian(slot, 0x46C04778); old.AsSpan(0, 8).CopyTo(slot.AsSpan(4));
                BinaryPrimitives.WriteUInt32LittleEndian(slot.AsSpan(12), 0xE51FF004); BinaryPrimitives.WriteUInt32LittleEndian(slot.AsSpan(16), h.At + 8); writes.Add((h.Back, slot));
            }
            writes.Add((h.At, Jump(h.Kind, h.To)));
        }
        m.Write(Place, new byte[Room]); m.Write(Place, program); m.Write(Keep, kept); foreach (var (at, b) in writes) m.Write(at, b);
        return true;
    }
    /// <summary>Pour l'outil de test : les sommes à reporter dans <see cref="Edition"/>.</summary>
    public static string Sums(IGameMemory m) => Of(m) is not { } game ? "jeu inconnu" : string.Join(", ", Enumerable.Range(0, (int)game.Count).Select(i => $"0x{Sum(m.Bytes(game.HookAt((uint)i).At, 12)!):X8}"));

    public static DuoPhase State(IGameMemory m) => (DuoPhase)m.U8(At + 4);
    public static DuoRole Role(IGameMemory m) => (DuoRole)m.U8(At + 5);
    public static bool Ready(IGameMemory m) => m.U8(At + 6) != 0;
    public static byte Battle(IGameMemory m) => m.U8(At + 12);
    /// <summary>Fiche de préparation du combat à deux.</summary>
    public static uint Setup(IGameMemory m) => m.U32(At + 88);
    /// <summary>Équipes adverses du combat à deux en cours ; faux s'il n'y en a pas.</summary>
    public static bool Fighting(IGameMemory m, out uint foes, out uint more)
    {
        foes = more = 0; uint setup = m.U32(At + 88); if (!Present(m) || State(m) != DuoPhase.Battle || setup is < 0x02000000 or >= 0x02400000) return false;
        foes = m.U32(setup + 0x28); more = m.U32(setup + 0x30); return true;
    }
    /// <summary>Résultat du dernier combat à deux : 1 gagné, 6 liaison coupée.</summary>
    public static byte Outcome(IGameMemory m) => m.U8(At + 15);
    public static void Allow(IGameMemory m, DuoAllow what, byte life, ushort wait) { m.W8(At + 8, life); m.W8(At + 9, (byte)what); m.W16(At + 10, wait); }
    public static List<byte[]> Take(IGameMemory m) => DuoMailbox.Take(m, Tx, Ring, HeadSize, 2);
    public static bool Give(IGameMemory m, ReadOnlySpan<byte> b) => DuoMailbox.Give(m, b, Rx, Ring);
}
