using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Storage;
using PokeCoop.Pokemon;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Services;

/// <summary>Un preset refusé. Le message est écrit pour le joueur.</summary>
public sealed class PresetException(string message) : Exception(message);

/// <summary>Toute la configuration d'une partie, réutilisable d'un monde à l'autre et échangeable par fichier.
/// Il ne contient ni ROM, ni sauvegarde, ni chemin, ni nom de joueur.</summary>
public sealed record GamePreset
{
    public const string Format = "pokecoop-preset", Extension = ".pokepreset"; public const int Version = 1, MaxName = 40, MaxText = 200; const int MaxBytes = 256 * 1024;
    public string Name { get; init; } = "Mon preset";
    public string Text { get; init; } = "";
    /// <summary>Réglages du mélange ; null : jeu d'origine.</summary>
    public RandomizerSettings? Mix { get; init; }
    /// <summary>Pokémon de tous les jeux et type Fée, dans Noir 2 seulement.</summary>
    public bool AllMons { get; init; }
    public bool SameMixForAll { get; init; } = true;
    /// <summary>Graine imposée ; null : une nouvelle à chaque monde.</summary>
    public long? Seed { get; init; }
    public ChallengeRules Rules { get; init; } = new();
    /// <summary>Accéléré quand le monde est ouvert à des amis.</summary>
    public SpeedRule Speed { get; init; } = SpeedRule.Vote;
    public int TopSpeed { get; init; } = 3;
    public bool SameSpeed { get; init; }

    static readonly JsonSerializerOptions Strict = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, Converters = { new JsonStringEnumConverter(null, false) }, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    sealed record MixPart(bool SameForAll, long? Seed, SortedDictionary<string, string> Settings);
    /// <summary>« Same » n'est écrit que s'il sert : les autres presets restent lisibles par les versions plus anciennes.</summary>
    sealed record SpeedPart(SpeedRule Rule, int Top, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Same = false);
    /// <summary>Même principe pour « AllPokemon » ; un preset qui s'en sert est refusé par les versions plus anciennes, qui donneraient un autre jeu. AllSeed : la graine d'un monde sans autre mélange.</summary>
    sealed record FilePart(string Format, int Version, string Name, string Description, ChallengeRules Challenge, MixPart? Randomizer, SpeedPart Speed, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] AllPart? AllPokemon = null);
    sealed record AllPart(bool SameForAll, long? Seed);

    /// <summary>Le nom de ROM caché dans les réglages du randomizer vient parfois d'un fichier .rnqs : il ne sort jamais d'ici.</summary>
    static RandomizerSettings Anonymous(RandomizerSettings s) { var c = s.Clone(); c["romName"] = RandomizerSettings.Defaults["romName"]; return c; }

    public string ToJson() => JsonSerializer.Serialize(new FilePart(Format, Version, Clean(Name, MaxName, "Preset"), Clean(Text, MaxText, ""), Rules,
        Mix == null ? null : new(SameMixForAll, Seed, new(Anonymous(Mix).Values.ToDictionary(), StringComparer.Ordinal)), new(Speed, TopSpeed, SameSpeed), AllMons ? new(SameMixForAll, Seed) : null), Strict);

    /// <summary>Lit un preset et vérifie tout. Rien n'est deviné : une valeur inconnue fait refuser le fichier. Seuls les réglages absents prennent leur valeur de départ, et c'est signalé.</summary>
    public static GamePreset FromJson(string json, List<string>? notes = null)
    {
        JsonElement root;
        try { using var d = JsonDocument.Parse(json); root = d.RootElement.Clone(); }
        catch (JsonException) { throw new PresetException("Ce fichier est abîmé ou incomplet : son contenu ne peut pas être lu."); }
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var f) || f.ValueKind != JsonValueKind.String || f.GetString() != Format) throw new PresetException("Ce fichier n'est pas un preset PokeCoop.");
        if (!root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version < 1) throw new PresetException("Ce preset est incomplet : sa version n'est pas indiquée.");
        if (version > Version) throw new PresetException($"Ce preset vient d'une version plus récente de PokeCoop (format {version}, ici {Version}). Mets PokeCoop à jour pour l'utiliser.");
        foreach (var (key, what) in new[] { ("name", "son nom"), ("challenge", "les règles du défi"), ("randomizer", "les réglages du randomizer"), ("speed", "le réglage de vitesse") }) if (!root.TryGetProperty(key, out _)) throw new PresetException($"Ce preset est incomplet : il manque {what}.");
        FilePart p;
        try { p = root.Deserialize<FilePart>(Strict)!; }
        catch (JsonException e) { throw new PresetException($"Ce preset contient un réglage inconnu ou une valeur impossible{(e.Path is { Length: > 2 } path ? $" (« {path[2..]} »)" : "")}. Il vient peut-être d'une autre version de PokeCoop."); }
        if (string.IsNullOrWhiteSpace(p.Name)) throw new PresetException("Ce preset est incomplet : il manque son nom.");
        if (p.Challenge == null || p.Speed == null) throw new PresetException("Ce preset est incomplet : une partie des réglages est vide.");
        Check(p.Challenge); if (!Enum.IsDefined(p.Speed.Rule) || p.Speed.Top is < 2 or > 4) throw Bad("vitesse la plus haute", p.Speed.Top);
        RandomizerSettings? mix = null;
        if (p.Randomizer is { } m)
        {
            if (m.Settings == null) throw new PresetException("Ce preset est incomplet : il manque les réglages du randomizer.");
            mix = new();
            foreach (var (k, value) in m.Settings) try { mix.Set(k, value ?? ""); } catch (ArgumentException e) { throw new PresetException($"Ce preset ne peut pas être utilisé. {e.Message}. Il vient peut-être d'une autre version de PokeCoop."); }
            mix = Anonymous(mix); int absent = RandomizerSettings.Defaults.Keys.Count(k => !m.Settings.ContainsKey(k)); if (absent > 0) notes?.Add($"{absent} réglage{(absent > 1 ? "s" : "")} du randomizer absent{(absent > 1 ? "s" : "")} du fichier : valeur de départ gardée.");
        }
        return new() { Name = Clean(p.Name, MaxName, "Preset"), Text = Clean(p.Description, MaxText, ""), Rules = p.Challenge, Mix = mix, AllMons = p.AllPokemon != null, SameMixForAll = p.Randomizer?.SameForAll ?? p.AllPokemon?.SameForAll ?? true, Seed = p.Randomizer?.Seed ?? p.AllPokemon?.Seed, Speed = p.Speed.Rule, TopSpeed = p.Speed.Top, SameSpeed = p.Speed.Same };
    }
    static PresetException Bad(string what, object? value) => new($"Ce preset contient une valeur impossible ({what} : {value}).");
    static void Check(ChallengeRules r)
    {
        if (r.Lives is < 0 or > 99) throw Bad("vies", r.Lives);
        if (r.LevelCaps == null || r.LevelCaps is not ("" or LevelCaps.Auto) && LevelCaps.Parse(r.LevelCaps) == null) throw Bad("limite de niveau", r.LevelCaps);
        if (r.OnlyType == null || r.OnlyType != "" && !ChallengeEngine.TypeNames.Contains(r.OnlyType)) throw Bad("type autorisé", r.OnlyType);
    }

    /// <summary>Un preset PokeCoop, ou un fichier .rnqs d'Universal Pokémon Randomizer (réglages du mélange seulement).</summary>
    public static GamePreset FromFile(string path, List<string>? notes = null)
    {
        try
        {
            if (Path.GetExtension(path).Equals(".rnqs", StringComparison.OrdinalIgnoreCase)) return new() { Name = Clean(Path.GetFileNameWithoutExtension(path), MaxName, "Mélange"), Mix = Anonymous(RandomizerSettings.FromRnqsFile(path)) };
            if (new FileInfo(path).Length is 0 or > MaxBytes) throw new PresetException("Ce fichier est vide ou trop gros pour être un preset."); return FromJson(File.ReadAllText(path), notes);
        }
        catch (RandomizerException e) { throw new PresetException(e.Message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new PresetException("Ce fichier ne peut pas être lu : " + e.Message); }
    }
    public static string Clean(string? s, int max, string fallback) { var t = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); if (t.Length > max) t = t[..(char.IsHighSurrogate(t[max - 1]) ? max - 1 : max)].Trim(); return t == "" ? fallback : t; }
}

/// <summary>Un preset du joueur et son fichier.</summary>
public sealed record StoredPreset(string Path, GamePreset Preset);

/// <summary>Les presets du joueur : un fichier chacun, au même format que l'export.</summary>
public sealed class PresetStore(string directory)
{
    /// <summary>Un fichier illisible est ignoré et signalé : il n'empêche pas de voir les autres.</summary>
    public IReadOnlyList<StoredPreset> List(List<string>? broken = null)
    {
        var l = new List<StoredPreset>(); if (!Directory.Exists(directory)) return l;
        foreach (var f in Directory.GetFiles(directory, "*" + GamePreset.Extension)) try { l.Add(new(f, GamePreset.FromFile(f))); } catch (PresetException e) { broken?.Add($"{Path.GetFileName(f)} : {e.Message}"); }
        return [.. l.OrderBy(p => p.Preset.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
    /// <summary>Ajoute un preset. Un nom déjà pris reçoit un numéro : aucun preset n'est remplacé en silence.</summary>
    public StoredPreset Add(GamePreset p)
    {
        var s = new StoredPreset(Path.Combine(directory, Guid.NewGuid().ToString("N") + GamePreset.Extension), p with { Name = Free(p.Name, null) }); AtomicFile.WriteText(s.Path, s.Preset.ToJson()); return s;
    }
    public StoredPreset Update(StoredPreset old, GamePreset p) { var s = old with { Preset = p with { Name = Free(p.Name, old.Path) } }; AtomicFile.WriteText(s.Path, s.Preset.ToJson()); return s; }
    /// <summary>Le fichier part dans « Supprimés » : il peut être réimporté.</summary>
    public void Remove(StoredPreset p) { var bin = Path.Combine(directory, "Supprimés"); Directory.CreateDirectory(bin); File.Move(p.Path, Path.Combine(bin, Path.GetFileName(p.Path)), true); }
    string Free(string name, string? except)
    {
        name = GamePreset.Clean(name, GamePreset.MaxName, "Preset"); var used = List().Where(p => p.Path != except).Select(p => p.Preset.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase); if (!used.Contains(name)) return name;
        for (int i = 2; ; i++) { var end = $" ({i})"; var n = GamePreset.Clean(name, GamePreset.MaxName - end.Length, "Preset") + end; if (!used.Contains(n)) return n; }
    }
}

/// <summary>Points de départ fournis par PokeCoop : les défis connus, avec leur mélange quand ils en ont un.</summary>
public static class GameModels
{
    static RandomizerSettings Mix(string name) => Presets.All.First(p => p.Name == name).Settings;
    public static IReadOnlyList<GamePreset> All =>
    [
        .. ChallengePresets.All.Select(c => new GamePreset { Name = c.Name, Text = c.Text, Rules = c.Rules }),
        new() { Name = "Randomlocke", Text = "Un Nuzlocke dans un jeu mélangé, sans injustice.", Rules = new(ChallengeMode.Nuzlocke), Mix = Mix("Nuzlocke équilibré") },
        new() { Name = "Légendlocke", Text = "Un Nuzlocke où les légendaires apparaissent partout, chez toi comme en face.", Rules = new(ChallengeMode.Nuzlocke), Mix = Mix("Légendaires contre légendaires") },
        new() { Name = Mono, Text = "Un Nuzlocke avec un seul type de Pokémon, choisi par toi ou tiré au sort.", Rules = new(ChallengeMode.Nuzlocke) },
    ];
    /// <summary>Le type est demandé au moment de choisir ce modèle.</summary>
    public const string Mono = "Monolocke";
    /// <summary>Règles qui n'ont de sens qu'à plusieurs.</summary>
    public static bool ForFriends(ChallengeRules r) => r is { Mode: ChallengeMode.SoulLink } or { GymDuels: true };
}
