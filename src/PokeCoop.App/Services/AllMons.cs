using System.IO;
using System.Windows;
using PokeCoop.App.Controls;
using PokeCoop.Core.Net;
using PokeCoop.Pokemon.TousPokemon;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Services;

/// <summary>
/// L'option « Pokémon de tous les jeux + type Fée » de Noir 2. La copie se fabrique sur le PC du joueur, avec sa ROM de Noir 2 et sa ROM de Boundless Black 2 ;
/// elle se range, s'efface et se refait comme un jeu mélangé (<see cref="Mixes"/>).
/// </summary>
public static class AllMons
{
    public const string Name = "Pokémon de tous les jeux + type Fée";
    public const string Text = "Les 1025 Pokémon, leurs formes régionales et le type Fée dans Noir 2 : sauvages, starters et dresseurs changent. PokeCoop fabrique une copie, tes ROM ne changent pas. Le choix est définitif pour ce monde.";
    const string Code = "IREO", BoundlessCode = "IMWE";

    /// <summary>L'option n'est montrée que pour Noir 2 en anglais.</summary>
    public static bool Offered(GameEntry? g) => g is { GameCode: Code, Randomized: false };
    /// <summary>La ROM de Boundless reconnue dans la bibliothèque ou dans le dossier de ROM ; null si elle n'y est pas.</summary>
    public static string? Boundless() => Files().FirstOrDefault(f => f.Sha1 == Noir2Etendu.BoundlessSha1 && File.Exists(f.Path)).Path;
    static IEnumerable<(string Path, string Sha1, string Code)> Files() => AppState.Library.Select(g => (g.RomPath, g.Sha1, g.GameCode)).Concat(RomFolder.Last.Found.Select(f => (f.Rom.Path, f.Rom.Sha1, f.Rom.GameCode)));
    /// <summary>Pourquoi l'option ne peut pas servir maintenant ; null : elle peut.</summary>
    /// <param name="g">Null : le jeu n'est pas encore choisi, seule la ROM de Boundless compte.</param>
    public static string? Problem(GameEntry? g)
    {
        if (g != null && g.Sha1 != Noir2Etendu.Noir2Sha1) return g.GameCode == Code ? "Ta ROM de Noir 2 n'est pas celle d'origine : cette option demande la version anglaise, sans modification." : "Cette option existe seulement pour Pokémon Noir 2 en anglais.";
        if (Boundless() != null) return null; if (RomFolder.State == FolderState.Reading) return "PokeCoop lit encore ton dossier de ROM. Attends un instant.";
        return Files().Any(f => f.Code == BoundlessCode && File.Exists(f.Path)) ? "Ta ROM de Pokémon Boundless Black 2 n'est pas la version que PokeCoop connaît." : "Il faut aussi la ROM de Pokémon Boundless Black 2, dans ta bibliothèque ou ton dossier de ROM : PokeCoop y lit les nouveaux Pokémon.";
    }

    /// <summary>L'interrupteur. Grisé avec la raison quand l'option ne peut pas servir ; un choix déjà fait peut toujours se couper.</summary>
    public static UIElement Toggle(GameEntry? g, Func<bool> get, Action<bool> set)
    {
        var why = Problem(g); var b = Ui.Toggle(Name, get, v => { if (!v || Problem(g) == null) set(v); }, (g == null ? "Pour Pokémon Noir 2 en anglais. " : "") + Text);
        if (why == null) return b; b.IsEnabled = get(); if (!b.IsEnabled) b.Opacity = .5; return Ui.V(0, b, Ui.T(why, 17, Ui.Yellow, true).M(12, 0, 12, 6));
    }

    /// <summary>Ce qui a fabriqué la copie d'un jeu. Un autre numéro donnerait peut-être un autre jeu.</summary>
    public static string ToolOf(bool all, string json) => (all ? "tous" + Noir2Etendu.Version : "") + (all && json != "" ? "+" : "") + (json != "" || !all ? RandomizerService.ToolVersion : "");

    /// <summary>Fabrique la copie. Avec un mélange, le mélangeur passe d'abord sur Noir 2, puis la répartition remplace ce qu'il ne sait pas faire avec 1025 espèces.</summary>
    public static async Task<RandomizeResult> Make(GameEntry original, string json, long seed, string output, IProgress<string>? status, IProgress<double>? progress, CancellationToken ct)
    {
        if (Problem(original) is { } why) throw new RandomizerException(why); var boundless = Boundless()!; string? mixed = null, log = null; var trial = output + ".mix.nds";
        try
        {
            if (json != "")
            {
                var tool = await PlaySession.Tool(status, progress, ct); status?.Report("Mélange du jeu…"); var r = await tool.RunAsync(original.RomPath, trial, ForTool(RandomizerSettings.FromJson(json)), seed, status, ct); mixed = r.OutputPath; log = r.LogPath;
            }
            status?.Report("Ajout des Pokémon de tous les jeux…"); var spread = Spread(json == "" ? null : RandomizerSettings.FromJson(json), seed);
            var missing = await Task.Run(() => Noir2Etendu.Build(original.RomPath, boundless, output, mixed: mixed, spread: spread), ct); if (missing.Count > 0) AppState.Log("[tous les Pokémon] sans place : " + string.Join(", ", missing));
            ct.ThrowIfCancellationRequested(); var sha1 = await Task.Run(() => { using var f = File.OpenRead(output); return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(f)).ToLowerInvariant(); }, ct);
            return new(output, null, sha1);
        }
        catch (Exception e) { Erase(output); if (e is InvalidDataException or IOException or UnauthorizedAccessException) throw new RandomizerException(e is InvalidDataException ? e.Message : "Impossible d'écrire la copie du jeu (disque plein, ou fichier ouvert ailleurs ?).", e.ToString(), e); throw; }
        finally { Erase(mixed ?? trial); Erase(log ?? trial + ".log"); }
    }
    static void Erase(string path) { try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[tous les Pokémon] " + e.Message); } }

    /// <summary>Ce que le mélangeur garde : tout, sauf ce que la répartition fait elle-même, et la musique des Pokémon fixes, qui demande du code absent de la copie.</summary>
    internal static RandomizerSettings ForTool(RandomizerSettings s)
    {
        var c = s.Clone(); c["startersMod"] = "UNCHANGED"; c.Set("randomizeWildPokemon", false); c["trainersMod"] = "UNCHANGED"; c.Set("rivalCarriesStarterThroughout", false); c.Set("correctStaticMusic", false); c.Set("tweak.nationalDex", false); return c;
    }

    static readonly string[] Types = ["NORMAL", "FIGHTING", "FLYING", "POISON", "GROUND", "ROCK", "BUG", "GHOST", "STEEL", "FIRE", "WATER", "GRASS", "ELECTRIC", "PSYCHIC", "ICE", "DRAGON", "DARK", "FAIRY"];
    /// <summary>Les réglages du mélange qui ont un sens pour la répartition. Une partie que le joueur n'a pas mélangée garde les règles de départ : les nouveaux Pokémon y viennent quand même.</summary>
    internal static Repartition Spread(RandomizerSettings? s, long seed)
    {
        var r = new Repartition(seed); if (s == null) return r;
        r = r with { Forms = !s.Bool("banIrregularAltFormes"), Without = s.Bool("limitPokemon") ? [.. Enumerable.Range(1, 5).Where(g => !s.Bool($"gen{g}"))] : [] };
        if (s.Bool("randomizeWildPokemon")) r = r with
        {
            WildStrength = s.Bool("similarStrengthEncounters"), Legends = s.Bool("blockWildLegendaries") ? WildLegends.None : WildLegends.Anywhere,
            Scope = s["wildPokemonZoneMod"] switch { "NONE" => WildScope.Slot, "MAP" or "NAMED_LOCATION" => WildScope.Place, "GAME" => WildScope.Game, _ => s.Bool("splitWildZoneByEncounterTypes") || s.Bool("catchEmAllEncounters") ? WildScope.Group : WildScope.Set },
            WildStage = s["wildPokemonEvolutionMod"] switch { "BASIC_ONLY" => StageRule.Basic, "KEEP_STAGE" => StageRule.Same, _ => StageRule.Free }, WildTypes = s["wildPokemonTypeMod"] switch { "RANDOM_THEMES" => WildTypes.Theme, "KEEP_PRIMARY" => WildTypes.Primary, _ => WildTypes.Free },
        };
        if (s["startersMod"] is var starters && starters != "UNCHANGED") r = r with
        {
            Starters = starters switch { "RANDOM_WITH_TWO_EVOLUTIONS" => StarterRule.TwoEvolutions, "RANDOM_BASIC" => StarterRule.Basic, _ => StarterRule.Any }, Chosen = starters == "CUSTOM" ? [s.Int("customStarter1"), s.Int("customStarter2"), s.Int("customStarter3")] : [0, 0, 0],
            StarterTypes = s["startersTypeMod"] switch { "FIRE_WATER_GRASS" => StarterTypes.FireWaterGrass, "TRIANGLE" => StarterTypes.Triangle, "UNIQUE" => StarterTypes.Unique, "SINGLE_TYPE" => StarterTypes.Single, _ => StarterTypes.Free }, StarterType = Array.IndexOf(Types, s["startersSingleType"]),
            StarterOneType = s.Bool("startersNoDualTypes"), StarterLegends = !s.Bool("startersNoLegendaries"), StarterMin = s.Int("startersBSTMinimum"), StarterMax = s.Int("startersBSTMaximum"),
        };
        if (s["trainersMod"] is var teams && teams != "UNCHANGED") r = r with
        {
            TeamStrength = s.Bool("trainersUsePokemonOfSimilarStrength"), TeamLegends = !s.Bool("trainersBlockLegendaries"), RivalKeepsStarter = s.Bool("rivalCarriesStarterThroughout"),
            Teams = teams switch { "KEEP_THEMED" => TeamTypes.Keep, "KEEP_THEME_OR_PRIMARY" => TeamTypes.Primary, "TYPE_THEMED" => TeamTypes.Theme, "TYPE_THEMED_ELITE4_GYMS" => TeamTypes.BossTheme, _ => TeamTypes.Free },
        };
        return r with { Evolved = s.Bool("trainersEvolveTheirPokemon") };
    }
}
