using System.Buffers.Binary;
using System.IO.Compression;
namespace PokeCoop.Core.Emulation;

/// <summary>Écriture PNG minimale (captures d'écran), sans dépendance.</summary>
public static class Png
{
    public static byte[] Encode(ReadOnlySpan<int> bgra, int w, int h)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, w); BinaryPrimitives.WriteInt32BigEndian(ihdr[4..], h);
        ihdr[8] = 8; ihdr[9] = 6; ihdr[10] = ihdr[11] = ihdr[12] = 0;
        Chunk(ms, "IHDR"u8, ihdr);
        using var z = new MemoryStream();
        using (var d = new ZLibStream(z, CompressionLevel.Fastest, true))
        {
            var row = new byte[1 + w * 4];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int c = bgra[y * w + x]; int o = 1 + x * 4;
                    row[o] = (byte)(c >> 16); row[o + 1] = (byte)(c >> 8); row[o + 2] = (byte)c; row[o + 3] = (byte)((uint)c >> 24);
                }
                d.Write(row);
            }
        }
        Chunk(ms, "IDAT"u8, z.ToArray()); Chunk(ms, "IEND"u8, default);
        return ms.ToArray();
    }
    static void Chunk(Stream s, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> n = stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(n, data.Length); s.Write(n);
        var body = new byte[4 + data.Length]; type.CopyTo(body); data.CopyTo(body.AsSpan(4)); s.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(n, Crc32.Of(body)); s.Write(n);
    }
}

public static class Crc32
{
    static readonly uint[] Table = Enumerable.Range(0, 256).Select(i => { uint c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; return c; }).ToArray();
    public static uint Of(ReadOnlySpan<byte> d) { uint c = 0xFFFFFFFF; foreach (var b in d) c = Table[(c ^ b) & 0xFF] ^ (c >> 8); return ~c; }
}
