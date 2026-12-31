using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Jeux;

namespace PokeCoop.Pokemon.Tests;

public class KantoTests
{
    static byte[] Blank(string code, byte revision = 0)
    {
        var rom = new byte[KantoRom.Size];
        rom.AsSpan(0x200000).Fill(0xFF);
        System.Text.Encoding.ASCII.GetBytes(code).CopyTo(rom, 0xAC);
        rom[0xBC] = revision;
        return rom;
    }

    static GameSupport Game(string code) => code == "BPRF" ? new RougeFeu() : new VertFeuille();

    [Theory, InlineData("BPRF"), InlineData("BPGF")]
    public void Chaque_programme_est_present_et_porte_sa_marque(string code)
    {
        foreach (var program in KantoRom.Programs)
        {
            var bytes = program.Load(code.ToLowerInvariant());
            Assert.InRange(bytes.Length, 16, program.Room);
            Assert.Equal(program.Magic, BinaryPrimitives.ReadUInt32LittleEndian(bytes));
        }
    }

    [Theory, InlineData("BPRF"), InlineData("BPGF")]
    public void Un_jeu_au_code_different_ne_recoit_rien(string code)
    {
        var rom = Blank(code);
        var before = (byte[])rom.Clone();
        Assert.Null(Game(code).Prepare(rom, true, out var experience));
        Assert.Null(experience);
        Assert.Equal(before, rom);
    }

    [Fact]
    public void Seules_les_deux_editions_francaises_d_origine_sont_reconnues()
    {
        Assert.Equal("bprf", KantoRom.CodeOf(Blank("BPRF")));
        Assert.Equal("bpgf", KantoRom.CodeOf(Blank("BPGF")));
        Assert.Null(KantoRom.CodeOf(Blank("BPRE")));
        Assert.Null(KantoRom.CodeOf(Blank("BPRF", 1)));
        Assert.Null(KantoRom.CodeOf(new byte[0x2000000]));
        static RomIdentity Id(string code, int size = 0x1000000) => new("", GameSystem.GameBoyAdvance, "", code, 0, size, "00");
        Assert.IsType<RougeFeu>(GameSupports.For(Id("BPRF")));
        Assert.IsType<VertFeuille>(GameSupports.For(Id("BPGF")));
        Assert.Null(GameSupports.For(Id("BPRF", 0x2000000)));
    }

    [Fact]
    public void La_carte_doit_etre_libre_sans_menu_ni_aide()
    {
        var game = new RougeFeu();
        var m = FakeMemory.Gba();
        Assert.False(game.FieldClear(m));
        m.Set32(0x03003040, 0x08056615);
        m.Set32(0x03003044, 0x08056695);
        Assert.True(game.FieldClear(m));
        m.Set(0x03000F9C, 1);
        Assert.False(game.FieldClear(m));
        m.Set(0x03000F9C, 0);
        m.Set(0x0203F177, 1);
        Assert.False(game.FieldClear(m));
    }

    [Theory, InlineData("BPRF", 0), InlineData("BPGF", 0x24)]
    public void Un_gain_en_attente_s_arrete_au_plafond(string code, int shift)
    {
        var rom = Blank(code);
        // Courbe 0 et espèce 25 : le niveau 20 demande 8 000 points.
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x24DF34 - shift + 20 * 4), 8000);
        rom[0x24EBD4 - shift + 25 * 28 + 0x13] = 0;
        var xp = KantoExperience.Create(rom, "test")!;
        var m = FakeMemory.Gba();
        var mon = Synth.Mon3(111, 25, 15, 33, level: 19);
        BinaryPrimitives.WriteUInt32LittleEndian(mon.AsSpan(0x24), 7900);
        m.Set(0x02024284, MonCodec.EncodeGen3(mon));
        m.Set(0x03003040 + 0x439, 2);           // en combat
        const uint task = 0x03004FE0;
        m.Set32(task, 0x0802FD85); m.Set(task + 4, 1); m.Set16(task + 8, 0); m.Set16(task + 10, 500);

        Assert.True(xp.Apply(m, 75, 20));
        Assert.Equal(100, m.S16(task + 10));
        Assert.Equal(0x58500000u | 20u << 8 | 75u, m.U32(0x0203FFEC));

        m.Set16(task + 10, 500);
        m.Set32(0x02022B4C, 2);                 // combat par câble : rien ne change
        Assert.True(xp.Apply(m, 75, 20));
        Assert.Equal(500, m.S16(task + 10));

        xp.Silence(m);
        Assert.Equal(0u, m.U32(0x0203FFEC));
    }

    [Fact]
    public void Limites_par_badge()
    {
        Assert.Equal([14, 21, 24, 29, 43, 43, 47, 50, 63], new RougeFeu().LevelCaps);
        Assert.Equal(new RougeFeu().LevelCaps, new VertFeuille().LevelCaps);
    }
}
