using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Core.Pokemon;

// Contrats entre le suivi de partie (PokeCoop.Pokemon), le réseau et l'interface.
// Tout doit être sérialisable en JSON avec System.Text.Json.

public enum Facing : byte { Down, Up, Left, Right }

/// <summary>Position sur la carte. World identifie la région : deux joueurs ne se voient que si World est identique
/// (ex. "kanto-gen3" pour Rouge Feu/Vert Feuille et leurs hacks de même carte, "sinnoh").</summary>
public sealed record MapPosition(string World, int MapGroup, int MapId, float X, float Y, Facing Facing, bool Moving, int ZoneId, string ZoneName);

public sealed record PartyMon(
    uint Key,              // valeur de personnalité (PID) : identifie un Pokémon précis
    ushort Species,        // numéro interne au jeu ; NationalDex = 0 si inconnu (hacks)
    ushort NationalDex, string SpeciesName, string Nickname,
    int Level, int Hp, int MaxHp, string Status, ushort HeldItem, bool Shiny, bool Egg, bool Female, bool Genderless,
    int MetZoneId, string[] Types)
{
    public IndividualValues? IVs { get; init; }
    /// <summary>Bonheur, de 0 à 255. Null s'il n'est pas lu, ou pour un œuf (le jeu y compte les cycles avant l'éclosion).</summary>
    public int? Friendship { get; init; }
}

public readonly record struct IndividualValues(int Hp, int Attack, int Defense, int SpecialAttack, int SpecialDefense, int Speed, bool UsesDvs = false);

public enum BattleKind : byte { None, Wild, Trainer, Link, Other }
public enum BattleResult : byte { None, Won, Lost, Ran, Caught, FoeFled }
public sealed record BattleState(BattleKind Kind, bool IsDouble, IReadOnlyList<PartyMon> Foes, BattleResult Result);

/// <summary>Attaques de mes Pokémon sur le terrain contre ceux d'en face, d'après la table des types. Les talents et les objets ne sont pas comptés.</summary>
public sealed record Matchup(IReadOnlyList<MatchupFoe> Foes, IReadOnlyList<MatchupMon> Mine);
public sealed record MatchupFoe(string SpeciesName, string[] Types)
{
    /// <summary>Numéro national ; 0 si inconnu.</summary>
    public ushort Dex { get; init; }
    /// <summary>Faiblesses et résistances de ses types, de la plus forte à la plus faible ; les effets normaux n'y sont pas.</summary>
    public IReadOnlyList<TypeEffect> Taken { get; init; } = [];
    /// <summary>Stats de base de l'espèce : PV, Attaque, Défense, Attaque Spéciale, Défense Spéciale, Vitesse. Null si inconnues ou changées par le jeu.</summary>
    public int[]? BaseStats { get; init; }
    /// <summary>Vide si l'espèce n'évolue pas ; null si le jeu a changé ses évolutions.</summary>
    public IReadOnlyList<FoeEvolution>? Evolutions { get; init; }
}
public sealed record TypeEffect(string Type, double Times);
/// <param name="How">Condition, en clair : « niveau 16 ».</param>
public sealed record FoeEvolution(string SpeciesName, string How);
public sealed record MatchupMon(string SpeciesName, IReadOnlyList<MatchupMove> Moves);
/// <param name="Against">Multiplicateur contre chaque adversaire, dans l'ordre ; null pour une attaque de statut ou de type variable.</param>
public sealed record MatchupMove(string Name, string Type, double[]? Against)
{
    /// <summary>Physique ou spéciale, quand le joueur a choisi les catégories modernes ; null : rien à en dire.</summary>
    public bool? Physical { get; init; }
}

public enum TrackerSupport : byte
{
    /// <summary>ROM inconnue : rien d'autre que l'image.</summary>
    None,
    /// <summary>Équipe et combats seulement.</summary>
    PartyOnly,
    /// <summary>Position, équipe et combats.</summary>
    Full,
}

public sealed record TrackerSnapshot(
    string GameName, int Generation, TrackerSupport Support, bool SaveLoaded, string TrainerName, uint TrainerId,
    int Badges, int Money, int PlayMinutes, int BallCount, bool InOverworld, MapPosition? Position,
    IReadOnlyList<PartyMon> Party, BattleState? Battle)
{
    /// <summary>Le jeu confirme que la carte est dégagée pour les surimpressions.</summary>
    public bool FieldOverlayClear { get; init; }
    /// <summary>En combat seulement ; null si le jeu a des types modifiés ou n'est pas pris en charge.</summary>
    public Matchup? Matchup { get; init; }
}

/// <summary>Petit personnage BGRA (0xAARRGGBB, transparent = 0) dessiné par-dessus le jeu.</summary>
public sealed record SpriteImage(int Width, int Height, int[] Pixels);

/// <summary>Lit la partie en cours dans la mémoire du jeu. Toutes les méthodes s'appellent depuis le fil d'émulation, entre deux images.</summary>
public interface IGameTracker
{
    /// <summary>À appeler à chaque image ; le travail lourd (recherches) doit être étalé : moins de 1 ms en moyenne.</summary>
    TrackerSnapshot Update(long frame);
    /// <summary>Coordonnées écran (pixels natifs, coin haut-gauche du sprite) où dessiner un autre joueur, s'il est visible.</summary>
    bool TryProject(MapPosition other, int spriteWidth, int spriteHeight, out float x, out float y);
    /// <summary>Image actuelle du personnage local telle que le jeu l'affiche, ou null si indisponible.</summary>
    SpriteImage? CaptureAvatar();
    /// <summary>Met les PV d'un Pokémon de l'équipe à zéro (Soul Link). Refuse en combat. Renvoie faux si impossible.</summary>
    bool TryFaint(uint monKey);
}

public delegate IGameTracker GameTrackerFactory(IGameMemory memory, RomIdentity rom);
