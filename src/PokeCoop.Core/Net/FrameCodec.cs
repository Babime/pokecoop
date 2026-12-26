using System.IO.Compression;
namespace PokeCoop.Core.Net;

/// <summary>Images en direct pour "Regarder" : 15 bits par pixel, différence avec l'image précédente, compression rapide.</summary>
public sealed class FrameEncoder
{
    ushort[] _prev = []; int _w, _h, _count;
    public byte[]? Encode(ReadOnlySpan<int> bgra, int w, int h, bool force = false)
    {
        int n = w * h; bool key = force || _w != w || _h != h || _count++ % 100 == 0;
        if (_w != w || _h != h) { _prev = new ushort[n]; _w = w; _h = h; }
        var lo = new byte[n * 2]; bool changed = key;
        for (int i = 0; i < n; i++)
        {
            int c = bgra[i]; ushort v = (ushort)((c >> 9 & 0x7C00) | (c >> 6 & 0x3E0) | (c >> 3 & 0x1F));
            int d = key ? v : v ^ _prev[i]; changed |= d != 0; _prev[i] = v; lo[i] = (byte)d; lo[n + i] = (byte)(d >> 8);
        }
        if (!changed) return null;
        using var ms = new MemoryStream(); ms.WriteByte(key ? (byte)1 : (byte)0); ms.Write(BitConverter.GetBytes((ushort)w)); ms.Write(BitConverter.GetBytes((ushort)h));
        using (var z = new DeflateStream(ms, CompressionLevel.Fastest, true)) z.Write(lo);
        return ms.ToArray();
    }
}
public sealed class FrameDecoder
{
    ushort[] _prev = []; bool _ok;
    public int Width { get; private set; } public int Height { get; private set; }
    public int[] Pixels { get; private set; } = [];
    public bool Decode(byte[] d)
    {
        if (d.Length < 6) return false; int w = BitConverter.ToUInt16(d, 1), h = BitConverter.ToUInt16(d, 3), n = w * h;
        if (w is 0 or > 1024 || h is 0 or > 1024) return false; bool key = d[0] == 1;
        if (w != Width || h != Height) { if (!key) return false; Width = w; Height = h; _prev = new ushort[n]; Pixels = new int[n]; }
        if (key) _ok = true; if (!_ok) return false;
        var b = new byte[n * 2];
        try { using var z = new DeflateStream(new MemoryStream(d, 5, d.Length - 5), CompressionMode.Decompress); z.ReadExactly(b); } catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { _ok = false; return false; }
        for (int i = 0; i < n; i++)
        {
            int v = b[i] | b[n + i] << 8; if (!key) v ^= _prev[i]; _prev[i] = (ushort)v;
            int r = v >> 10 & 31, g = v >> 5 & 31, bl = v & 31; Pixels[i] = unchecked((int)0xFF000000) | (r << 3 | r >> 2) << 16 | (g << 3 | g >> 2) << 8 | (bl << 3 | bl >> 2);
        }
        return true;
    }
}
