using PokeCoop.Core.Emulation;
using PokeCoop.Pokemon.Categories;
using PokeCoop.Pokemon.Gba;
namespace PokeCoop.Pokemon.Tests;

public class MoveSplitTests
{
    static uint U32(byte[] r, uint at) => BitConverter.ToUInt32(r, (int)(at & 0xFFFFFF));
    const uint Damage = 0x0806957C, Accuracy = 0x08323884, UpdateHp = 0x083238B0, AiType = 0x085B4F60;

    [Fact]
    public void Le_programme_se_pose_avec_les_autres_sans_toucher_au_fichier()
    {
        var rom = Synth.EmeraldRom("BPEF"); var before = (byte[])rom.Clone(); var copy = EmeraldRom.Prepare(rom, true, out _)!; Assert.Equal(before, rom);
        Assert.NotNull(MoveSplits.For(null, copy)); Assert.Null(MoveSplits.For(null, null)); Assert.Null(MoveSplits.For(null, rom));
        // Le détour garde r3 (un paramètre de la fonction) dans r12.
        Assert.Equal(0x4B01469Cu, U32(copy, Damage)); Assert.Equal(0x46C04718u, U32(copy, Damage + 4)); foreach (var at in new[] { Damage + 8, Accuracy, UpdateHp, AiType }) Assert.InRange(U32(copy, at), 0x08FFC000u, 0x08FFDFFFu);
        var quiet = EmeraldRom.Prepare(rom, false, out _)!; foreach (var at in new[] { Damage, Damage + 8, Accuracy, UpdateHp, AiType }) Assert.Equal(U32(rom, at), U32(quiet, at));   // partie partagée
    }

    [Fact]
    public void Un_jeu_modifie_ou_anglais_garde_sa_regle()
    {
        var rom = Synth.EmeraldRom("BPEF"); Synth.Put32(rom, (int)(Accuracy & 0xFFFFFF), 0x08123457); Assert.Null(EmeraldSplit.Prepare(rom, true));
        rom = Synth.EmeraldRom("BPEF"); rom[0xFFC100] = 0; Assert.Null(EmeraldSplit.Prepare(rom, true)); Assert.Null(EmeraldSplit.Prepare(Synth.EmeraldRom("BPEE"), true));
        var copy = EmeraldRom.Prepare(rom, true, out var xp); Assert.NotNull(xp); Assert.Null(MoveSplits.For(null, copy));      // les autres programmes restent
    }

    [Fact]
    public void Les_categories_sont_celles_de_la_generation_4()
    {
        var s = EmeraldSplit.Instance; Assert.All(new[] { 1, 7, 8, 9, 44, 127, 242, 299, 337, 344, 348 }, m => Assert.True(s.Physical(m)));      // Poing-Feu, Morsure, Cascade, Mâchouille, Draco-Griffe, Lame-Feuille…
        Assert.All(new[] { 13, 16, 53, 57, 63, 129, 161, 188, 237, 247, 304, 353 }, m => Assert.False(s.Physical(m)));                      // Surf, Ultralaser, Bombe Beurk, Puissance Cachée, Ball'Ombre…
        Assert.Equal(77, Enumerable.Range(0, 400).Count(m => !s.Physical(m)));
    }

    [Fact]
    public void Le_reglage_s_ecrit_et_s_efface_en_memoire()
    {
        var m = FakeMemory.Gba(); var s = EmeraldSplit.Instance; Assert.False(s.Active(m)); s.Apply(m, true); Assert.True(s.Active(m)); s.Apply(m, false); Assert.False(s.Active(m)); Assert.Equal(0, m.U8(0x0203FFF0));
    }
}
