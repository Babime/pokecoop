using System.Runtime.CompilerServices;
using PokeCoop.App.Services;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Tests;

static class Setup
{
    /// <summary>Avant tout le reste : les essais n'ont jamais accès aux vraies parties du joueur.</summary>
    [ModuleInitializer] internal static void Isolate() => Environment.SetEnvironmentVariable("POKECOOP_DATA", Directory.CreateTempSubdirectory("pokecoop-essais").FullName);
}

public sealed class WorldTests : IDisposable
{
    static int _n; readonly string _rom; readonly GameEntry _g;
    public WorldTests()
    {
        Assert.StartsWith(Path.GetTempPath(), AppState.DataDir); AppState.Load(); AppState.Library.Clear(); if (Directory.Exists(Path.Combine(AppState.DataDir, "Parties"))) Directory.Delete(Path.Combine(AppState.DataDir, "Parties"), true);
        _rom = Path.Combine(AppState.DataDir, $"rom{++_n}.gba"); var d = new byte[0x200]; d[0xB2] = 0x96; d[0x1F0] = (byte)_n; File.WriteAllBytes(_rom, d); _g = AppState.AddRom(_rom);
    }
    public void Dispose() => File.Delete(_rom);
    static void Save(World w, byte v) { w.Saves.Save([v, 1, 2, 3]); File.WriteAllText(w.Saves.ResumePath("mgba"), "reprise" + v); File.WriteAllText(w.Saves.StatePath("mgba", 1), "etat"); w.Saves.Backup(); }
    World Make(string name, GamePreset? p = null) => Worlds.Create(_g, name, p ?? new(), RandomizerPlan.Off);
    static byte First(World w) => w.Saves.Load()![0];

    [Fact] public void Un_monde_cree_a_sa_sauvegarde_et_sa_configuration()
    {
        var p = new GamePreset { Rules = new(ChallengeMode.Nuzlocke, Lives: 5), Speed = SpeedRule.Off, TopSpeed = 2, Mix = Presets.All[1].Settings }; var plan = new RandomizerPlan(true, false, 42, p.Mix.ToJson());
        var w = Worlds.Create(_g, "Mon monde", p, plan); AppState.Load(); var again = Assert.Single(Worlds.All()); Assert.Equal("Mon monde", again.Name); Assert.True(again.HasOwnSave); Assert.NotEqual(AppState.Saves(_g).Directory, again.Saves.Directory);
        var back = again.ToPreset(); Assert.Equal(p.Rules, back.Rules); Assert.Equal(SpeedRule.Off, back.Speed); Assert.False(back.SameMixForAll); Assert.Null(back.Seed); Assert.Equal(p.Mix.Values.OrderBy(k => k.Key), back.Mix!.Values.OrderBy(k => k.Key));
        Assert.Equal(p.Rules, GamePreset.FromJson(AppState.Settings.LastWorld).Rules);
    }
    [Fact] public void Un_monde_garde_le_MultiXP_choisi_par_l_hote()
    {
        var info = new RoomInfo("Salon", RoomMode.SharedWorld, RoomAccess.Invite, "Jeu", "IREO", _g.Sha1, "NintendoDS", RandomizerPlan.Off, new(), RunId: Guid.NewGuid().ToString("N"), MultiXp: 75);
        var run = PlaySession.RunOf(_g, info)!; Assert.Equal(75, run.MultiXp); _g.Runs.Add(run); AppState.SaveLibrary(); AppState.Load(); var g = AppState.Library.Single(x => x.Sha1 == _g.Sha1); Assert.Equal(75, Assert.Single(g.Runs).MultiXp);
        Assert.Equal(-1, PlaySession.RunOf(g, info with { MultiXp = -1 })!.MultiXp); Assert.Equal(-1, new RunEntry().MultiXp); // un monde créé avant ce réglage
    }
    [Theory] [InlineData(0, 0)] [InlineData(50, 50)] [InlineData(100, 100)] [InlineData(-1, null)] [InlineData(30, null)] [InlineData(5000, null)]
    public void Une_part_commune_impossible_est_ignoree(int received, int? kept) => Assert.Equal(kept, PlaySession.CommonShare(received));
    [Fact] public void Supprimer_un_monde_emporte_sa_sauvegarde_et_rien_d_autre()
    {
        var a = Make("A"); var b = Make("B"); var main = new World(_g, null); Save(a, 1); Save(b, 2); Save(main, 3); File.WriteAllText(Path.Combine(AppState.RunDir(_g, a.Run!), "defi.json"), "tableau"); a.Run!.Party.Add(new(1, 25, 25, "Pikachu", "Pika", 12, 30, 30, "", 0, false, false, false, false, 0, ["Électrik"]));
        var t = Worlds.Delete(a); Assert.Null(a.Saves.Load()); Assert.Equal(2, First(b)); Assert.Equal(3, First(main)); AppState.Load(); Assert.Equal(2, Worlds.All().Count); Assert.DoesNotContain(Worlds.All(), w => w.Name == "A");
        Assert.True(File.Exists(Path.Combine(t.Dir, "Sauvegarde", "partie.sav"))); Assert.True(File.Exists(Path.Combine(t.Dir, "Sauvegarde", "reprise.mgba.state")));

        var back = Worlds.Restore(Assert.Single(Worlds.Trash())); Assert.Equal("A", back.Name); Assert.Equal(1, First(back)); Assert.Single(back.Saves.Backups()); Assert.Equal("tableau", File.ReadAllText(Path.Combine(AppState.RunDir(back.Game, back.Run!), "defi.json"))); Assert.Equal("Pika", Assert.Single(back.Party).Nickname);
        Assert.Empty(Worlds.Trash()); Assert.False(Directory.Exists(t.Dir)); AppState.Load(); Assert.Equal(3, Worlds.All().Count);
    }
    [Fact] public void Supprimer_la_partie_habituelle_emporte_aussi_les_courses_jouees_dessus()
    {
        var own = Make("À part"); Save(own, 9); var main = new World(_g, null); Save(main, 1); _g.PlaySeconds = 500; _g.Badges = 3; _g.WorldName = "Vieille partie"; _g.Challenge = new(ChallengeMode.Nuzlocke); File.WriteAllText(PlaySession.ChallengeFile(_g), "tableau"); File.WriteAllText(AppState.CoverPath(_g), "image");
        var shared = new RunEntry { Id = Guid.NewGuid().ToString("N"), Name = "Entre amis" }; _g.Runs.Add(shared); Directory.CreateDirectory(AppState.RunDir(_g, shared)); File.WriteAllText(Path.Combine(AppState.RunDir(_g, shared), "defi.json"), "liens"); AppState.SaveLibrary();
        Worlds.Delete(main); Assert.Equal("À part", Assert.Single(Worlds.All()).Name); Assert.Equal(9, First(own)); Assert.Null(main.Saves.Load()); Assert.Equal(0, _g.PlaySeconds); Assert.Null(_g.Challenge); Assert.Equal("", _g.WorldName); Assert.False(File.Exists(PlaySession.ChallengeFile(_g)));

        var back = Worlds.Restore(Assert.Single(Worlds.Trash())); Assert.Equal("Vieille partie", back.Name); Assert.Equal(1, First(back)); Assert.Equal(3, _g.Badges); Assert.Equal(500, _g.PlaySeconds); Assert.Equal(ChallengeMode.Nuzlocke, _g.Challenge!.Mode); Assert.Equal("tableau", File.ReadAllText(PlaySession.ChallengeFile(_g))); Assert.Equal(3, Worlds.All().Count); Assert.Equal("liens", File.ReadAllText(Path.Combine(AppState.RunDir(_g, _g.Runs[^1]), "defi.json")));
    }
    [Fact] public void Un_fichier_bloque_annule_toute_la_suppression()
    {
        var main = new World(_g, null); Save(main, 1); File.WriteAllText(AppState.CoverPath(_g), "image"); _g.Badges = 4;
        using (File.Open(AppState.CoverPath(_g), FileMode.Open, FileAccess.Read, FileShare.None)) Assert.Contains("Rien n'a changé", Assert.Throws<IOException>(() => Worlds.Delete(main)).Message);
        Assert.Equal(1, First(main)); Assert.Equal(4, _g.Badges); Assert.Single(Worlds.All()); Assert.Empty(Worlds.Trash());
    }
    [Fact] public void Une_recuperation_ne_remplace_jamais_une_partie_existante()
    {
        var main = new World(_g, null); Save(main, 1); Worlds.Delete(main); Save(main, 2); var t = Assert.Single(Worlds.Trash()); Assert.Throws<InvalidOperationException>(() => Worlds.Restore(t)); Assert.Equal(2, First(main));
        Worlds.Delete(main); Assert.Equal(2, Worlds.Trash().Count); Worlds.Restore(Worlds.Trash().First(x => x.Dir == t.Dir)); Assert.Equal(1, First(main));
    }
    [Fact] public void Une_course_sans_sauvegarde_a_elle_laisse_la_partie_habituelle()
    {
        var main = new World(_g, null); Save(main, 1); var r = new RunEntry { Id = Guid.NewGuid().ToString("N"), Name = "Course" }; _g.Runs.Add(r); Worlds.Delete(new(_g, r)); Assert.Equal(1, First(main)); Assert.Single(Worlds.All()); Assert.Equal("Course", Worlds.Restore(Assert.Single(Worlds.Trash())).Name);
    }

    [Fact] public void Un_monde_avec_des_amis_represente_sa_sauvegarde_habituelle_une_seule_fois()
    {
        var main = new World(_g, null); Save(main, 1);
        var run = new RunEntry { Id = Guid.NewGuid().ToString("N"), Name = "Course", HostName = "Ami" };
        _g.Runs.Add(run);
        var own = Make("À part"); Save(own, 2);

        var worlds = Worlds.All();
        Assert.Equal(2, worlds.Count);
        Assert.Equal(1, First(Assert.Single(worlds.Where(w => w.Run?.Id == run.Id))));
        Assert.Equal(2, First(Assert.Single(worlds.Where(w => w.Run?.Id == own.Run!.Id))));

        Worlds.Delete(new(_g, run));
        Assert.Equal(1, First(Assert.Single(Worlds.All().Where(w => w.Run == null))));
    }
    [Fact] public void Retirer_puis_remettre_un_jeu_ramene_ses_mondes()
    {
        var w = Make("Durable"); Save(w, 7); AppState.Remove(_g); Assert.Empty(Worlds.All()); AppState.AddRom(_rom); Assert.Equal(7, First(Assert.Single(Worlds.All())));
    }
    /// <summary>Bibliothèque écrite par la version d'avant : aucun champ nouveau.</summary>
    [Fact] public void Une_ancienne_bibliotheque_reste_lisible()
    {
        var id = Guid.NewGuid().ToString("N"); File.WriteAllText(Path.Combine(AppState.DataDir, "bibliotheque.json"), $$"""[{"Id":"{{_g.Id}}","Title":"Vieux jeu","RomPath":{{System.Text.Json.JsonSerializer.Serialize(_rom)}},"System":"GameBoyAdvance","Sha1":"{{_g.Sha1}}","PlaySeconds":7200,"Badges":2,"Runs":[{"Id":"{{id}}","Name":"Ancienne course","HostName":"Ami","OwnSave":true,"Rules":{"Mode":"Nuzlocke"},"Speed":"Vote","TopSpeed":3}]}]""");
        AppState.Load(); var l = Worlds.All(); Assert.Equal(["Ancienne course", "Vieux jeu"], l.Select(w => w.Name).Order()); Assert.Equal(ChallengeMode.Nuzlocke, l.First(w => w.Run != null).Rules.Mode); Assert.Equal("2 h 00", l.First(w => w.Run == null).PlayTimeText);
    }
    [Fact] public void Continuer_prend_le_dernier_monde_joue()
    {
        Assert.Null(Worlds.Last()); var a = Make("A"); var b = Make("B"); Assert.NotNull(Worlds.Last()); a.Run!.LastPlayed = DateTime.Now.AddDays(-1); Assert.Equal("A", Worlds.Last()!.Name); b.Run!.LastPlayed = DateTime.Now; Assert.Equal("B", Worlds.Last()!.Name);
        Worlds.Rename(b, "  Nouveau\nnom "); Assert.Equal("Nouveaunom", b.Name); Worlds.Rename(b, " "); Assert.Equal("Nouveaunom", b.Name);
    }
}
