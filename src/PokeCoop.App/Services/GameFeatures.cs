using System.IO;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Jeux;
using PokeCoop.Pokemon.Voyage;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Services;

public enum FeatureKind { Friends, MultiXp, LevelCap, Split, Moves, Travel, Repel, Duo, Cable }
/// <param name="State">Deux ou trois mots, sous le nom.</param>
/// <param name="Why">La phrase complète : ce que ça fait ici, ou pourquoi ça n'y est pas.</param>
public sealed record Feature(FeatureKind Kind, string Name, bool Works, string State, string Why);

/// <summary>
/// Ce que PokeCoop sait faire avec un jeu. Chaque réponse vient de la même question que celle posée au lancement (<see cref="PlaySession"/>) :
/// dès qu'un jeu apprend une fonction, sa fiche le montre toute seule.
/// </summary>
public sealed record GameFeatures(IReadOnlyList<Feature> All, string? MixTrouble)
{
    public Feature this[FeatureKind k] => All.First(f => f.Kind == k);

    public const string SplitName = "Catégories modernes";
    public const string SplitText = "Chaque attaque est physique ou spéciale, comme depuis Diamant et Perle, au lieu de suivre son type. Morsure et Poing-Feu deviennent physiques, Ball'Ombre et Bombe Beurk spéciales. Les dresseurs adverses suivent la même règle.";
    static readonly Dictionary<string, Task<GameFeatures?>> Known = [];
    static string Key(GameEntry g) => $"{g.Sha1}|{g.RomPath}|{g.CoreId}|{g.MultiXp}|{g.MoveSplit}|{g.Cheats.Any(c => c.Enabled)}|{File.Exists(g.RomPath)}";
    /// <summary>Lit la ROM hors du fil d'interface, une fois par jeu. Null si le fichier n'est pas lisible.</summary>
    public static Task<GameFeatures?> Of(GameEntry g)
    {
        var key = Key(g); lock (Known) return Known.TryGetValue(key, out var t) ? t : Known[key] = Task.Run(() =>
        {
            try { return File.Exists(g.RomPath) ? Read(g) : null; }
            catch (Exception e) { AppState.Log("[fiche] " + e); return null; }
        });
    }

    internal static GameFeatures Read(GameEntry g)
    {
        var rom = g.Identity(); var own = GameSupports.For(rom); bool gba = g.System == GameSystem.GameBoyAdvance, ds = g.System == GameSystem.NintendoDS; var solo = AppState.CoreFor(g, false, RoomMode.SharedWorld); var room = AppState.CoreFor(g, true, RoomMode.SharedWorld);
        // Même préparation qu'au lancement, sur une copie en mémoire. En DS, seul l'en-tête compte : inutile de charger 512 Mo.
        byte[]? copy = null; PokeCoop.Pokemon.Experience.IGameExperience? xp;
        if (gba && rom.Size <= 1 << 26) copy = PlaySession.PrepareRom(own, g.GameCode, File.ReadAllBytes(g.RomPath), true, out xp); else PlaySession.PrepareRom(own, g.GameCode, [], true, out xp);
        var known = GameTrackers.Create(new NoMemory(ds), rom).Update(0); var name = xp?.GameName ?? own?.Name ?? known.GameName; bool caps = LevelCaps.Knows(name) || LevelCaps.Knows(known.GameName);
        var l = new List<Feature>(); void Add(FeatureKind k, string n, bool works, string state, string why) => l.Add(new(k, n, works, state, why));

        bool seen = known.Support == TrackerSupport.Full, party = known.Support != TrackerSupport.None;
        Add(FeatureKind.Friends, "Amis sur la carte", seen, seen ? "Visibles en jeu" : party ? "Équipe seulement" : "Jeu non reconnu", seen ? "En monde partagé, tu vois tes amis marcher sur la même carte que toi." : party ? "PokeCoop lit l'équipe et les combats de ce jeu, mais pas la position." : "PokeCoop ne sait pas lire ce jeu : ni équipe, ni carte, ni tableau de défi. La partie partagée, elle, marche avec tous les jeux.");
        Add(FeatureKind.MultiXp, "MultiXP", xp != null, xp == null ? "Indisponible" : g.MultiXp == 0 ? "À activer" : $"{g.MultiXp} %", xp != null ? "Les Pokémon restés en réserve reçoivent une part de l'expérience. Clique pour choisir la tienne." : "Ce jeu n'a pas encore son programme MultiXP : l'expérience suit les règles d'origine.");
        Add(FeatureKind.LevelCap, "Limite de niveau", xp != null && caps, xp != null && caps ? "Bloque l'XP" : caps ? "Indicative" : "Ta liste seulement", xp != null && caps ? "Dans un défi, l'expérience s'arrête au niveau du prochain champion." : caps ? "PokeCoop connaît les niveaux des champions et les affiche, mais ne bloque pas l'expérience dans ce jeu." : "PokeCoop ne connaît pas les champions de ce jeu. Tu peux écrire ta propre liste de niveaux dans les règles d'un défi ; elle sera indicative.");
        bool split = PokeCoop.Pokemon.Categories.MoveSplits.For(own, copy) != null, modern = ds || own is RadicalRed;
        Add(FeatureKind.Split, SplitName, split || modern, split ? g.MoveSplit ? "Activées" : "À activer" : modern ? "Déjà dans le jeu" : "Indisponibles", split ? SplitText + " Clique pour choisir." : modern ? "Dans ce jeu, chaque attaque est déjà physique ou spéciale, quel que soit son type." : "Dans ce jeu, le type de l'attaque décide si elle est physique ou spéciale. PokeCoop ne sait pas encore le changer ici.");
        bool menu = own?.Moves != null || MoveMenu.Known(g.GameCode) && own == null, panel = party && (gba || ds);
        Add(FeatureKind.Moves, "Effet des attaques", menu || panel, menu ? "Dans le menu du jeu" : panel ? "À côté de l'image" : "Indisponible", menu ? "En combat, ×2, ×0,5 ou ×0 s'écrit dans le menu des attaques." : panel ? "En combat, un panneau à côté du jeu montre l'effet de tes attaques. Rien ne s'affiche si le jeu a changé les types." : party ? "L'effet des attaques n'existe pas sur Game Boy." : "PokeCoop ne sait pas lire les combats de ce jeu.");
        var travel = TravelGames.UnavailableReason(rom, false); if (travel == null) { try { if (TravelGames.Create(rom) == null) travel = "Les cartes de ce jeu ne sont pas lisibles."; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { travel = "Les cartes de ce jeu ne sont pas lisibles."; } }
        Add(FeatureKind.Travel, "Rassemblement, Unstuck", travel == null, travel == null ? "Disponibles" : "Indisponibles", Plain(travel, "PokeCoop ne sait pas encore déplacer un joueur sur les cartes de ce jeu.") ?? "Fais venir tes amis sur ta case (F4), ou reviens au dernier Centre Pokémon si tu es bloqué (Échap).");
        var repel = PermanentRepel.UnavailableReason(rom, solo, false, g.Cheats.Any(c => c.Enabled));
        Add(FeatureKind.Repel, "Repousse", repel == null, repel == null ? "Dans le menu Échap" : "Indisponible", Plain(repel, "Cette option n'existe pas encore pour ce jeu.") ?? "Écarte les Pokémon sauvages plus faibles que le premier de ton équipe. S'active en jeu : Échap, puis Repousse.");
        bool duo = DuoGame.Create(rom, copy != null) != null;
        Add(FeatureKind.Duo, "Combat à deux", duo, duo ? "En monde partagé" : "Indisponible", duo ? "Fais équipe avec un ami : un combat de dresseur se joue à deux, chacun dans son jeu." : "Les combats de dresseur à deux demandent un programme propre à chaque jeu. Celui-ci n'en a pas encore.");
        bool cable = room.SupportsLink; Add(FeatureKind.Cable, "Câble link", cable, cable ? $"Moteur {room.DisplayName.Split(" (")[0]}" : "Indisponible", cable ? "En monde partagé, échanges et combats entre joueurs se font par le câble du jeu." : ds ? "Le sans-fil de la DS ne convient pas à distance. Pour échanger, passe par la Banque : Envoyer, puis Recevoir." : $"Le moteur choisi ({room.DisplayName}) n'a pas de câble link.");
        return new(l, MixReason(g));
    }
    /// <summary>« Indisponible pour ce jeu » ne dit pas pourquoi : une phrase plus claire le remplace. Les autres raisons restent telles quelles.</summary>
    static string? Plain(string? reason, string clearer) => reason != null && reason.StartsWith("Indisponible pour ce jeu") ? clearer : reason;
    /// <summary>Pourquoi le randomizer risque de refuser ce jeu ; null : il le connaît.</summary>
    static string? MixReason(GameEntry g) => RomGeneration.Detect(g.RomPath) == null ? "Le randomizer ne reconnaît pas ce jeu." : GameNames.IsHack(g) ? "Le randomizer connaît les jeux d'origine ; il refuse la plupart des hacks." : null;

    /// <summary>Une console éteinte : de quoi demander à un lecteur s'il connaît le jeu, sans le lancer.</summary>
    sealed class NoMemory(bool ds) : IGameMemory { public bool Read(uint address, Span<byte> destination) => false; public bool Write(uint address, ReadOnlySpan<byte> source) => false; public IReadOnlyList<MemoryRegion> Regions => ds ? [new("RAM", 0x02000000, 0x400000)] : []; }
}
