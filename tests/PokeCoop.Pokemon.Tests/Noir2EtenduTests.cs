using PokeCoop.Pokemon;
using PokeCoop.Pokemon.TousPokemon;
using Xunit;
namespace PokeCoop.Pokemon.Tests;

/// <summary>Fabrication de Noir 2 agrandi, sans aucune ROM : les outils, et les refus. La copie elle-même s'essaie dans le jeu (essais/noir-2-tous.txt).</summary>
public class Noir2EtenduTests
{
    [Fact]
    public void Une_ROM_inconnue_est_refusée_avec_une_raison_et_rien_n_est_écrit()
    {
        var dir = Directory.CreateTempSubdirectory("pokecoop-etendu").FullName;
        try
        {
            string a = Path.Combine(dir, "a.nds"), b = Path.Combine(dir, "b.nds"), made = Path.Combine(dir, "c.nds"); File.WriteAllBytes(a, new byte[512]); File.WriteAllBytes(b, new byte[512]);
            Assert.Contains("Noir 2", Noir2Etendu.Problem(a, b)); Assert.Contains("Noir 2", Noir2Etendu.Problem(Path.Combine(dir, "absente.nds"), b));
            Assert.Throws<InvalidDataException>(() => Noir2Etendu.Build(a, b, made)); Assert.False(File.Exists(made));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Une_archive_refaite_rend_les_mêmes_fichiers()
    {
        byte[][] files = [[1, 2, 3], [], [4, 5, 6, 7], [8]]; var pack = Noir2Etendu.PackNarc(files); var read = RomImage.Narc(pack);
        Assert.Equal(pack.Length, BitConverter.ToInt32(pack, 8)); Assert.Equal(files.Length, read.Count); for (int i = 0; i < files.Length; i++) Assert.Equal(files[i], read[i].ToArray());
    }

    [Fact]
    public void Un_programme_compressé_se_déplie_depuis_la_fin()
    {
        // « ABCD » laissé tel quel, puis, de la fin vers le début : x, y, z, et neuf octets recopiés trois plus loin.
        byte[] packed = [(byte)'A', (byte)'B', (byte)'C', (byte)'D', /* renvoi : 9 octets, distance 3 */ 0x00, 0x60, (byte)'x', (byte)'y', (byte)'z', 0b0001_0000, 0, 0, 0, 0, 0, 0, 0, 0];
        int end = packed.Length; BitConverter.TryWriteBytes(packed.AsSpan(end - 8), (uint)(end - 4 | 8 << 24)); BitConverter.TryWriteBytes(packed.AsSpan(end - 4), 0u);
        Assert.Equal(packed, Noir2Etendu.Unpack(packed)); // rien à déplier : rendu tel quel
        BitConverter.TryWriteBytes(packed.AsSpan(end - 4), 1u); var open = Noir2Etendu.Unpack(packed);
        Assert.Equal("ABCD"u8.ToArray(), open[..4]); Assert.Equal("xyz"u8.ToArray(), open[^3..]); Assert.Equal("xyzxyzxyz"u8.ToArray(), open[^12..^3]);
    }

    [Fact]
    public void Les_textes_de_la_génération_5_se_lisent()
    {
        static byte[] Lines(params string[] lines)
        {
            var body = new List<byte>(); var table = new List<byte>(); int at = 4 + lines.Length * 8;
            foreach (var l in lines)
            {
                table.AddRange(BitConverter.GetBytes(at + body.Count)); table.AddRange(BitConverter.GetBytes((ushort)(l.Length + 1))); table.AddRange(new byte[2]); int key = 0x1234;
                foreach (char c in l + '\uFFFF') { body.AddRange(BitConverter.GetBytes((ushort)(c ^ key))); key = (key << 3 | key >> 13) & 0xFFFF; }
            }
            return [1, 0, (byte)lines.Length, 0, 0, 0, 0, 0, 0, 0, 0, 0, 16, 0, 0, 0, 0, 0, 0, 0, .. table, .. body];
        }
        var names = Noir2Etendu.SpeciesIds(Lines("", "Alpha", "", "Bêta", "Alpha")); Assert.Equal(1, names["Alpha"]); Assert.Equal(3, names["Bêta"]); Assert.Equal(2, names.Count);
    }
}
