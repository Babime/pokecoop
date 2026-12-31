using System.Buffers.Binary;
using System.IO;
using System.Text;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.App.Services;

/// <summary>
/// Dessins lus dans la ROM du joueur, pour l'affiche de son jeu : un grand Pokémon, ou l'icône d'une cartouche DS.
/// PokeCoop n'en contient aucun. Lecture seule ; tout ce qui n'a pas la forme attendue donne null, jamais une exception.
/// </summary>
public static class RomSprites
{
    const int MaxArchive = 1 << 26;

    /// <summary>Le Pokémon demandé, vu de face, ou null si cette ROM ne le donne pas.</summary>
    /// <param name="dex">Numéro national.</param>
    public static SpriteImage? Front(string path, string code, int dex, bool shiny)
    {
        try
        {
            using var f = Open(path); if (f == null) return null;
            return code.Length != 4 ? null : code[..3] switch
            {
                "BPE" or "BPR" or "BPG" => Gba(f, dex, shiny) ?? Expansion(f, dex, shiny),
                "CPU" => Gen4(f, "poketool/pokegra/pl_pokegra.narc", dex, shiny), "IPK" or "IPG" => Gen4(f, "a/0/0/4", dex, shiny),
                "IRB" or "IRA" or "IRE" or "IRD" => Gen5(f, dex, shiny),
                _ => null,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException) { return null; }
    }

    /// <summary>L'icône de 32 × 32 que la DS montre dans son menu.</summary>
    public static SpriteImage? DsIcon(string path)
    {
        try
        {
            using var f = Open(path); if (f == null) return null; var banner = U32(At(f, 0x68, 4), 0); if (banner == 0) return null;
            var b = At(f, banner, 0x240); if (b.Length < 0x240) return null; return Tiles(b.AsSpan(0x20, 0x200), b.AsSpan(0x220, 32), 4, 4);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    static FileStream? Open(string path) => File.Exists(path) ? new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete) : null;
    static byte[] At(FileStream f, long o, int n) { if (o < 0 || n < 0 || o + n > f.Length) return []; var b = new byte[n]; f.Position = o; f.ReadExactly(b); return b; }
    static ushort U16(ReadOnlySpan<byte> b, int o) => o + 2 <= b.Length ? BinaryPrimitives.ReadUInt16LittleEndian(b[o..]) : (ushort)0;
    static uint U32(ReadOnlySpan<byte> b, int o) => o + 4 <= b.Length ? BinaryPrimitives.ReadUInt32LittleEndian(b[o..]) : 0;
    static int Color(int c) { static int E(int v) => v * 255 / 31; return unchecked((int)0xFF000000) | E(c & 31) << 16 | E(c >> 5 & 31) << 8 | E(c >> 10 & 31); }
    static int[] Palette(ReadOnlySpan<byte> p) { var r = new int[16]; for (int i = 1; i < 16; i++) r[i] = Color(U16(p, i * 2)); return r; }
    static SpriteImage Tiles(ReadOnlySpan<byte> t, ReadOnlySpan<byte> pal, int w, int h)
    {
        var c = Palette(pal); var px = new int[w * h * 64];
        for (int y = 0; y < h * 8; y++) for (int x = 0; x < w * 8; x++) px[y * w * 8 + x] = c[t[(y / 8 * w + x / 8) * 32 + y % 8 * 4 + x % 8 / 2] >> (x & 1) * 4 & 15];
        return new(w * 8, h * 8, px);
    }

    /// <summary>Compression LZ77 (0x10) et LZ11 (0x11) des consoles Nintendo.</summary>
    internal static byte[]? Unpack(ReadOnlySpan<byte> s, int max)
    {
        if (s.Length < 4 || s[0] is not (0x10 or 0x11)) return null; bool eleven = s[0] == 0x11; int size = s[1] | s[2] << 8 | s[3] << 16; if (size == 0 || size > max) return null;
        var d = new byte[size]; int i = 4, o = 0;
        while (o < size)
        {
            if (i >= s.Length) return null; int flags = s[i++];
            for (int k = 0; k < 8 && o < size; k++, flags <<= 1)
            {
                if ((flags & 0x80) == 0) { if (i >= s.Length) return null; d[o++] = s[i++]; continue; }
                if (i + 1 >= s.Length) return null; int len, back, a = s[i++];
                if (!eleven) { len = (a >> 4) + 3; back = (a & 15) << 8 | s[i++]; }
                else if (a >> 4 == 0) { if (i + 1 >= s.Length) return null; int b = s[i++]; len = ((a & 15) << 4 | b >> 4) + 0x11; back = (b & 15) << 8 | s[i++]; }
                else if (a >> 4 == 1) { if (i + 2 >= s.Length) return null; int b = s[i++], c = s[i++]; len = ((a & 15) << 12 | b << 4 | c >> 4) + 0x111; back = (c & 15) << 8 | s[i++]; }
                else { len = (a >> 4) + 1; back = (a & 15) << 8 | s[i++]; }
                if (++back > o) return null; for (; len > 0 && o < size; len--, o++) d[o] = d[o - back];
            }
        }
        return d;
    }

    // ---- GBA : tables annoncées dans l'en-tête d'Émeraude, Rouge Feu et Vert Feuille -------------
    static SpriteImage? Gba(FileStream f, int dex, bool shiny)
    {
        int species = dex switch { <= 251 => dex, 382 => 404, 383 => 405, 384 => 406, _ => 0 }; if (species == 0) return null;   // l'ordre interne diffère après la 2e génération
        long G(uint a) => a is >= 0x08000000 and < 0x0A000000 ? a - 0x08000000L : -1;
        byte[]? Item(int head, int max) { var t = G(U32(At(f, head, 4), 0)); if (t < 0) return null; var p = G(U32(At(f, t + species * 8, 4), 0)); return p < 0 ? null : Unpack(At(f, p, (int)Math.Min(0x3000, f.Length - p)), max); }
        return Item(0x128, 0x4000) is { Length: >= 0x800 } t && Item(shiny ? 0x134 : 0x130, 0x100) is { Length: >= 32 } p ? Tiles(t, p, 8, 8) : null;
    }

    /// <summary>
    /// Hacks bâtis sur « pokeemerald-expansion » : l'en-tête pointe vers des fiches d'espèces, dans l'ordre national, qui pointent vers leurs images.
    /// La taille d'une fiche change selon la version : elle se retrouve en cherchant à quel pas les images se répètent.
    /// </summary>
    static SpriteImage? Expansion(FileStream f, int dex, bool shiny)
    {
        if (!At(f, 0x1FC, 6).AsSpan().SequenceEqual("RHHEXP"u8) || dex is < 1 or > 1000) return null;
        long table = U32(At(f, 0x1BC, 4), 0) - 0x08000000L; const int most = 0x200, tries = 6; var head = At(f, table, most * (tries + 2)); if (head.Length == 0) return null;
        long Packed(uint a, int size) { if (a is < 0x08000000 or >= 0x0A000000) return -1; var h = At(f, a - 0x08000000L, 4); return h.Length == 4 && h[0] == 0x10 && (U32(h, 0) >> 8) == size ? a - 0x08000000L : -1; }
        for (int step = 0x60; step <= most; step += 4) for (int o = 0; o < step; o += 4)
        {
            if (Packed(U32(head, step + o), 0x1000) < 0 || Enumerable.Range(2, tries - 2).Any(k => Packed(U32(head, step * k + o), 0x1000) < 0)) continue;
            var card = At(f, table + (long)step * dex, step); if (Packed(U32(card, o), 0x1000) is var pic && pic < 0) return null;
            var pals = Enumerable.Range(0, step / 4).Select(i => Packed(U32(card, i * 4), 32)).Where(a => a >= 0).Take(2).ToArray(); if (pals.Length < 2) return null;
            return Unpack(At(f, pic, (int)Math.Min(0x3000, f.Length - pic)), 0x1000) is { } t && Unpack(At(f, pals[shiny ? 1 : 0], 64), 32) is { } p ? Tiles(t, p, 8, 8) : null;
        }
        return null;
    }

    // ---- DS --------------------------------------------------------------------------------------
    /// <summary>Place d'un fichier de la cartouche, par chemin.</summary>
    static (long Start, long End)? Nds(FileStream f, string path)
    {
        var h = At(f, 0x40, 16); long fnt = U32(h, 0), fat = U32(h, 8); int size = (int)U32(h, 4); if (size is <= 0 or > 1 << 22) return null; var names = At(f, fnt, size); int dir = 0;
        var parts = path.Split('/');
        for (int k = 0; k < parts.Length; k++)
        {
            int e = dir * 8, o = (int)U32(names, e), id = U16(names, e + 4); bool found = false;
            while (o > 0 && o < names.Length && names[o] != 0)
            {
                int len = names[o] & 0x7F; bool sub = (names[o] & 0x80) != 0; if (o + 1 + len + 2 > names.Length) return null; var name = Encoding.ASCII.GetString(names, o + 1, len); o += 1 + len;
                if (sub) { int next = U16(names, o) & 0xFFF; o += 2; if (k < parts.Length - 1 && name == parts[k]) { dir = next; found = true; break; } }
                else { if (k == parts.Length - 1 && name == parts[k]) { var p = At(f, fat + id * 8L, 8); long s = U32(p, 0), t = U32(p, 4); return t > s && t <= f.Length ? (s, t) : null; } id++; }
            }
            if (!found) return null;
        }
        return null;
    }
    /// <summary>Quelques fichiers d'une archive NARC, sans charger toute l'archive.</summary>
    static Func<int, byte[]>? Narc(FileStream f, string path)
    {
        if (Nds(f, path) is not { } at) return null; var h = At(f, at.Start, 0x1C); if (h.Length < 0x1C || h[0] != 'N' || h[1] != 'A') return null;
        int count = U16(h, 0x18); long fat = at.Start + 0x1C, fnt = at.Start + 0x10 + U32(h, 0x14), img = fnt + U32(At(f, fnt + 4, 4), 0) + 8;
        return i => { if (i < 0 || i >= count) return []; var p = At(f, fat + i * 8L, 8); long s = U32(p, 0), e = U32(p, 4); return e > s && e - s < MaxArchive && img + e <= at.End ? At(f, img + s, (int)(e - s)) : []; };
    }
    /// <summary>Couleurs d'un fichier NCLR.</summary>
    static byte[]? Colors(byte[] n) => n.Length >= 0x28 + 32 && n[0] == 'R' && n[1] == 'L' ? n[0x28..(0x28 + 32)] : null;

    static SpriteImage? Gen4(FileStream f, string path, int dex, bool shiny)
    {
        if (Narc(f, path) is not { } file) return null; var pic = file(dex * 6 + 3); if (pic.Length < 0x30 + 6400) pic = file(dex * 6 + 2);   // mâle, sinon femelle
        if (pic.Length < 0x30 + 6400 || Colors(file(dex * 6 + (shiny ? 5 : 4))) is not { } pal) return null;
        // L'image est brouillée par une suite connue, qui part de sa première valeur.
        var d = pic.AsSpan(0x30, 6400).ToArray(); uint seed = U16(d, 0); for (int i = 0; i < 3200; i++) { BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(i * 2), (ushort)(U16(d, i * 2) ^ seed)); seed = seed * 0x41C64E6D + 0x6073; }
        var c = Palette(pal); var px = new int[80 * 80]; for (int y = 0; y < 80; y++) for (int x = 0; x < 80; x++) px[y * 80 + x] = c[d[y * 80 + x / 2] >> (x & 1) * 4 & 15]; // 160 × 80 : deux poses, on garde la première
        return new(80, 80, px);
    }
    static SpriteImage? Gen5(FileStream f, int dex, bool shiny)
    {
        if (Narc(f, "a/0/0/4") is not { } file || Unpack(file(dex * 20), 1 << 16) is not { } pic || Colors(file(dex * 20 + (shiny ? 19 : 18))) is not { } pal || pic.Length < 0x30 + 96 * 96 / 2) return null;
        // 96 × 96 en quatre blocs : 64 × 64, 32 × 64, 64 × 32, 32 × 32.
        var c = Palette(pal); var px = new int[96 * 96]; int at = 0x30;
        foreach (var (bx, by, bw, bh) in new[] { (0, 0, 8, 8), (8, 0, 4, 8), (0, 8, 8, 4), (8, 8, 4, 4) })
            for (int t = 0; t < bw * bh; t++, at += 32) for (int k = 0; k < 64; k++) px[(by * 8 + t / bw * 8 + k / 8) * 96 + bx * 8 + t % bw * 8 + k % 8] = c[pic[at + k / 2] >> (k & 1) * 4 & 15];
        return new(96, 96, px);
    }
}
