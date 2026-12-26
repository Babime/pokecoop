using System.Buffers.Binary;
namespace PokeCoop.Core.Emulation;

/// <summary>Accès à la mémoire de la console, par adresses vues du jeu. À appeler depuis le fil d'émulation.</summary>
public interface IGameMemory
{
    bool Read(uint address, Span<byte> destination);
    bool Write(uint address, ReadOnlySpan<byte> source);
    /// <summary>Zones de mémoire vive lisibles en bloc (pour les recherches par signature).</summary>
    IReadOnlyList<MemoryRegion> Regions { get; }
}

public readonly record struct MemoryRegion(string Name, uint Start, int Length);

public static class GameMemoryExtensions
{
    public static byte U8(this IGameMemory m, uint a) { Span<byte> b = stackalloc byte[1]; return m.Read(a, b) ? b[0] : (byte)0; }
    public static ushort U16(this IGameMemory m, uint a) { Span<byte> b = stackalloc byte[2]; return m.Read(a, b) ? BinaryPrimitives.ReadUInt16LittleEndian(b) : (ushort)0; }
    public static short S16(this IGameMemory m, uint a) => (short)m.U16(a);
    public static uint U32(this IGameMemory m, uint a) { Span<byte> b = stackalloc byte[4]; return m.Read(a, b) ? BinaryPrimitives.ReadUInt32LittleEndian(b) : 0; }
    public static byte[]? Bytes(this IGameMemory m, uint a, int n) { var b = new byte[n]; return m.Read(a, b) ? b : null; }
    public static bool W8(this IGameMemory m, uint a, byte v) => m.Write(a, [v]);
    public static bool W16(this IGameMemory m, uint a, ushort v) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, v); return m.Write(a, b); }
}
