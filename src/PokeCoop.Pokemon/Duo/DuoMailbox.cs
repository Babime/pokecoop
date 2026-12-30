using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon.Duo;

public enum DuoRole : byte { None, Lead, Guest }
public enum DuoType : byte { Order = 1, Exp, End, Choice, ExpDone, Ask, Accept, Refuse, Start, Cancel, Fight, Item }
[Flags] public enum DuoAllow : byte { None = 0, Trainers = 1, Leaders = 2, PartnerNear = 8 }

/// <summary>Boîte aux lettres du programme ajouté au jeu. Mêmes positions que la structure « Duo » de tools/duo-gba/duo.c.</summary>
public static class DuoMailbox
{
    public const uint At = 0x0203D000; const uint Magic = 0x314F5544; const int Ring = 4096;
    const uint Backup = At + 60, Tx = At + 2512, Rx = At + 6616; public const int HeadSize = 12, StartSize = 1464, AcceptSize = 328, MonSize = 100;

    public static bool Present(IGameMemory m) => m.U32(At) == Magic;
    public static DuoPhase State(IGameMemory m) => (DuoPhase)m.U8(At + 4);
    public static DuoRole Role(IGameMemory m) => (DuoRole)m.U8(At + 5);
    /// <summary>Numéro du combat en cours ou du dernier.</summary>
    public static byte Battle(IGameMemory m) => m.U8(At + 14);
    /// <summary>Le jeu est sur la carte, libre, avec au moins un Pokémon en état de se battre.</summary>
    public static bool Ready(IGameMemory m) => m.U8(At + 6) != 0;
    /// <summary>L'équipe en mémoire est celle du duo, pas celle du joueur.</summary>
    public static bool Mixed(IGameMemory m) => Present(m) && m.U8(At + 7) != 0;

    /// <param name="life">Images pendant lesquelles le jeu croit encore à la liaison.</param>
    public static void Allow(IGameMemory m, DuoAllow what, byte life, ushort wait) { m.W8(At + 8, life); m.W8(At + 9, (byte)what); m.W16(At + 10, wait); }

    /// <summary>Équipe réelle du joueur pendant un combat à deux : sa copie de départ, avec l'état actuel des Pokémon engagés.</summary>
    public static byte[]? OwnParty(IGameMemory m, uint party, out int count)
    {
        count = m.U8(At + 19); if (m.Bytes(Backup, 6 * MonSize) is not { } b) return null;
        if (m.U8(At + 7) != 1) return b;
        int own = m.U8(At + 12); if (own is not (0 or 3) || m.Bytes(party + (uint)(own * MonSize), 3 * MonSize) is not { } live) return b;
        for (int i = 0; i < 3; i++) { int s = m.U8(At + 16 + (uint)i); if (s < 6 && live.AsSpan(i * MonSize, 4).SequenceEqual(b.AsSpan(s * MonSize, 4))) live.AsSpan(i * MonSize, MonSize).CopyTo(b.AsSpan(s * MonSize)); }
        return b;
    }

    /// <summary>Messages entiers écrits par le jeu depuis la dernière fois.</summary>
    public static List<byte[]> Take(IGameMemory m) => Take(m, Tx, Ring, HeadSize, 4);
    /// <param name="sizeAt">Où l'en-tête donne la taille de la suite.</param>
    internal static List<byte[]> Take(IGameMemory m, uint ring, int length, int headSize, uint sizeAt)
    {
        uint mask = (uint)length - 1; var list = new List<byte[]>(); uint head = m.U32(ring), tail = m.U32(ring + 4); if (head >= length || tail >= length || head == tail) return list;
        if (m.Bytes(ring + 8, length) is not { } d) return list;
        while (tail != head)
        {
            uint used = head - tail & mask; if (used < headSize) break;
            int size = d[tail + sizeAt & mask] | d[tail + sizeAt + 1 & mask] << 8, n = headSize + size; if (n > used) break;
            var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = d[tail + (uint)i & mask];
            list.Add(b); tail = tail + (uint)n & mask;
        }
        m.W32(ring + 4, tail); return list;
    }

    /// <summary>Remet un message au jeu ; faux s'il n'y a pas encore la place.</summary>
    public static bool Give(IGameMemory m, ReadOnlySpan<byte> b) => Give(m, b, Rx, Ring);
    internal static bool Give(IGameMemory m, ReadOnlySpan<byte> b, uint ring, int length)
    {
        uint mask = (uint)length - 1, head = m.U32(ring), tail = m.U32(ring + 4); if (head >= length || tail >= length || (tail - head - 1 & mask) < b.Length) return false;
        int first = Math.Min(b.Length, length - (int)head); m.Write(ring + 8 + head, b[..first]); if (first < b.Length) m.Write(ring + 8, b[first..]);
        m.W32(ring, head + (uint)b.Length & mask); return true;
    }
}

static class DuoMemory
{
    public static void W32(this IGameMemory m, uint a, uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); m.Write(a, b); }
}
