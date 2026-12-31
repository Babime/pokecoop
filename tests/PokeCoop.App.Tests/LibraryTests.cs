using System.IO.Compression;
using System.Text;
using PokeCoop.App.Services;
using PokeCoop.Core.Net;
namespace PokeCoop.App.Tests;

[Collection("Bibliothèque")]
public sealed class LibraryTests : IDisposable
{
    readonly string _roms = Directory.CreateTempSubdirectory("pokecoop-roms").FullName;
    public LibraryTests()
    {
        Assert.StartsWith(Path.GetTempPath(), AppState.DataDir); foreach (var d in new[] { "Parties", "Roms" }) if (Directory.Exists(Path.Combine(AppState.DataDir, d))) Directory.Delete(Path.Combine(AppState.DataDir, d), true);
        foreach (var f in new[] { "bibliotheque.json", "reglages.json", "empreintes.json" }) File.Delete(Path.Combine(AppState.DataDir, f)); AppState.Load(); AppState.Settings.RomFolder = _roms; RomFolder.Forget();
    }
    public void Dispose() { RomFolder.Stop(); AppState.Settings.RomFolder = ""; AppState.Settings.HiddenRoms.Clear(); try { Directory.Delete(_roms, true); } catch (IOException) { } }

    /// <summary>Une fausse cartouche GBA : un en-tête juste, et rien d'autre.</summary>
    static byte[] Gba(string code, string title = "POKEMON", int size = 0x1000, byte mark = 0) { var d = new byte[size]; Encoding.ASCII.GetBytes(title.PadRight(12, '\0')).CopyTo(d, 0xA0); Encoding.ASCII.GetBytes(code).CopyTo(d, 0xAC); d[0xB2] = 0x96; d[0x200] = mark; return d; }
    string Put(string name, byte[] data) { var p = Path.GetFullPath(Path.Combine(_roms, name)); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, data); return p; }
    FolderReading Scan() { var r = RomFolder.Read(_roms); RomFolder.Apply(r); return r; }
    static string[] Titles => [.. AppState.Games.Select(g => g.Title).Order(StringComparer.Ordinal)];

    [Fact] public void Le_dossier_est_lu_avec_ses_sous_dossiers_et_chaque_fichier_garde_sa_place()
    {
        var a = Put("Pokemon Rouge Feu (FR).gba", Gba("BPRF")); var b = Put("DS/vieux/Pokemon Vert Feuille (FR).gba", Gba("BPGF")); Put("Liste.txt", [1]); Put("partie.sav", new byte[100]); var before = Directory.GetFiles(_roms, "*", SearchOption.AllDirectories).Order().ToArray();
        var r = Scan(); Assert.Equal(FolderState.Ready, r.State); Assert.Empty(r.Skipped); Assert.Equal(["Pokémon Rouge Feu", "Pokémon Vert Feuille"], Titles); Assert.Equal([b, a], AppState.Games.Select(g => g.RomPath).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(before, Directory.GetFiles(_roms, "*", SearchOption.AllDirectories).Order().ToArray());
    }
    [Fact] public void Une_empreinte_n_est_calculee_qu_une_fois()
    {
        var a = Put("a.gba", Gba("BPRF")); Put("b.gba", Gba("BPGF")); Scan(); Assert.Equal(2, RomFolder.Hashed); Scan(); Assert.Equal(2, RomFolder.Hashed);
        RomFolder.Forget(); Scan(); Assert.Equal(0, RomFolder.Hashed);   // après un redémarrage, le cache du disque suffit
        File.WriteAllBytes(a, Gba("BPRF", mark: 9)); File.SetLastWriteTimeUtc(a, DateTime.UtcNow.AddMinutes(1)); Scan(); Assert.Equal(1, RomFolder.Hashed);
    }
    [Fact] public void Le_meme_jeu_en_double_n_a_qu_une_carte()
    {
        var a = Put("a.gba", Gba("BPRF")); Put("copie/b.gba", Gba("BPRF")); Scan(); var g = Assert.Single(AppState.Games); Assert.Equal(a, g.RomPath); Worlds.Create(g, "Course", new(), RandomizerPlan.Off);
        File.Delete(a); Scan(); g = Assert.Single(AppState.Games); Assert.EndsWith("b.gba", g.RomPath); Assert.Single(g.Runs); Assert.False(g.Missing);   // l'autre exemplaire prend le relais
    }
    [Fact] public void Un_hack_porte_son_nom_et_pas_celui_du_jeu_d_origine()
    {
        Put("Pokemon Radical Red.gba", Gba("BPRE", "POKEMON FIRE", 0x2000000)); Put("Pokemon Emerald Imperium v1.2.gba", Gba("BPEE", "POKEMON EMER", 0x2000000)); Put("Pokemon Emeraude (FR).gba", Gba("BPEF", "POKEMON EMER")); Put("0042 - Pokemon Super Fan Game (Hack) [!].gba", Gba("BPEE", "POKEMON EMER", mark: 1));
        Scan(); Assert.Equal(["Pokemon Super Fan Game", "Pokémon Emerald Imperium", "Pokémon Radical Red", "Pokémon Émeraude"], Titles);
        Assert.Equal(["Pokemon Super Fan Game", "Pokémon Emerald Imperium", "Pokémon Radical Red"], AppState.Games.Where(GameNames.IsHack).Select(g => g.Title).Order(StringComparer.Ordinal));
        Assert.Equal(4, AppState.Games.Select(CoverArt.ThemeOf).Distinct().Count());
    }
    [Fact] public void Un_gros_hack_inconnu_garde_le_nom_de_son_fichier()
    {
        Put("Pokemon Super Fan Game.gba", Gba("BPEE", "POKEMON EMER", 0x2000000)); Scan(); var g = Assert.Single(AppState.Games);
        Assert.Equal("Pokemon Super Fan Game", g.Title); Assert.True(GameNames.IsHack(g)); Assert.Null(GameNames.Known(g));
    }
    [Fact] public void Un_fichier_retire_puis_remis_retrouve_ses_mondes()
    {
        var a = Put("a.gba", Gba("BPRF")); Put("b.gba", Gba("BPGF")); Scan(); var g = AppState.Games.First(x => x.GameCode == "BPRF"); var w = Worlds.Create(g, "Course", new(), RandomizerPlan.Off); w.Saves.Save([1, 2, 3, 4]);
        File.Delete(a); Scan(); Assert.Equal(["Pokémon Vert Feuille"], Titles); Assert.Contains(Worlds.All(), x => x.Name == "Course" && x.Game.Missing); AppState.Load(); Assert.Equal(["Pokémon Vert Feuille"], Titles);
        Put("rangé/autre nom.gba", Gba("BPRF")); Scan(); g = AppState.Games.First(x => x.GameCode == "BPRF"); Assert.False(g.Missing); Assert.Equal([1, 2, 3, 4], new World(g, Assert.Single(g.Runs)).Saves.Load());
    }
    [Fact] public void Un_dossier_debranche_ne_vide_pas_la_bibliotheque()
    {
        Put("a.gba", Gba("BPRF")); Scan(); var away = _roms + "-parti"; Directory.Move(_roms, away);
        try { Assert.Equal(FolderState.Absent, Scan().State); Assert.True(Assert.Single(AppState.Games).Missing); } finally { Directory.Move(away, _roms); }
        Scan(); Assert.False(Assert.Single(AppState.Games).Missing);
    }
    [Fact] public void Une_archive_est_ouverte_et_l_original_ne_bouge_pas()
    {
        var zip = Path.Combine(_roms, "jeu.zip"); using (var z = ZipFile.Open(zip, ZipArchiveMode.Create)) { using var s = z.CreateEntry("Pokemon Rouge Feu (FR).gba").Open(); s.Write(Gba("BPRF")); }
        using (var z = ZipFile.Open(Path.Combine(_roms, "photos.zip"), ZipArchiveMode.Create)) z.CreateEntry("photo.png"); var size = new FileInfo(zip).Length;
        var r = Scan(); Assert.Empty(r.Skipped); var g = Assert.Single(AppState.Games); Assert.Equal(zip, g.Source); Assert.StartsWith(AppState.RomsDir, g.RomPath); Assert.True(File.Exists(g.RomPath)); Assert.Equal(size, new FileInfo(zip).Length);
        File.Delete(zip); Scan(); Assert.Empty(AppState.Games); Assert.False(File.Exists(g.RomPath));   // la copie sortie de l'archive ne reste pas
    }
    [Fact] public void Ce_qui_n_est_pas_un_jeu_est_cite_une_fois_avec_sa_raison()
    {
        Put("Pokemon X (Europe).3ds", new byte[10]); Put("vide.gba", []); Put("abime.nds", new byte[0x4000]); Put("faux.zip", [1, 2, 3, 4]); Put("jeu.7z", [1]); Put("bon.gba", Gba("BPRF"));
        var r = Scan(); Assert.Single(AppState.Games); Assert.Equal(["Pokemon X (Europe).3ds", "abime.nds", "faux.zip", "jeu.7z", "vide.gba"], r.Skipped.Select(s => Path.GetFileName(s.Path)).Order(StringComparer.Ordinal)); Assert.All(r.Skipped, s => Assert.NotEqual("", s.Why)); Assert.Contains("3DS", r.Skipped.Single(s => s.Path.EndsWith(".3ds")).Why);
    }
    [Fact] public void Un_fichier_occupe_ne_fait_pas_disparaitre_son_jeu()
    {
        var a = Put("a.gba", Gba("BPRF")); Scan(); RomFolder.Forget(); File.Delete(Path.Combine(AppState.DataDir, "empreintes.json"));
        using (new FileStream(a, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { var r = Scan(); Assert.True(r.Busy); Assert.Single(r.Skipped); Assert.Single(AppState.Games); }
        Assert.False(Scan().Busy);
    }
    [Fact] public void Un_jeu_masque_ne_revient_pas_tout_seul()
    {
        Put("a.gba", Gba("BPRF")); Scan(); var g = Assert.Single(AppState.Games); Worlds.Create(g, "Course", new(), RandomizerPlan.Off); AppState.Settings.HiddenRoms.Add(g.Sha1); AppState.Remove(g); Scan(); Assert.Empty(AppState.Games);
        AppState.Settings.HiddenRoms.Clear(); Scan(); Assert.Single(Assert.Single(AppState.Games).Runs);
    }
    [Fact] public void Une_copie_melangee_ne_devient_pas_une_carte()
    {
        var a = Put("a.gba", Gba("BPRF")); Scan(); var mix = AppState.AddRom(Put("mix.gba", Gba("BPRF", mark: 3)), "Mélange"); mix.BaseSha1 = AppState.Games.First(g => g.RomPath == a).Sha1; mix.RandomizerJson = "{}"; mix.Source = "";
        Scan(); Assert.Equal(a, Assert.Single(AppState.Games).RomPath); Assert.Equal("", mix.Source);
    }
    [Fact] public void Le_gros_bouton_reprend_la_derniere_partie_du_jeu_melanges_compris()
    {
        Put("a.gba", Gba("BPRF")); Put("b.gba", Gba("BPGF")); Scan(); var g = AppState.Games.First(x => x.GameCode == "BPRF"); var other = AppState.Games.First(x => x.GameCode == "BPGF"); Assert.Null(Worlds.Next(g).Run);   // rien encore : la partie habituelle
        var run = Worlds.Create(g, "Course", new(), RandomizerPlan.Off); Assert.Equal(run.Run, Worlds.Next(g).Run);
        var mix = new GameEntry { Id = "melange", Title = "Mélange", BaseSha1 = g.Sha1, Sha1 = "ff", System = g.System, RomPath = g.RomPath, RandomizerJson = "{}", PlaySeconds = 90, LastPlayed = DateTime.Now }; AppState.Library.Add(mix);
        Assert.Same(mix, Worlds.Next(g).Game); Assert.Contains(Worlds.OfFamily(g), w => w.Game == mix); Assert.DoesNotContain(Worlds.OfFamily(other), w => w.Game == mix); Assert.DoesNotContain(mix, AppState.Games);
    }
    [Fact] public void Une_bibliotheque_d_avant_garde_ses_jeux_et_corrige_les_noms_automatiques()
    {
        var hack = Put("Pokemon Radical Red (v4).gba", Gba("BPRE", "POKEMON FIRE", 0x2000000)); var own = Put("b.gba", Gba("BPEF", "POKEMON EMER")); string J(string s) => System.Text.Json.JsonSerializer.Serialize(s);
        File.WriteAllText(Path.Combine(AppState.DataDir, "reglages.json"), """{"PlayerName":"Lou","Welcomed":true,"Volume":0.3}""");
        File.WriteAllText(Path.Combine(AppState.DataDir, "bibliotheque.json"), $$"""[{"Id":"aaaaaaaaaaaa","Title":"Pokémon Rouge Feu","RomPath":{{J(hack)}},"System":"GameBoyAdvance","GameCode":"BPRE","Sha1":"AA","PlaySeconds":3600,"Badges":3},{"Id":"bbbbbbbbbbbb","Title":"Mon Émeraude à moi","RomPath":{{J(own)}},"System":"GameBoyAdvance","GameCode":"BPEF","Sha1":"BB"}]""");
        AppState.Load(); Assert.Equal("", AppState.Settings.RomFolder); Assert.Equal(0.3, AppState.Settings.Volume); Assert.Equal(["Mon Émeraude à moi", "Pokémon Radical Red"], Titles); Assert.Equal(3, AppState.Games.First(g => g.Sha1 == "AA").Badges);
        Assert.False(RomFolder.Apply(RomFolder.Read(""))); Assert.Equal(2, AppState.Games.Count());   // sans dossier choisi, rien ne bouge
    }
    [Fact] public void Un_jeu_ajoute_a_la_main_survit_au_choix_d_un_dossier()
    {
        var other = Directory.CreateTempSubdirectory("pokecoop-ailleurs"); try
        {
            var a = Path.Combine(other.FullName, "a.gba"); File.WriteAllBytes(a, Gba("BPRF")); AppState.AddRom(a); Put("copie.gba", Gba("BPRF")); Put("b.gba", Gba("BPGF")); Scan(); Assert.Equal(2, AppState.Games.Count()); Assert.Equal(a, AppState.Games.First(g => g.GameCode == "BPRF").RomPath);
            File.Delete(a); Scan(); Assert.EndsWith("copie.gba", AppState.Games.First(g => g.GameCode == "BPRF").RomPath);
        }
        finally { other.Delete(true); }
    }
    [Fact] public void Un_dossier_qui_ne_convient_pas_est_refuse_avec_une_raison()
    {
        Assert.Null(RomFolder.Refuse(_roms)); Assert.NotNull(RomFolder.Refuse(Path.Combine(_roms, "nulle part"))); Assert.NotNull(RomFolder.Refuse(AppState.DataDir)); Assert.NotNull(RomFolder.Refuse(AppState.RomsDir)); Assert.NotNull(RomFolder.Refuse(Path.GetPathRoot(Environment.SystemDirectory)!));
    }
    [Theory] [InlineData("Pokémon Émeraude", "EME")] [InlineData("Pokémon Radical Red", "RR")] [InlineData("Pokémon Noir 2", "N2")] [InlineData("ポケモン", "?")]
    public void Les_initiales_tiennent_sur_l_etiquette(string title, string text) => Assert.Equal(text, CoverArt.Initials(title));
}
