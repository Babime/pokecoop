namespace PokeCoop.Pokemon.Tests;

public class CodecTests
{
    static readonly Gen3Species Species = new(new RomImage("absent"), true);

    [Fact]
    public void Les_iv_sont_lus_dans_l_ordre_des_statistiques()
    {
        const uint bits = 1u | 2u << 5 | 3u << 10 | 4u << 15 | 5u << 20 | 31u << 25;
        var expected = new PokeCoop.Core.Pokemon.IndividualValues(1, 2, 3, 5, 31, 4);
        var gba = Synth.Mon3(7, 25, 5, 20);
        Synth.Put32(gba, 0x48, bits);
        Assert.Equal(expected, MonCodec.ReadGen3(MonCodec.EncodeGen3(gba), Species)!.IVs);

        foreach (int gen in new[] { 4, 5 })
        {
            var ds = Synth.MonDs(gen, 5, 403, 21, 40);
            Synth.Put32(ds, 0x38, bits);
            Assert.Equal(expected, MonCodec.ReadDs(MonCodec.EncodeDs(ds), gen, false)!.IVs);
        }
    }

    [Fact]
    public void Le_bonheur_est_lu_sauf_pour_un_oeuf()
    {
        foreach (int value in new[] { 0, 70, 255 })
        {
            var gba = Synth.Mon3(7, 25, 5, 20); gba[0x29] = (byte)value; Assert.Equal(value, MonCodec.ReadGen3(MonCodec.EncodeGen3(gba), Species)!.Friendship);
            Synth.Put32(gba, 0x48, 1u << 30); Assert.Null(MonCodec.ReadGen3(MonCodec.EncodeGen3(gba), Species)!.Friendship);
            foreach (int gen in new[] { 4, 5 })
            {
                var ds = Synth.MonDs(gen, 5, 403, 21, 40); ds[0x14] = (byte)value; Assert.Equal(value, MonCodec.ReadDs(MonCodec.EncodeDs(ds), gen, false)!.Friendship);
                Synth.Put32(ds, 0x38, 1u << 30); Assert.Null(MonCodec.ReadDs(MonCodec.EncodeDs(ds), gen, false)!.Friendship);
            }
        }
    }

    [Fact]
    public void Icone_gba_lit_les_tuiles_et_la_palette_de_la_cartouche()
    {
        string path = Path.GetTempFileName();
        try
        {
            var rom = new byte[0x1400];
            "BPEE"u8.CopyTo(rom.AsSpan(0xAC));
            Synth.Put32(rom, 0x138, 0x08000200);
            Synth.Put32(rom, 0x13C, 0x08000900);
            Synth.Put32(rom, 0x140, 0x08000B00);
            Synth.Put32(rom, 0x200 + 25 * 4, 0x08001000);
            rom[0x900 + 25] = 2;
            Synth.Put32(rom, 0xB00 + 2 * 8, 0x08001200);
            Synth.Put16(rom, 0x1202, 0x001F);
            rom[0x1020] = 0x10;
            File.WriteAllBytes(path, rom);

            var icon = Assert.IsType<PokeCoop.Core.Pokemon.SpriteImage>(SpeciesIcon.ReadGba(path, 25));
            Assert.Equal(0, icon.Pixels[8]);
            Assert.Equal(unchecked((int)0xFFFF0000), icon.Pixels[9]);
            Assert.Null(SpeciesIcon.ReadGba(path, 1));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Gen3_les_24_melanges_se_dechiffrent()
    {
        for (uint pid = 1000; pid < 1024; pid++)
        {
            var clear = Synth.Mon3(pid, 25, 15, 33, "Pika"); var enc = MonCodec.EncodeGen3(clear); Assert.NotEqual(clear, enc);
            var p = MonCodec.ReadGen3(enc, Species)!;
            Assert.Equal((pid, (ushort)25, "Pikachu", "Pika", 12, 15, 33, (ushort)13, 101), (p.Key, p.NationalDex, p.SpeciesName, p.Nickname, p.Level, p.Hp, p.MaxHp, p.HeldItem, p.MetZoneId));
            Assert.Equal(["Électrik"], p.Types); Assert.False(p.Egg);
        }
    }
    [Fact] public void Gen3_numero_interne_converti_en_numero_national() => Assert.Equal((252, "Arcko"), MonCodec.ReadGen3(MonCodec.EncodeGen3(Synth.Mon3(7, 277, 5, 20)), Species) is { } p ? (p.NationalDex, p.SpeciesName) : default);
    [Fact] public void Cfru_non_chiffre() => Assert.Equal((25, 9), MonCodec.ReadGen3(Synth.Mon3(0xABCDEF01, 25, 9, 20), Species) is { } p ? (p.NationalDex, p.Hp) : default);
    [Fact]
    public void Gen3_donnee_abimee_refusee()
    {
        var m = MonCodec.EncodeGen3(Synth.Mon3(77, 25, 5, 20)); m[0x25] ^= 0x40; Assert.Null(MonCodec.ReadGen3(m, Species));
        Assert.Null(MonCodec.ReadGen3(MonCodec.EncodeGen3(Synth.Mon3(77, 25, 21, 20)), Species)); Assert.Null(MonCodec.ReadGen3(new byte[100], Species));
    }
    [Fact]
    public void Chromatique_et_oeuf()
    {
        var m = Synth.Mon3(0x12345678, 25, 5, 20); Synth.Put32(m, 0x48, 1u << 30); var p = MonCodec.ReadGen3(MonCodec.EncodeGen3(m), Species)!; // PID = dresseur
        Assert.True(p.Shiny); Assert.True(p.Egg); Assert.Equal("Œuf", p.Nickname);
    }

    [Theory, InlineData(4), InlineData(5)]
    public void Ds_tous_les_melanges_et_masque_des_pv(int gen)
    {
        for (uint k = 0; k < 32; k++)
        {
            uint pid = k << 13 | 0x1001; var enc = MonCodec.EncodeDs(Synth.MonDs(gen, pid, 403, 21, 40, "LIXY")); var p = MonCodec.ReadDs(enc, gen, false)!;
            Assert.Equal((pid, (ushort)403, "Lixy", "LIXY", 12, 21, 40, 17), (p.Key, p.NationalDex, p.SpeciesName, p.Nickname, p.Level, p.Hp, p.MaxHp, p.MetZoneId));
            Synth.Put16(enc, 0x8E, MonCodec.HpKey(pid)); Assert.Equal(0, MonCodec.ReadDs(enc, gen, false)!.Hp);
            enc[40] ^= 1; Assert.Null(MonCodec.ReadDs(enc, gen, false));
        }
    }
    [Fact] public void Ds_en_cours_d_ecriture_refuse() { var m = MonCodec.EncodeDs(Synth.MonDs(4, 5, 403, 21, 40)); m[4] = 1; Assert.Null(MonCodec.ReadDs(m, 4, false)); }

    [Fact]
    public void Noms_francais_et_lignees()
    {
        Assert.Equal((ushort)906, GameData.DexFromName("Sprigatito")); Assert.Equal("Poussacha", GameData.Species(906));
        Assert.Equal(GameData.LineRoot(172), GameData.LineRoot(26)); Assert.NotEqual(GameData.LineRoot(25), GameData.LineRoot(1)); Assert.Equal("Route 1", GameData.Location(3, 101));
    }
}
