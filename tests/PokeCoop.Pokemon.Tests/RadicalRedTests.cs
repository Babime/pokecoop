using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Jeux;

namespace PokeCoop.Pokemon.Tests;

public class RadicalRedTests
{
    static readonly RadicalRed Game = new();

    [Fact]
    public void Un_autre_hack_de_Rouge_Feu_ne_recoit_pas_les_adresses()
    {
        var other = new RomIdentity("", GameSystem.GameBoyAdvance, "", "BPRE", 0, 1 << 25, new string('0', 40));
        Assert.False(Game.Matches(other));
        Assert.Null(Game.Tracker(FakeMemory.Gba(), other));
    }

    [Fact]
    public void Numero_national_des_formes_et_des_noms_abreges()
    {
        string path = Path.GetTempFileName();
        try
        {
            using (var f = File.OpenWrite(path))
            {
                f.Position = 0x18218F0 + (1374 - 1) * 2;
                f.Write(BitConverter.GetBytes((ushort)1020));
                f.Write(BitConverter.GetBytes((ushort)162));
            }
            using var image = new RomImage(path);
            Assert.Equal(1020, RadicalRed.National(image, 1374));
            Assert.Equal(0, RadicalRed.National(image, 1375));
            Assert.Equal(0, RadicalRed.National(image, 0));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void La_carte_doit_etre_libre_sans_menu_script_ni_fondu()
    {
        var m = FakeMemory.Gba();
        Assert.False(Game.FieldClear(m));
        m.Set32(0x030030F0, 0x08056535);
        m.Set32(0x030030F4, 0x080565B5);
        Assert.False(Game.FieldClear(m));
        m.Set(0x03000EA8, 2);
        Assert.True(Game.FieldClear(m));
        m.Set(0x03000F9C, 1);
        Assert.False(Game.FieldClear(m));
        m.Set(0x03000F9C, 0);
        m.Set(0x02037ABF, 128);
        Assert.False(Game.FieldClear(m));
    }

    [Fact]
    public void La_fee_et_les_immunites_suivent_la_table_de_la_cartouche()
    {
        var table = new byte[24 * 24];
        table[16 * 24 + 23] = 1;
        table[23 * 24 + 16] = 20;
        table[23 * 24 + 8] = 5;
        Assert.Equal(0, RadicalRed.Against(table, 15, [17]));
        Assert.Equal(2, RadicalRed.Against(table, 17, [15]));
        Assert.Equal(1, RadicalRed.Against(table, 17, [15, 8]));
        Assert.Equal(0, Game.Moves.Read([], 240, 160, 4));
        Assert.Equal(0, Game.Moves.Read(new int[240 * 160], 240, 160, 4));
    }

    [Fact]
    public void Pas_de_modification_sans_verification_de_toute_la_cartouche()
    {
        var bytes = new byte[1 << 25];
        "BPRE"u8.CopyTo(bytes.AsSpan(0xAC));
        Assert.Null(Game.Prepare(bytes, true));
        Assert.Null(Game.Prepare([], false));
        Assert.Equal(0, bytes[0x8310C]);
    }

    [Theory]
    [InlineData(0, 0)] // Combat par câble
    [InlineData(1, 124)] // Étages ajoutés sans rencontre, puis parc Safari
    [InlineData(2, 64)]
    [InlineData(5, 5)] // Club Câble de Jadielle
    [InlineData(1, 63)] // Parc Safari
    [InlineData(1, 80)] // Panthéon
    [InlineData(10, 6)] // Ascenseur
    [InlineData(255, 0)]
    [InlineData(3, 255)]
    public void Pas_de_rassemblement_dans_les_lieux_temporaires_ou_inconnus(byte group, byte map)
    {
        Assert.True(RadicalRed.Closed(group, map));
        Assert.False(RadicalRed.Closed(5, 4));
        Assert.False(RadicalRed.Closed(3, 19));
    }

    [Fact]
    public void Reprise_avec_un_gain_en_attente_sur_32_bits()
    {
        Assert.Null(Game.Experience(false));
        var xp = Game.Experience(true)!;
        var m = FakeMemory.Gba();
        m.Set32(0x03005008, 0x0202552C);
        m.Set(0x02026510, 0b01011100);
        Assert.Equal(4, xp.ReadBadges(m));
        m.Set(0x03003529, 2);
        m.Set(0x02023FE0, 5);
        m.Set(0x02023BC8, 1);
        m.Set(0x02022BC4, 25, 0);
        m.Set32(0x02022BC6, 80000);
        m.Set32(0x03005090, 0x09094295);
        m.Set(0x03005094, 1);
        m.Set32(0x0300509E, 80000);
        m.Set(0x02024284, Synth.Mon3(42, 1200, 25, 25));
        Assert.True(xp.Apply(m, 75, 12));
        Assert.Equal(0x58500C4Bu, m.U32(0x0203FF54));
        Assert.Equal(0u, m.U32(0x02022BC6));
        Assert.Equal(0u, m.U32(0x0300509E));
        Assert.Equal(1000u, m.U32(0x020242A8));
        m.Set32(0x02022BC6, 80000);
        m.Set(0x02022B4C, 2); // câble
        Assert.True(xp.Apply(m, 101, 12));
        Assert.Equal(0u, m.U8(0x0203FF54));
        Assert.Equal(80000u, m.U32(0x02022BC6));
    }

    [Theory]
    [InlineData(0, 14)]
    [InlineData(4, 58)]
    [InlineData(8, 85)]
    [InlineData(9, 0)]
    public void Limite_du_prochain_champion(int badges, int level) =>
        Assert.Equal(level, LevelCaps.For(LevelCaps.Auto, Game.Name, badges));

    /// <summary>Cartouche factice : les pointeurs que PokeCoop vérifie, puis ce que l'essai y ajoute.</summary>
    static string Cartridge(Action<byte[]> fill)
    {
        var r = new byte[1 << 25];
        foreach (var (at, to) in new[] { (0x82990, 0x0872C984u), (0x3526A8, 0x08352004u), (0x138, 0x097FE6CCu), (0x13C, 0x097FE164u), (0x140, 0x083D4038u), (0x1BC, 0x097B98ECu) })
            Synth.Put32(r, at, to);
        for (int s = 1; s < 400; s++) Synth.Put16(r, 0x18218F0 + 2 * (s - 1), s);
        r[0x1166428] = r[0x1166AB8] = r[0x72C984] = 255;
        fill(r);
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, r);
        return path;
    }

    [Fact]
    public void Rencontres_du_jour_de_la_nuit_et_de_repli()
    {
        int zone = Enumerable.Range(1, 200).First(i => GameData.Location(3, i) == "Route 1");
        string path = Cartridge(r =>
        {
            Synth.Put32(r, 0x3526A8 + 12, 0x08900000);
            Synth.Put32(r, 0x900000, 0x08900100);
            r[0x900100 + 20] = (byte)zone;
            void Row(int table, int pointer, int at, int count, Func<int, int> species)
            {
                r[table] = 3; r[table + 1] = 0; r[table + 20] = 255;
                Synth.Put32(r, table + pointer, 0x08000000u + (uint)at);
                r[at] = 10; Synth.Put32(r, at + 4, 0x08000008u + (uint)at);
                for (int i = 0; i < count; i++) { r[at + 8 + 4 * i] = 5; r[at + 9 + 4 * i] = 3; Synth.Put16(r, at + 10 + 4 * i, species(i)); }
            }
            Row(0x1166AB8, 4, 0x901000, 12, i => i == 0 ? 16 : 19);
            Row(0x1166428, 4, 0x902000, 12, i => i < 2 ? 163 : 19);
            Row(0x72C984, 8, 0x903000, 5, _ => 129);
        });
        try
        {
            var z = Game.Wild(path, "Route 1", "", false)!;
            Assert.True(z.Exact);
            Assert.Equal(["Hautes herbes et grottes", "Surf"], z.Groups.Select(g => g.Method));
            Assert.Equal([new(19, "Rattata", 3, 5, 80, true), new(163, "Hoothoot", 3, 5, 40, false, "de 17 h à 4 h"), new(16, "Roucool", 3, 5, 20, false, "le jour, de 4 h à 17 h")], z.Groups[0].Mons);
            Assert.Equal([new(129, "Magicarpe", 3, 5, 100)], z.Groups[1].Mons);
            Assert.Null(Game.Wild(path, "Bourg Palette", "", false));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Icone_de_la_forme_de_base()
    {
        string path = Cartridge(r =>
        {
            Synth.Put16(r, 0x18218F0 + 2 * 499, 25); // une forme de Pikachu
            r[0x17FE164 + 25] = 2; r[0x17FE164 + 26] = 7;
            Synth.Put32(r, 0x17FE6CC + 100, 0x08900000); Synth.Put32(r, 0x17FE6CC + 104, 0x08900000);
            Synth.Put32(r, 0x3D4038 + 16, 0x08901000);
            r[0x900000] = 0x10; Synth.Put16(r, 0x901002, 31);
        });
        try
        {
            var icons = Game.Icons(FakeMemory.Gba(), path)!;
            Assert.Equal(unchecked((int)0xFFFF0000), icons(25)!.Pixels[1]);
            Assert.Null(icons(26));
            Assert.Null(icons(1025));
        }
        finally { File.Delete(path); }
    }
}
