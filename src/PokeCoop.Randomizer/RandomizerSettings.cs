using System.Text.Json;

namespace PokeCoop.Randomizer;

/// <summary>Réglages : clé -> valeur ("true"/"false", nom de choix ou entier).</summary>
public sealed class RandomizerSettings
{
    private readonly Dictionary<string, string> _values;

    public RandomizerSettings() => _values = new(Defaults);

    public static IReadOnlyDictionary<string, string> Defaults { get; } = BuildDefaults();

    public IReadOnlyDictionary<string, string> Values => _values;

    public string this[string key]
    {
        get => _values.TryGetValue(key, out var v) ? v : throw new ArgumentException($"Réglage inconnu : {key}");
        set => Set(key, value);
    }

    public bool Bool(string key) => this[key] == "true";
    public int Int(string key) => int.Parse(this[key], System.Globalization.CultureInfo.InvariantCulture);
    public void Set(string key, bool value) => Set(key, value ? "true" : "false");
    public void Set(string key, int value) => Set(key, value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public void Set(string key, string value)
    {
        if (!Defaults.ContainsKey(key)) throw new ArgumentException($"Réglage inconnu : {key}");
        var field = RandomizerCatalog.Find(key);
        var ok = field?.Kind switch
        {
            FieldKind.Bool => value is "true" or "false",
            FieldKind.Choice => field.Choices.Any(c => c.Value == value),
            FieldKind.Int => int.TryParse(value, out var n) && n >= field.Min && n <= field.Max,
            _ => true,
        };
        // Les valeurs relues d'une chaîne officielle peuvent dépasser les bornes de l'interface.
        if (!ok && !(field!.Kind == FieldKind.Int && int.TryParse(value, out _)))
            throw new ArgumentException($"Valeur invalide pour « {field.Label} » : {value}");
        _values[key] = value;
    }

    public RandomizerSettings Clone()
    {
        var c = new RandomizerSettings();
        foreach (var kv in _values) c._values[kv.Key] = kv.Value;
        return c;
    }

    public string ToJson() => JsonSerializer.Serialize(_values, new JsonSerializerOptions { WriteIndented = true });

    /// <summary>Les clés absentes prennent leur valeur par défaut ; les clés ou valeurs inconnues sont ignorées.</summary>
    public static RandomizerSettings FromJson(string json)
    {
        var s = new RandomizerSettings();
        foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [])
        {
            if (!Defaults.ContainsKey(k) || v is null) continue;
            try { s.Set(k, v); }
            catch (ArgumentException) { }
        }
        return s;
    }

    public string ToUprString() => UprSettingsCodec.Encode(this);
    public static RandomizerSettings FromUprString(string settingsString) => UprSettingsCodec.Decode(settingsString);
    public static RandomizerSettings FromRnqsFile(string path) => UprSettingsCodec.ReadRnqs(path);
    public void ToRnqsFile(string path) => UprSettingsCodec.WriteRnqs(this, path);

    private static Dictionary<string, string> BuildDefaults()
    {
        var d = RandomizerCatalog.Fields.ToDictionary(f => f.Key, f => f.Default);
        foreach (var (k, v) in UprSettingsCodec.HiddenDefaults) d[k] = v;
        return d;
    }
}

public sealed record RandomizerPreset(string Name, string Description, RandomizerSettings Settings);

public static class Presets
{
    /// <summary>Nouvelle copie à chaque appel : l'interface peut la modifier librement.</summary>
    public static IReadOnlyList<RandomizerPreset> All =>
    [
        new("Classique", "Starters, Pokémon sauvages (de force proche, par zone) et dresseurs au hasard.", Make(
            "startersMod=RANDOM_WITH_TWO_EVOLUTIONS", "randomizeWildPokemon=true", "wildPokemonZoneMod=ENCOUNTER_SET",
            "similarStrengthEncounters=true", "trainersMod=RANDOM", "trainersUsePokemonOfSimilarStrength=true",
            "rivalCarriesStarterThroughout=true", "tweak.fastestText=true")),
        new("Chaos total", "Tout est tiré au hasard : espèces, types, talents, évolutions, attaques, objets.", Make(
            "startersMod=COMPLETELY_RANDOM", "randomizeStartersHeldItems=true",
            "randomizeWildPokemon=true", "wildPokemonZoneMod=NONE", "blockWildLegendaries=false", "randomizeWildPokemonHeldItems=true",
            "trainersMod=RANDOM", "trainersBlockLegendaries=false", "randomizeTrainerNames=true", "randomizeTrainerClassNames=true",
            "staticPokemonMod=COMPLETELY_RANDOM", "baseStatisticsMod=RANDOM", "speciesTypesMod=COMPLETELY_RANDOM",
            "abilitiesMod=RANDOMIZE", "evolutionsMod=RANDOM", "movesetsMod=COMPLETELY_RANDOM",
            "randomizeMovePowers=true", "randomizeMoveAccuracies=true", "randomizeMovePPs=true", "randomizeMoveTypes=true",
            "tmsMod=RANDOM", "tmsHmsCompatibilityMod=COMPLETELY_RANDOM", "fullHMCompat=true",
            "moveTutorMovesMod=RANDOM", "moveTutorsCompatibilityMod=COMPLETELY_RANDOM",
            "inGameTradesMod=RANDOMIZE_GIVEN_AND_REQUESTED", "fieldItemsMod=RANDOM", "shopItemsMod=RANDOM",
            "pickupItemsMod=RANDOM", "typeEffectivenessMod=RANDOM", "pokemonPalettesMod=RANDOM", "tweak.fastestText=true")),
        new("Nuzlocke équilibré", "Variété maximale mais sans injustice : force proche, types cohérents, confort de jeu.", Make(
            "startersMod=RANDOM_WITH_TWO_EVOLUTIONS", "startersTypeMod=TRIANGLE", "startersNoLegendaries=true",
            "randomizeWildPokemon=true", "wildPokemonZoneMod=ENCOUNTER_SET", "similarStrengthEncounters=true", "catchEmAllEncounters=true",
            "useMinimumCatchRate=true", "minimumCatchRateLevel=2",
            "trainersMod=KEEP_THEMED", "trainersUsePokemonOfSimilarStrength=true", "rivalCarriesStarterThroughout=true",
            "trainersLevelModifier=10", "staticPokemonMod=SIMILAR_STRENGTH",
            "movesetsMod=RANDOM_PREFER_SAME_TYPE", "movesetsForceGoodDamaging=true", "movesetsGoodDamagingPercent=40",
            "blockBrokenMovesetMoves=true", "changeImpossibleEvolutions=true", "makeEvolutionsEasier=true",
            "fieldItemsMod=SHUFFLE", "fullHMCompat=true", "tweak.fastestText=true", "tweak.runWithoutRunningShoes=true")),
        new("Légendaires contre légendaires",
            "Starters surpuissants (souvent légendaires) et légendaires autorisés partout. L'outil ne sait pas n'utiliser QUE des légendaires.", Make(
            "startersMod=COMPLETELY_RANDOM", "startersBSTMinimum=570",
            "randomizeWildPokemon=true", "wildPokemonZoneMod=ENCOUNTER_SET", "similarStrengthEncounters=true", "blockWildLegendaries=false",
            "trainersMod=RANDOM", "trainersUsePokemonOfSimilarStrength=true", "trainersBlockLegendaries=false",
            "staticPokemonMod=RANDOM_MATCHING", "useMinimumCatchRate=true", "minimumCatchRateLevel=3", "tweak.fastestText=true")),
        new("Rien", "Aucun changement de jeu : le point de départ pour tout choisir soi-même.", Make("changeImpossibleEvolutions=false")),
    ];

    private static RandomizerSettings Make(params string[] pairs)
    {
        var s = new RandomizerSettings();
        foreach (var p in pairs)
        {
            var i = p.IndexOf('=');
            s.Set(p[..i], p[(i + 1)..]);
        }
        return s;
    }
}
