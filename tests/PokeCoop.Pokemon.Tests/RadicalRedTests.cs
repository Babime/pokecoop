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
}
