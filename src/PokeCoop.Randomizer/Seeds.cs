using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace PokeCoop.Randomizer;

public static class Seeds
{
    // java.util.Random n'utilise que 48 bits de graine.
    private const long Mask = (1L << 48) - 1;

    public static long New()
    {
        Span<byte> b = stackalloc byte[8];
        RandomNumberGenerator.Fill(b);
        return BinaryPrimitives.ReadInt64LittleEndian(b) & Mask;
    }

    /// <summary>Graine propre à un joueur, identique d'une machine à l'autre.</summary>
    public static long ForPlayer(long roomSeed, string playerId)
    {
        ArgumentNullException.ThrowIfNull(playerId);
        var id = Encoding.UTF8.GetBytes(playerId);
        var data = new byte[8 + id.Length];
        BinaryPrimitives.WriteInt64LittleEndian(data, roomSeed);
        id.CopyTo(data, 8);
        return BinaryPrimitives.ReadInt64LittleEndian(SHA256.HashData(data)) & Mask;
    }
}
