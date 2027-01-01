using System.Text.Json.Nodes;
using PokeCoop.App.Services;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Tests;

public sealed class PresetTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("pokecoop-presets").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    string PathOf(string name) => Path.Combine(_dir, name);

    static GamePreset Full()
    {
        var mix = Presets.All.First(p => p.Name == "Chaos total").Settings; mix["customStarter1"] = "25";
        return new() { Name = "Course « é » n°1", Text = "Pour l'été", Mix = mix, SameMixForAll = false, Seed = 281474976710655, Speed = SpeedRule.Direct, TopSpeed = 4,
            Rules = new(ChallengeMode.SoulLink, LinkBy.Order, TypeClause.NoSharedType, false, false, false, false, true, 7, LivesScope.WholeTeam, "14, 22, 26", true, "Eau", true, true) };
    }
    static void Same(GamePreset a, GamePreset b)
    {
        Assert.Equal(a with { Mix = null }, b with { Mix = null }); Assert.Equal(a.Mix == null, b.Mix == null); if (a.Mix != null) Assert.Equal(a.Mix.Values.OrderBy(k => k.Key), b.Mix!.Values.OrderBy(k => k.Key));
    }

    [Fact] public void Un_aller_retour_par_fichier_garde_tout()
    {
        var f = PathOf("a.pokepreset"); File.WriteAllText(f, Full().ToJson()); var notes = new List<string>(); Same(Full(), GamePreset.FromFile(f, notes)); Assert.Empty(notes);
    }
    [Fact] public void La_vitesse_commune_se_garde_et_ne_gene_pas_les_versions_plus_anciennes()
    {
        var p = new GamePreset { Name = "Ensemble", SameSpeed = true }; Assert.True(GamePreset.FromJson(p.ToJson()).SameSpeed); Assert.DoesNotContain("\"same\"", (p with { SameSpeed = false }).ToJson()); Assert.False(GamePreset.FromJson((p with { SameSpeed = false }).ToJson()).SameSpeed);
    }
    [Theory, InlineData(1, 1, 0, null), InlineData(3, 2.5, 2.5, "×2,5 · à ton rythme", ""), InlineData(3, 3, 0, "×3"), InlineData(3, 3, 2.98, "×3"), InlineData(3, 3, 2.4, "×3 · réel ×2,4"), InlineData(3, 2.5, 2.5, "×2,5 · au rythme de Ben"), InlineData(3, 2.5, 2, "×2,5 · réel ×2,0 · au rythme de Ben")]
    public void L_ecran_montre_la_vitesse_vraiment_tenue(double wanted, double aimed, double real, string? text, string slowest = "Ben")
    {
        var old = System.Globalization.CultureInfo.CurrentCulture; System.Globalization.CultureInfo.CurrentCulture = new("fr-FR"); try { Assert.Equal(text, PokeCoop.App.Views.PlayView.PaceText(new(wanted, aimed, real, real), slowest)); } finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }
    [Fact] public void Un_preset_sans_melange_reste_sans_melange() { var p = new GamePreset { Name = "Simple", Rules = new(ChallengeMode.Nuzlocke) }; Same(p, GamePreset.FromJson(p.ToJson())); }
    [Fact] public void Tous_les_modeles_fournis_se_relisent() { foreach (var m in GameModels.All) Same(m, GamePreset.FromJson(m.ToJson())); }

    /// <summary>Les fichiers .rnqs portent le nom de la ROM : il ne doit pas suivre dans un preset partagé.</summary>
    [Fact] public void Le_nom_de_rom_ne_sort_pas()
    {
        var mix = new RandomizerSettings(); mix["romName"] = "C:/Users/moi/secret"; Assert.DoesNotContain("secret", new GamePreset { Mix = mix }.ToJson());
        var f = PathOf("reglages.rnqs"); mix["romName"] = "secret"; mix.ToRnqsFile(f); var p = GamePreset.FromFile(f); Assert.NotEqual("secret", p.Mix!["romName"]); Assert.Equal("reglages", p.Name);
    }
    [Fact] public void Le_fichier_ne_contient_que_les_champs_prevus()
    {
        var o = JsonNode.Parse(Full().ToJson())!.AsObject(); Assert.Equal(["challenge", "description", "format", "name", "randomizer", "speed", "version"], o.Select(k => k.Key).Order());
    }
    [Fact] public void Les_Pokemon_de_tous_les_jeux_suivent_dans_un_preset_sans_toucher_aux_anciens()
    {
        var p = new GamePreset { Name = "Tous", AllMons = true }; Same(p, GamePreset.FromJson(p.ToJson())); var full = Full() with { AllMons = true }; Same(full, GamePreset.FromJson(full.ToJson()));
        var fixedSeed = p with { Seed = 7, SameMixForAll = false }; Same(fixedSeed, GamePreset.FromJson(fixedSeed.ToJson()));
        Assert.DoesNotContain("allPokemon", Full().ToJson()); Assert.False(GamePreset.FromJson(Full().ToJson()).AllMons);
    }
    [Fact] public void Un_rnqs_ecrit_se_relit()
    {
        var f = PathOf("m.rnqs"); var mix = Presets.All[1].Settings; mix.ToRnqsFile(f); var back = RandomizerSettings.FromRnqsFile(f); Assert.Equal(mix.Values.OrderBy(k => k.Key), back.Values.OrderBy(k => k.Key));
    }

    static string Edit(Action<JsonObject> a) { var o = JsonNode.Parse(Full().ToJson())!.AsObject(); a(o); return o.ToJsonString(); }
    public static IEnumerable<object[]> Invalid()
    {
        var whole = Full().ToJson();
        yield return ["", "abîmé"]; yield return [whole[..(whole.Length / 2)], "abîmé"]; yield return ["PK\u0003\u0004", "abîmé"];
        yield return ["[]", "n'est pas un preset"]; yield return ["{}", "n'est pas un preset"]; yield return ["{\"format\":3}", "n'est pas un preset"]; yield return ["null", "n'est pas un preset"];
        yield return [Edit(o => o.Remove("version")), "incomplet"]; yield return [Edit(o => o["version"] = 2), "plus récente"]; yield return [Edit(o => o["version"] = "1"), "incomplet"]; yield return [Edit(o => o["version"] = 0), "incomplet"];
        foreach (var k in new[] { "name", "challenge", "randomizer", "speed" }) yield return [Edit(o => o.Remove(k)), "incomplet"];
        yield return [Edit(o => o["name"] = null), "incomplet"]; yield return [Edit(o => o["name"] = "  "), "incomplet"]; yield return [Edit(o => o["challenge"] = null), "incomplet"]; yield return [Edit(o => o["speed"] = null), "incomplet"];
        yield return [Edit(o => o["randomizer"]!.AsObject().Remove("settings")), "incomplet"];
        yield return [Edit(o => o["challenge"]!["mode"] = "Inconnu"), "inconnu"]; yield return [Edit(o => o["challenge"]!["mode"] = 1), "inconnu"]; yield return [Edit(o => o["challenge"]!["regleFuture"] = true), "inconnu"]; yield return [Edit(o => o["romPath"] = "C:/x.gba"), "inconnu"];
        yield return [Edit(o => o["challenge"]!["lives"] = 500), "vies"]; yield return [Edit(o => o["challenge"]!["levelCaps"] = "abc"), "limite de niveau"]; yield return [Edit(o => o["challenge"]!["levelCaps"] = null), "limite de niveau"]; yield return [Edit(o => o["challenge"]!["onlyType"] = "Plastique"), "type"];
        yield return [Edit(o => o["speed"]!["top"] = 99), "vitesse"];
        yield return [Edit(o => o["randomizer"]!["settings"]!["reglageFutur"] = "true"), "reglageFutur"]; yield return [Edit(o => o["randomizer"]!["settings"]!["startersMod"] = "NIMPORTE"), "NIMPORTE"]; yield return [Edit(o => o["randomizer"]!["settings"]!["startersMod"] = null), "ne peut pas être utilisé"];
    }
    [Theory, MemberData(nameof(Invalid))] public void Un_fichier_invalide_est_refuse_avec_un_message_clair(string json, string message)
    {
        var e = Assert.Throws<PresetException>(() => GamePreset.FromJson(json)); Assert.Contains(message, e.Message, StringComparison.OrdinalIgnoreCase);
        var f = PathOf("x.pokepreset"); File.WriteAllText(f, json); Assert.Throws<PresetException>(() => GamePreset.FromFile(f));
    }
    [Fact] public void Un_reglage_de_melange_absent_garde_sa_valeur_de_depart_et_c_est_dit()
    {
        var notes = new List<string>(); var p = GamePreset.FromJson(Edit(o => o["randomizer"]!["settings"]!.AsObject().Remove("startersMod")), notes); Assert.Equal(RandomizerSettings.Defaults["startersMod"], p.Mix!["startersMod"]); Assert.Contains("1 réglage", Assert.Single(notes));
    }
    [Fact] public void Un_fichier_enorme_absent_ou_rnqs_abime_est_refuse()
    {
        var f = PathOf("gros.pokepreset"); File.WriteAllBytes(f, new byte[300_000]); Assert.Throws<PresetException>(() => GamePreset.FromFile(f)); Assert.Throws<PresetException>(() => GamePreset.FromFile(PathOf("absent.pokepreset")));
        var r = PathOf("casse.rnqs"); File.WriteAllBytes(r, new byte[40]); Assert.Throws<PresetException>(() => GamePreset.FromFile(r));
    }

    [Fact] public void La_reserve_ajoute_renomme_et_retire_sans_rien_ecraser()
    {
        var s = new PresetStore(_dir); Assert.Empty(s.List()); var a = s.Add(Full() with { Name = "Test" }); var b = s.Add(Full() with { Name = "test" }); Assert.Equal("test (2)", b.Preset.Name); Assert.Equal(2, s.List().Count);
        b = s.Update(b, b.Preset with { Name = "Test" }); Assert.Equal("Test (2)", b.Preset.Name); a = s.Update(a, a.Preset with { TopSpeed = 2 }); Assert.Equal("Test", a.Preset.Name); Assert.Equal(2, s.List().First(p => p.Path == a.Path).Preset.TopSpeed);
        s.Remove(a); Assert.Equal(b.Path, Assert.Single(s.List()).Path); Assert.True(File.Exists(Path.Combine(_dir, "Supprimés", Path.GetFileName(a.Path))));
        s.Add(Full() with { Name = "CON" }); s.Add(Full() with { Name = "a/b:c?" }); s.Add(Full() with { Name = new string('x', 90) }); Assert.All(s.List(), p => Assert.True(p.Preset.Name.Length <= GamePreset.MaxName)); Assert.Equal(4, s.List().Count);
    }
    [Fact] public void Un_preset_casse_n_empeche_pas_de_voir_les_autres()
    {
        var s = new PresetStore(_dir); s.Add(Full()); File.WriteAllText(PathOf("casse.pokepreset"), "{"); var broken = new List<string>(); Assert.Single(s.List(broken)); Assert.Contains("casse.pokepreset", Assert.Single(broken));
    }
}
