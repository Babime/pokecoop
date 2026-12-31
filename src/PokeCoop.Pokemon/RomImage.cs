using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Text;
namespace PokeCoop.Pokemon;

/// <summary>ROM du joueur, lue sans la charger en mémoire. Lecture seule ; toute lecture hors limites renvoie zéro ou un bloc vide.</summary>
sealed unsafe class RomImage : IDisposable
{
    readonly MemoryMappedFile? _file; readonly MemoryMappedViewAccessor? _view; byte* _p; public long Length { get; }
    public RomImage(string path)
    {
        if (!File.Exists(path)) return;
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Length = fs.Length; if (Length == 0) { fs.Dispose(); return; }
        _file = MemoryMappedFile.CreateFromFile(fs, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false);
        _view = _file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read); _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _p);
    }
    public ReadOnlySpan<byte> At(long offset, int n) => _p == null || offset < 0 || n < 0 || offset + n > Length ? default : new(_p + offset, n);
    public ushort U16(long o) => At(o, 2) is { IsEmpty: false } s ? BinaryPrimitives.ReadUInt16LittleEndian(s) : (ushort)0;
    public uint U32(long o) => At(o, 4) is { IsEmpty: false } s ? BinaryPrimitives.ReadUInt32LittleEndian(s) : 0;

    // Adresses GBA (0x08000000 et suivantes)
    public bool IsGba(uint a, int n = 1) => a >= 0x08000000 && a - 0x08000000L + n <= Length;
    public ReadOnlySpan<byte> Gba(uint a, int n) => a < 0x08000000 ? default : At(a - 0x08000000L, n);
    public uint Gba32(uint a) => a < 0x08000000 ? 0 : U32(a - 0x08000000L);

    /// <summary>Contenu d'un fichier de cartouche DS, par chemin (ex. "a/0/1/2").</summary>
    public byte[]? NdsFile(string path, int max = 1 << 24)
    {
        long fnt = U32(0x40), fat = U32(0x48); int dir = 0xF000;
        var parts = path.Split('/');
        for (int k = 0; k < parts.Length; k++)
        {
            long e = fnt + (dir & 0xFFF) * 8L, o = fnt + U32(e); int id = U16(e + 4); bool found = false;
            for (int guard = 0; guard < 4096; guard++)
            {
                var h = At(o, 1); if (h.IsEmpty || h[0] == 0) break; int len = h[0] & 0x7F; var name = Encoding.ASCII.GetString(At(o + 1, len)); o += 1 + len;
                if ((h[0] & 0x80) != 0) { int sub = U16(o); o += 2; if (name == parts[k] && k < parts.Length - 1) { dir = sub; found = true; break; } }
                else { if (name == parts[k] && k == parts.Length - 1) { long s = U32(fat + id * 8L), t = U32(fat + id * 8L + 4); return t > s && t - s < max ? At(s, (int)(t - s)).ToArray() : null; } id++; }
            }
            if (!found) return null;
        }
        return null;
    }

    /// <summary>Découpe une archive NARC.</summary>
    public static List<ArraySegment<byte>> Narc(byte[] n)
    {
        var r = new List<ArraySegment<byte>>(); if (n.Length < 0x20 || n[0] != 'N' || n[1] != 'A') return r;
        int cnt = BitConverter.ToInt32(n, 0x18), fat = 0x1C, fnt = 0x10 + BitConverter.ToInt32(n, 0x14), img = fnt + BitConverter.ToInt32(n, fnt + 4) + 8;
        for (int i = 0; i < cnt && fat + i * 8 + 8 <= n.Length; i++)
        {
            int s = BitConverter.ToInt32(n, fat + i * 8), e = BitConverter.ToInt32(n, fat + i * 8 + 4);
            r.Add(s >= 0 && e >= s && img + e <= n.Length ? new(n, img + s, e - s) : default);
        }
        return r;
    }
    public void Dispose() { if (_p != null) { _view!.SafeMemoryMappedViewHandle.ReleasePointer(); _p = null; } _view?.Dispose(); _file?.Dispose(); }
}
