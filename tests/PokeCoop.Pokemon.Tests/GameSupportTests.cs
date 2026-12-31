using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Jeux;
namespace PokeCoop.Pokemon.Tests;

public class GameSupportTests
{
    static RomIdentity Rom(GameSystem s, string code, long size, int rev = 0) => new("absent", s, "", code, rev, size, "");

    [Theory]
    [InlineData(GameSystem.GameBoyAdvance, "BPRF", 1 << 24, 0, typeof(RougeFeu))]
    [InlineData(GameSystem.GameBoyAdvance, "BPGF", 1 << 24, 0, typeof(VertFeuille))]
    [InlineData(GameSystem.GameBoyAdvance, "BPRE", 1 << 25, 0, typeof(RadicalRed))]
    [InlineData(GameSystem.NintendoDS, "IRBF", 1 << 28, 0, typeof(Noir))]
    public void Chaque_jeu_trouve_son_fichier(GameSystem s, string code, long size, int rev, Type type) => Assert.IsType(type, GameSupports.For(Rom(s, code, size, rev)));

    [Fact]
    public void Emeraude_et_Noir_2_gardent_leur_branchement()
    {
        Assert.Null(GameSupports.For(Rom(GameSystem.GameBoyAdvance, "BPEF", 1 << 24))); Assert.Null(GameSupports.For(Rom(GameSystem.GameBoyAdvance, "BPEE", 1 << 24)));
        Assert.Null(GameSupports.For(Rom(GameSystem.NintendoDS, "IREO", 1 << 29))); Assert.Null(GameSupports.For(Rom(GameSystem.GameBoyAdvance, "BPRE", 1 << 24)));
    }
    [Theory]
    [InlineData(GameSystem.GameBoyAdvance, "BPEE", 1 << 25, 0)]
    [InlineData(GameSystem.NintendoDS, "CPUE", 1 << 27, 1)]
    [InlineData(GameSystem.NintendoDS, "IPKF", 1 << 27, 0)]
    [InlineData(GameSystem.NintendoDS, "IRBF", 1 << 28, 1)]
    [InlineData(GameSystem.NintendoDS, "IRBO", 1 << 28, 0)]
    public void Les_autres_jeux_gardent_le_suivi_commun(GameSystem s, string code, long size, int rev) => Assert.Null(GameSupports.For(Rom(s, code, size, rev)));

    /// <summary>La copie avec tous les Pokémon garde le nom de Noir 2 : mêmes champions, mêmes limites.</summary>
    [Fact]
    public void Un_nom_par_jeu() => Assert.Equal(GameSupports.All.Count, GameSupports.All.Select(g => g.Name).Distinct().Count());

    [Fact]
    public void Seule_la_copie_marquée_prend_les_numéros_agrandis()
    {
        var path = Path.GetTempFileName(); var head = new byte[0x200]; "IREO"u8.CopyTo(head.AsSpan(12));
        try
        {
            File.WriteAllBytes(path, head); Assert.False(Noir2Copie.Is(path)); Assert.Null(GameSupports.For(Rom(GameSystem.NintendoDS, "IREO", 1 << 29) with { Path = path }));
            Noir2Copie.Mark.CopyTo(head.AsSpan(Noir2Copie.MarkAt)); File.WriteAllBytes(path, head); Assert.IsType<Noir2Tous>(GameSupports.For(Rom(GameSystem.NintendoDS, "IREO", 1 << 29) with { Path = path }));
            "IRBF"u8.CopyTo(head.AsSpan(12)); File.WriteAllBytes(path, head); Assert.False(Noir2Copie.Is(path)); Assert.False(Noir2Copie.Is(path + ".absent"));
        }
        finally { File.Delete(path); }
    }
}
