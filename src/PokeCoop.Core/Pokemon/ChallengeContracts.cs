namespace PokeCoop.Core.Pokemon;

public enum ChallengeMode : byte { None, Nuzlocke, SoulLink }
public enum LinkBy : byte { Route, Order }
public enum TypeClause : byte { Off, NoSharedPrimary, NoSharedType }
public enum LivesScope : byte { EachPlayer, WholeTeam }

public sealed record ChallengeRules(
    ChallengeMode Mode = ChallengeMode.None, LinkBy LinkBy = LinkBy.Route, TypeClause TypeClause = TypeClause.Off,
    bool DupesClause = true, bool ShinyClause = true, bool StartersLinked = true,
    /// <summary>Avant la première Poké Ball, aucune zone n'est utilisée et aucun Pokémon n'est perdu.</summary>
    bool StartAtFirstBalls = true,
    /// <summary>Un Pokémon perdu ne se relève pas, ni ses partenaires de lien (écrit dans la partie).</summary>
    bool EnforceDeaths = false,
    /// <summary>Chaque Pokémon perdu coûte une vie. 0 = pas de vies : la course s'arrête quand toute l'équipe est tombée.</summary>
    int Lives = 0, LivesScope LivesFor = LivesScope.EachPlayer,
    /// <summary>Limite de niveau jusqu'au prochain champion : "" = aucune, "auto" = celle du jeu, sinon une liste ("14,22,26").</summary>
    string LevelCaps = "",
    bool NoLegendaries = false,
    /// <summary>Un seul type autorisé (nom français), ou "" pour tous.</summary>
    string OnlyType = "",
    /// <summary>Après chaque arène gagnée par tous, les joueurs s'affrontent.</summary>
    bool GymDuels = false,
    /// <summary>Pas d'objet en combat. PokeCoop ne peut pas le vérifier : c'est sur l'honneur.</summary>
    bool NoBattleItems = false);

public sealed record ChallengePreset(string Name, string Text, ChallengeRules Rules);
public static class ChallengePresets
{
    public static readonly ChallengePreset[] All =
    [
        new("Nuzlocke simple", "L'essentiel : une capture par zone, un Pokémon K.O. est perdu.", new(ChallengeMode.Nuzlocke, DupesClause: false, ShinyClause: false)),
        new("Nuzlocke", "Les règles classiques, avec doublons ignorés et chromatiques libres.", new(ChallengeMode.Nuzlocke)),
        new("Nuzlocke difficile", "Limite de niveau à chaque arène, pas de légendaire, pas d'objet en combat.", new(ChallengeMode.Nuzlocke, LevelCaps: "auto", NoLegendaries: true, NoBattleItems: true)),
        new("Hardlocke", "Les règles difficiles, et dix vies : une par Pokémon perdu.", new(ChallengeMode.Nuzlocke, LevelCaps: "auto", NoLegendaries: true, NoBattleItems: true, Lives: 10)),
        new("Soul Link", "Les captures d'une même zone sont liées : si l'une tombe, l'autre aussi.", new(ChallengeMode.SoulLink)),
        new("Duallocke", "Neuf vies chacun, et un duel entre vous après chaque arène.", new(ChallengeMode.Nuzlocke, Lives: 9, GymDuels: true)),
    ];
}

public enum EncounterOutcome : byte { Pending, Caught, Missed, Dead, Boxed }

/// <summary>La rencontre d'un joueur sur une route. SlotKey : "route:<id>" , "order:<n>", "starter", "extra:<clé>" (Pokémon perdu hors zone) ou "run" (joueur éliminé).
/// InTeam : dans l'équipe (vrai) ou au PC (faux) ; null si inconnu.
/// Cause : le joueur d'où vient la perte, le raté ou le blocage, s'il vient d'un partenaire de lien ; null si c'est le sien. Seuls les siens comptent.</summary>
public sealed record EncounterEntry(string PlayerId, string SlotKey, string SlotName, uint MonKey, ushort Species, string SpeciesName, string Nickname,
    string[] Types, int Level, EncounterOutcome Outcome, long UpdatedUtcMs, string? EditedBy = null, bool? InTeam = null, string? Cause = null)
{
    public const string Run = "run", Extra = "extra:";
}

public enum NoticeLevel : byte { Info, Good, Warning, Danger }
public sealed record ChallengeNotice(NoticeLevel Level, string Text);

/// <summary>Où en est un joueur. Falls et Misses : ses propres pertes et ratés, sans ceux venus d'un partenaire. LivesLeft = -1 sans vies ; LevelCap = 0 sans limite ; Over : plus personne ne peut continuer.</summary>
public sealed record ChallengeStatus(int Falls, int LivesLeft, bool Out, bool Over, int LevelCap, int Misses = 0);

/// <summary>Tableau partagé Nuzlocke / Soul Link. Chaque joueur calcule ses propres entrées ; les entrées distantes arrivent par le réseau.
/// Fusion : la plus récente (UpdatedUtcMs) gagne pour un même (PlayerId, SlotKey).</summary>
public interface IChallengeEngine
{
    ChallengeRules Rules { get; }
    bool Running { get; }
    IReadOnlyCollection<EncounterEntry> Entries { get; }
    void Start(string localPlayerId, ChallengeRules rules);
    /// <summary>Reprend le tableau chargé par <see cref="Load"/> s'il est au même joueur et du même défi ; sinon, repart de zéro.</summary>
    void Continue(string localPlayerId, ChallengeRules rules);
    /// <summary>Analyse la partie locale. Les entrées nouvelles ou modifiées sont à diffuser aux autres.</summary>
    void Observe(TrackerSnapshot snapshot, List<EncounterEntry> changed, List<ChallengeNotice> notices);
    void Merge(IEnumerable<EncounterEntry> remote, List<ChallengeNotice> notices);
    void Edit(EncounterEntry entry, string editedBy, List<EncounterEntry> changed);
    /// <summary>Nom et badges d'un autre joueur, gardés pour les séances où il est absent.</summary>
    void Meet(string playerId, string name, int badges);
    string? NameOf(string playerId);
    ChallengeStatus Status(string playerId);
    /// <summary>Pokémon locaux qui doivent être à zéro PV : perdus, ou liés à un Pokémon perdu (si EnforceDeaths).</summary>
    IReadOnlyList<uint> PendingFaints(TrackerSnapshot snapshot);
    string Save();
    void Load(string json);
}
