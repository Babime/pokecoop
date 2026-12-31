using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using Gba_ = PokeCoop.Pokemon.Gba.EmeraldRom;
namespace PokeCoop.Pokemon.Tests;

/// <summary>Mémoire de console factice : aucune ROM ni sauvegarde n'est nécessaire.</summary>
sealed class FakeMemory(params MemoryRegion[] regions) : IGameMemory
{
    readonly (uint Start, byte[] Data)[] _r = [.. regions.Select(r => (r.Start, new byte[r.Length]))];
    public static FakeMemory Gba() => new(new("EWRAM", 0x02000000, 0x40000), new("IWRAM", 0x03000000, 0x8000), new("VRAM", 0x06000000, 0x18000));
    public static FakeMemory Ds() => new(new MemoryRegion("RAM", 0x02000000, 0x400000));
    public static FakeMemory Gb() => new(new MemoryRegion("RAM", 0, 0x10000));
    public IReadOnlyList<MemoryRegion> Regions => regions;
    public byte[] Raw(int i) => _r[i].Data;
    Span<byte> At(uint a, int n) { foreach (var (s, d) in _r) if (a >= s && (long)a - s + n <= d.Length) return d.AsSpan((int)(a - s), n); return default; }
    public bool Read(uint a, Span<byte> d) { var s = At(a, d.Length); if (s.Length != d.Length) return false; s.CopyTo(d); return true; }
    public bool Write(uint a, ReadOnlySpan<byte> v) { var s = At(a, v.Length); if (s.Length != v.Length) return false; v.CopyTo(s); return true; }
    public void Set(uint a, params byte[] v) => Assert.True(Write(a, v));
    public void Set16(uint a, int v) => Assert.True(this.W16(a, (ushort)v));
    public void Set32(uint a, uint v) => Set(a, BitConverter.GetBytes(v));
}

static class Synth
{
    public static byte[] Gba(string s, int len) { var b = Enumerable.Repeat((byte)0xFF, len).ToArray(); for (int i = 0; i < s.Length; i++) b[i] = (byte)(s[i] >= 'a' ? 0xD5 + s[i] - 'a' : 0xBB + s[i] - 'A'); return b; }
    public static byte[] Gb(string s) { var b = Enumerable.Repeat((byte)0x50, 11).ToArray(); for (int i = 0; i < s.Length; i++) b[i] = (byte)(s[i] >= 'a' ? 0xA0 + s[i] - 'a' : 0x80 + s[i] - 'A'); return b; }
    public static void Put16(byte[] b, int o, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o), (ushort)v);
    public static void Put32(byte[] b, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(o), v);

    /// <summary>Pokémon de génération 3 en clair ; à chiffrer avec MonCodec.EncodeGen3, ou tel quel pour CFRU.</summary>
    public static byte[] Mon3(uint pid, int species, int hp, int max, string nick = "Toto", int level = 12, uint ot = 0x12345678, int met = 101, int item = 13)
    {
        var m = new byte[100]; Put32(m, 0, pid); Put32(m, 4, ot); Gba(nick, 10).CopyTo(m, 8);
        Put16(m, 0x20, species); Put16(m, 0x22, item); Put32(m, 0x24, 1000); Put16(m, 0x2C, 33); m[0x45] = (byte)met;
        m[0x54] = (byte)level; Put16(m, 0x56, hp); Put16(m, 0x58, max); return m;
    }

    public static byte[] MonDs(int gen, uint pid, int species, int hp, int max, string nick = "TOTO", int level = 12, int met = 17)
    {
        var m = new byte[gen == 4 ? 236 : 220]; Put32(m, 0, pid); Put16(m, 8, species); Put32(m, 0xC, 0x00010002);
        for (int i = 0; i <= nick.Length; i++) Put16(m, 0x48 + i * 2, i == nick.Length ? 0xFFFF : gen == 4 ? 0x12B + nick[i] - 'A' : nick[i]);
        Put16(m, 0x80, met); m[0x8C] = (byte)level; Put16(m, 0x8E, hp); Put16(m, 0x90, max); return m;
    }

    /// <summary>Commande « gagner de l'XP » dans la table du combat d'Émeraude.</summary>
    public static int EmeraldExp(string code) => (code == "BPEE" ? 0x31BD10 : 0x323880) + 0x23 * 4;
    /// <summary>Fausse cartouche d'Émeraude : l'en-tête, la signature et de quoi accrocher chaque programme de PokeCoop.</summary>
    public static byte[] EmeraldRom(string code)
    {
        var r = new byte[0x1000000]; r.AsSpan(0xE3CF64).Fill(0xFF); System.Text.Encoding.ASCII.GetBytes(code).CopyTo(r, 0xAC); Gba_.LockCode.CopyTo(r, Gba_.ByCode(code)!.LockControls); var file = code.ToLowerInvariant() + ".bin";
        foreach (var name in new[] { "duo.", "experience.", "voyage.", "categories." })
        {
            if (name == "categories." && code != "BPEF") continue;
            var p = PokeCoop.Pokemon.Gba.GbaProgram.Load(name + file);
            for (int i = 0; i < BitConverter.ToInt32(p, 8); i++)
            {
                var h = p.AsSpan(16 + i * 16); int kind = BitConverter.ToInt32(h), at = (int)(BitConverter.ToUInt32(h[4..]) & 0xFFFFFE);
                if (kind == 2) h.Slice(12, 4).CopyTo(r.AsSpan(at)); else if (kind is < 2 or 4) { Put16(r, at, 0xB5F0); for (int k = 2; k < (kind == 4 ? 12 : 8); k += 2) Put16(r, at + k, 0x46C0); }
            }
        }
        return r;
    }

    public static RomIdentity Rom(GameSystem s, string code, string title = "TEST", string path = "absent.rom") => new(path, s, title, code, 0, 0x1000, new string('a', 40));

    public static PartyMon Mon(uint key, int species = 25, int hp = 20, bool shiny = false, string[]? types = null, bool egg = false, int met = 0) =>
        new(key, (ushort)species, (ushort)species, GameData.Species((ushort)species), $"M{key}", 5, hp, 20, "", 0, shiny, egg, false, false, met, types ?? ["Normal"]);
}

sealed class RomFactAttribute : FactAttribute
{
    public static string? Folder => Environment.GetEnvironmentVariable("POKECOOP_TEST_ROMS");
    public RomFactAttribute() { if (!Directory.Exists(Folder)) Skip = "Définir POKECOOP_TEST_ROMS (dossier de ROM personnelles) pour ce test."; }
}
