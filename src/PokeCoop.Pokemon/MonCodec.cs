using System.Buffers.Binary;
using System.Text;
using PKHeX.Core;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon;

/// <summary>Chiffrement et lecture des structures Pokémon des générations 3 à 5.</summary>
static class MonCodec
{
    static ushort R16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    static uint R32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);

    /// <summary>Order[n*4+p] = bloc rangé à la place p pour le mélange n (ordre alphabétique des permutations).</summary>
    static readonly byte[] Order = BuildOrder();
    static byte[] BuildOrder()
    {
        var r = new List<byte>();
        for (byte a = 0; a < 4; a++) for (byte b = 0; b < 4; b++) for (byte c = 0; c < 4; c++) for (byte d = 0; d < 4; d++)
            if (a != b && a != c && a != d && b != c && b != d && c != d) r.AddRange([a, b, c, d]);
        return [.. r];
    }

    // ---- Génération 3 : 100 octets, dont 48 chiffrés en 4 blocs de 12 ------------------------

    public const int Gen3Size = 100;

    /// <summary>Déchiffre les 48 octets protégés dans l'ordre croissance, attaques, EV, divers. Accepte aussi le format CFRU, non chiffré.</summary>
    public static bool TryDecodeGen3(ReadOnlySpan<byte> m, Span<byte> sub, out bool plain)
    {
        plain = false; uint pid = R32(m, 0), key = pid ^ R32(m, 4);
        Span<byte> d = stackalloc byte[48]; ushort sum = 0;
        for (int i = 0; i < 48; i += 4) { uint v = R32(m, 0x20 + i) ^ key; BinaryPrimitives.WriteUInt32LittleEndian(d[i..], v); sum += (ushort)(v + (v >> 16)); }
        ushort chk = R16(m, 0x1C);
        if (sum == chk && R16(m, 0) + R16(m, 2) + chk != 0)
        {
            int n = (int)(pid % 24) * 4;
            for (int p = 0; p < 4; p++) d.Slice(p * 12, 12).CopyTo(sub[(Order[n + p] * 12)..]);
            if (R16(sub, 0) != 0) return true;
        }
        // CFRU : blocs en clair, dans l'ordre, somme de contrôle à zéro.
        if (chk == 0 && R16(m, 0x20) is > 0 and < 2048 && R32(m, 0x24) < 2_000_000 && R16(m, 0x2C) is > 0 and < 1200) { m.Slice(0x20, 48).CopyTo(sub); plain = true; return true; }
        return false;
    }

    public static byte[] EncodeGen3(ReadOnlySpan<byte> plainMon)
    {
        var m = plainMon.ToArray(); uint pid = R32(m, 0), key = pid ^ R32(m, 4); int n = (int)(pid % 24) * 4; ushort sum = 0;
        for (int i = 0; i < 48; i += 2) sum += R16(plainMon, 0x20 + i);
        for (int p = 0; p < 4; p++) plainMon.Slice(0x20 + Order[n + p] * 12, 12).CopyTo(m.AsSpan(0x20 + p * 12));
        for (int i = 0; i < 48; i += 4) BinaryPrimitives.WriteUInt32LittleEndian(m.AsSpan(0x20 + i), R32(m, 0x20 + i) ^ key);
        BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(0x1C), sum); return m;
    }

    public static PartyMon? ReadGen3(ReadOnlySpan<byte> m, Gen3Species species)
    {
        uint pid = R32(m, 0), ot = R32(m, 4); if (pid == 0 && ot == 0) return null;
        int level = m[0x54], hp = R16(m, 0x56), max = R16(m, 0x58);
        if (level is 0 or > 250 || max == 0 || hp > max) return null;
        Span<byte> s = stackalloc byte[48]; if (!TryDecodeGen3(m, s, out _)) return null;
        ushort sp = (ushort)(R16(s, 0) & species.IdMask), item = (ushort)(R16(s, 2) & species.ItemMask);
        if (!species.Exists(sp)) return null;
        var (dex, name, types) = species.Get(sp); uint iv = R32(s, 0x28); byte ratio = GameData.GenderRatio(3, dex);
        bool egg = (iv >> 30 & 1) != 0;
        return new(pid, sp, dex, name, egg ? "Œuf" : Gen3Text.Decode(m.Slice(8, 10)), level, hp, max, GameData.Status(R32(m, 0x50)), item, IsShiny(pid, ot), egg,
            ratio == 254 || ratio is > 0 and < 254 && (pid & 0xFF) < ratio, ratio == 255, s[0x25], types) { IVs = ReadIVs(iv), Friendship = egg ? null : s[9] };
    }

    public static bool IsShiny(uint pid, uint ot) { uint x = pid ^ ot; return ((x >> 16) ^ (x & 0xFFFF)) < 8; }

    // ---- Générations 4 et 5 : 236 ou 220 octets, 4 blocs de 32 mélangés et chiffrés --------------

    public const int Gen4Size = 236, Gen5Size = 220;

    static void Crypt(Span<byte> b, uint seed)
    {
        for (int i = 0; i + 1 < b.Length; i += 2) { seed = seed * 0x41C64E6D + 0x6073; BinaryPrimitives.WriteUInt16LittleEndian(b[i..], (ushort)(R16(b, i) ^ seed >> 16)); }
    }

    /// <summary>Déchiffre sur place une copie ; faux si la somme de contrôle ne correspond pas ou si le jeu est en train d'écrire.</summary>
    public static bool TryDecodeDs(Span<byte> m)
    {
        uint pid = R32(m, 0); ushort flags = R16(m, 4), chk = R16(m, 6);
        if (pid == 0 || (flags & 3) != 0) return false;
        Crypt(m.Slice(8, 128), chk); ushort sum = 0;
        for (int i = 8; i < 136; i += 2) sum += R16(m, i);
        if (sum != chk) return false;
        Span<byte> t = stackalloc byte[128]; m.Slice(8, 128).CopyTo(t); int n = (int)((pid >> 13 & 31) % 24) * 4;
        for (int p = 0; p < 4; p++) t.Slice(p * 32, 32).CopyTo(m[(8 + Order[n + p] * 32)..]);
        Crypt(m[136..], pid); return true;
    }

    public static byte[] EncodeDs(ReadOnlySpan<byte> plainMon)
    {
        var m = plainMon.ToArray(); uint pid = R32(m, 0); int n = (int)((pid >> 13 & 31) % 24) * 4; ushort sum = 0;
        for (int i = 8; i < 136; i += 2) sum += R16(plainMon, i);
        for (int p = 0; p < 4; p++) plainMon.Slice(8 + Order[n + p] * 32, 32).CopyTo(m.AsSpan(8 + p * 32));
        BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(6), sum); Crypt(m.AsSpan(8, 128), sum); Crypt(m.AsSpan(136), pid); return m;
    }

    /// <summary>Masque de chiffrement des PV (0x8E) : ils ne dépendent pas de la somme de contrôle.</summary>
    public static ushort HpKey(uint pid) { uint s = pid; for (int i = 0; i < 4; i++) s = s * 0x41C64E6D + 0x6073; return (ushort)(s >> 16); }

    /// <param name="numbers">Noir 2 agrandi : ses numéros d'espèces et ses types ; null pour tous les autres jeux.</param>
    public static PartyMon? ReadDs(ReadOnlySpan<byte> raw, int gen, bool alt, TousPokemon.Noir2Numeros? numbers = null)
    {
        Span<byte> m = stackalloc byte[Gen4Size]; m = m[..raw.Length]; raw.CopyTo(m); if (!TryDecodeDs(m)) return null;
        ushort sp = R16(m, 8); int level = m[0x8C], hp = R16(m, 0x8E), max = R16(m, 0x90);
        if (sp == 0 || (numbers != null ? numbers.Dex(sp) == 0 : sp > (gen == 4 ? 493 : 649) + 200) || level is 0 or > 100 || max is 0 or > 999 || hp > 999) return null; hp = Math.Min(hp, max); // le jeu recalcule parfois le maximum après un combat, sans toucher aux PV
        uint iv = R32(m, 0x38); byte g = m[0x40], form = (byte)(g >> 3); bool egg = (iv >> 30 & 1) != 0;
        ushort dex = numbers != null ? numbers.Dex(sp) : sp <= (gen == 4 ? 493 : 649) ? sp : (ushort)0; ushort met = R16(m, 0x80);
        if (gen == 4 && R16(m, 0x46) is > 0 and < 3000 and var ext) met = ext;
        string nick = gen == 4 ? StringConverter4.GetString(m.Slice(0x48, 22)) : Utf16(m.Slice(0x48, 22));
        return new(R32(m, 0), sp, dex, dex != 0 ? GameData.Species(dex) : nick, egg ? "Œuf" : nick, level, hp, max, GameData.Status(R32(m, 0x88)), R16(m, 0xA),
            IsShiny(R32(m, 0), R32(m, 0xC)), egg, (g & 2) != 0, (g & 4) != 0, met, numbers != null ? numbers.Types(sp, form) : GameData.Types(gen, dex, form, alt)) { IVs = ReadIVs(iv), Friendship = egg ? null : m[0x14] };
    }

    /// <summary>Les quatre attaques d'un Pokémon DS chiffré.</summary>
    public static ushort[]? Moves(ReadOnlySpan<byte> raw, out byte ability)
    {
        Span<byte> m = stackalloc byte[Gen4Size]; m = m[..raw.Length]; raw.CopyTo(m); bool ok = TryDecodeDs(m); ability = ok ? m[0x15] : (byte)0; return ok ? [R16(m, 0x28), R16(m, 0x2A), R16(m, 0x2C), R16(m, 0x2E)] : null;
    }

    static IndividualValues ReadIVs(uint word) => new(
        (int)(word & 31), (int)(word >> 5 & 31), (int)(word >> 10 & 31),
        (int)(word >> 20 & 31), (int)(word >> 25 & 31), (int)(word >> 15 & 31));

    public static string Utf16(ReadOnlySpan<byte> b)
    {
        var s = new StringBuilder();
        for (int i = 0; i + 1 < b.Length; i += 2) { ushort c = R16(b, i); if (c is 0xFFFF or 0) break; s.Append((char)c); }
        return s.ToString();
    }
}

static class Gen3Text
{
    // Jeu de caractères occidental des versions GBA.
    const string Low = " ÀÁÂÇÈÉÊËÌ ÎÏÒÓÔŒÙÚÛÑßàá çèéêëì îïòóôœùúûñºª";
    static char Map(byte c) => c switch
    {
        < 0x2B => Low[c],
        >= 0xA1 and <= 0xAA => (char)('0' + c - 0xA1), 0xAB => '!', 0xAC => '?', 0xAD => '.', 0xAE => '-', 0xB0 => '…', 0xB1 => '“', 0xB2 => '”', 0xB3 => '‘', 0xB4 => '’',
        0xB5 => '♂', 0xB6 => '♀', 0xB8 => ',', 0xBA => '/', >= 0xBB and <= 0xD4 => (char)('A' + c - 0xBB), >= 0xD5 and <= 0xEE => (char)('a' + c - 0xD5),
        0xF0 => ':', 0xF1 => 'Ä', 0xF2 => 'Ö', 0xF3 => 'Ü', 0xF4 => 'ä', 0xF5 => 'ö', 0xF6 => 'ü', _ => '\0',
    };
    public static string Decode(ReadOnlySpan<byte> b)
    {
        var s = new StringBuilder(); foreach (var c in b) { if (c == 0xFF) break; if (Map(c) is not '\0' and var k) s.Append(k); }
        return s.ToString().TrimEnd();
    }
    /// <summary>Nom plausible : au moins un caractère, puis une fin de chaîne (0xFF).</summary>
    public static bool IsName(ReadOnlySpan<byte> b)
    {
        int n = b.IndexOf((byte)0xFF); if (n <= 0) return false;
        foreach (var c in b[..n]) if (c is 0xF7 or > 0xF9 || c is 0 && n == 1) return false;
        return true;
    }
}
