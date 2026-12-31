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
    public void Les_attaques_ajoutées_ont_une_fiche_un_nom_une_animation_et_les_données_officielles()
    {
        var all = Noir2Attaques.All; Assert.Equal(128, all.Count); Assert.Equal(all.Count, all.Select(a => a.Id).Distinct().Count());
        Assert.All(all, a =>
        {
            Assert.InRange(a.Id, Noir2Attaques.FirstNew, 919); Assert.InRange(a.Name.Length, 1, 16); Assert.InRange(a.Animation, 1, 559); Assert.Equal(6, a.Head.Length); Assert.InRange(Noir2Attaques.Wrap(a.Text).Split(Gen5Text.NewLine).Length, 1, 3);
            Assert.Equal((int)PKHeX.Core.MoveInfo.GetType((ushort)a.Id, PKHeX.Core.EntityContext.Gen9), a.Head[0]); Assert.Equal((int)PKHeX.Core.MoveInfo.GetPP(PKHeX.Core.EntityContext.Gen9, (ushort)a.Id), a.Head[4]);
        });
    }

    [Fact]
    public void Une_ligne_de_texte_remplacée_ne_change_pas_les_autres()
    {
        // Deux lignes vides, mises à « Un » et « Deux », puis la première seule changée.
        byte[] empty = new byte[16 + 4 + 2 * 8]; empty[0] = 1; empty[2] = 2; empty[12] = 16; var two = Gen5Text.Replace(empty, new Dictionary<int, string> { [0] = "Un", [1] = "Deux" }); Assert.Equal(["Un", "Deux"], Gen5Text.Read(two));
        var other = Gen5Text.Replace(two, new Dictionary<int, string> { [0] = "Autre" + Gen5Text.NewLine + "ligne" }); Assert.Equal(["Autre\uFFFEligne", "Deux"], Gen5Text.Read(other)); Assert.Equal(other.Length - 16, BitConverter.ToInt32(other, 16));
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

    [Fact]
    public void Une_évolution_par_objet_absent_de_Noir_2_demande_une_pierre_et_les_autres_ne_changent_pas()
    {
        static byte[] Row(params (int Kind, int Value, int To)[] rows) { var r = new byte[42]; for (int i = 0; i < rows.Length; i++) { Noir2Etendu.W16(r, i * 6, rows[i].Kind); Noir2Etendu.W16(r, i * 6 + 2, rows[i].Value); Noir2Etendu.W16(r, i * 6 + 4, rows[i].To); } return r; }
        var files = new[] { Row((8, 740, 38)), Row((44, 740, 951 | 2 << 11)), Row((8, 740, 471), (8, 84, 134)), Row((6, 732, 776)), Row((4, 740, 5), (6, 233, 208), (21, 700, 9)) };
        Noir2Evolutions.Simplify(files);
        Assert.Equal(Row((8, 84, 38)), files[0]); Assert.Equal(Row((44, 84, 951 | 2 << 11)), files[1]); // la forme demandée reste
        Assert.Equal(Row((27, 0, 471), (8, 84, 134)), files[2]); Assert.Equal(Row((8, 107, 776)), files[3]); Assert.Equal(Row((4, 740, 5), (6, 233, 208), (21, 700, 9)), files[4]);
        Assert.Throws<InvalidDataException>(() => Noir2Evolutions.Simplify([Row((8, 1000, 1))]));
    }

    [Fact]
    public void Les_tailles_de_Pitrouille_et_Banshitrouye_prennent_des_fiches_vides()
    {
        List<byte[]> Blank(int size) => [.. Enumerable.Range(0, 1100).Select(_ => new byte[size])]; var stats = Blank(76); var learned = Blank(4); var evolutions = Blank(42); stats[916][6] = stats[917][6] = 7; learned[917] = [9, 9, 9, 9];
        Noir2Formes.AddSizes(new Dictionary<string, int> { ["Pumpkaboo"] = 916, ["Gourgeist"] = 917 }, stats, learned, evolutions);
        Assert.Equal(4, stats[917][32]); Assert.Equal(1089, stats[917][28] | stats[917][29] << 8); Assert.Equal(new byte[] { 85, 100, 122, 54, 58, 75, 7 }, stats[1091][..7]); Assert.Equal(learned[917], learned[1091]);
        Assert.Throws<InvalidDataException>(() => Noir2Formes.AddSizes(new Dictionary<string, int> { ["Pumpkaboo"] = 916, ["Gourgeist"] = 917 }, stats, learned, evolutions));
    }
}
