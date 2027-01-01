using System.IO;
using System.Text.Json;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Storage;
namespace PokeCoop.App.Services;

/// <summary>Un monde : une partie et sa sauvegarde. Run null = la partie habituelle du jeu.</summary>
public sealed record World(GameEntry Game, RunEntry? Run)
{
    public string Key => Game.Id + "/" + Run?.Id;
    public string Name => Run?.Name ?? (Game.WorldName != "" ? Game.WorldName : Game.Title);
    /// <summary>Faux pour une course jouée sur la partie habituelle : elle n'a pas de sauvegarde à elle.</summary>
    public bool HasOwnSave => Run is null or { OwnSave: true };
    public SaveStore Saves => AppState.Saves(Game, Run);
    public string Cover => Run is { OwnSave: true } ? Path.Combine(AppState.RunDir(Game, Run), "image.png") : AppState.CoverPath(Game);
    public ChallengeRules Rules => Run?.Rules ?? Game.Challenge ?? new();
    public List<PartyMon> Party => Run?.Party ?? Game.Party;
    public string LastPlace => Run?.LastPlace ?? Game.LastPlace;
    public int Badges => Run?.Badges ?? Game.Badges;
    public double PlaySeconds => Run?.PlaySeconds ?? Game.PlaySeconds;
    public DateTime LastPlayed => Run?.LastPlayed ?? Game.LastPlayed;
    public DateTime Recent => Run is { } r && r.Created > LastPlayed ? r.Created : LastPlayed;
    public bool Started => PlaySeconds > 0 || HasOwnSave && Worlds.HasFiles(Saves.Directory);
    public string PlayTimeText => Started && PlaySeconds < 60 ? "Moins d'une minute" : GameEntry.Time(PlaySeconds);
    /// <summary>La configuration de ce monde, pour la réutiliser ou l'exporter.</summary>
    public GamePreset ToPreset()
    {
        var p = new GamePreset { Name = Name, Rules = Rules }; if (Run != null) p = p with { Speed = Run.Speed, TopSpeed = Math.Clamp(Run.TopSpeed, 2, 4), SameSpeed = Run.SameSpeed };
        static Randomizer.RandomizerSettings? Mix(string json) => json == "" ? null : Randomizer.RandomizerSettings.FromJson(json);
        if (Run?.Plan is { Enabled: true } plan) return p with { Mix = Mix(plan.SettingsJson), AllMons = plan.AllMons, SameMixForAll = plan.SameForEveryone };
        return Game.RandomizerJson is { } json ? p with { Mix = Mix(json), AllMons = Game.AllMons } : p;
    }
}

/// <summary>Un monde supprimé, avec de quoi le remettre en place.</summary>
public sealed class TrashedWorld
{
    public const string FileName = "monde.json";
    public string GameSha1 { get; set; } = "";
    public string GameId { get; set; } = "";
    public string GameTitle { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime Deleted { get; set; } = DateTime.Now;
    /// <summary>Le monde supprimé ; null : c'était la partie habituelle du jeu.</summary>
    public RunEntry? Run { get; set; }
    /// <summary>Courses jouées sur la partie habituelle : elles partent et reviennent avec elle.</summary>
    public List<RunEntry> Shared { get; set; } = [];
    public ChallengeRules? Challenge { get; set; }
    public List<PartyMon> Party { get; set; } = [];
    public string LastPlace { get; set; } = "";
    public int Badges { get; set; } = -1;
    public double PlaySeconds { get; set; }
    public DateTime LastPlayed { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string Dir { get; set; } = "";
}

/// <summary>Liste, création, suppression et récupération des mondes.</summary>
public static class Worlds
{
    // La banque lit les noms des Pokémon d'un jeu modifié dans sa ROM.
    static Worlds() => Bank.SaveSession.RomOf = sav => All().FirstOrDefault(w => w.HasOwnSave && string.Equals(Path.GetFullPath(w.Saves.SavPath), sav, StringComparison.OrdinalIgnoreCase))?.Game.RomPath;

    public static bool HasFiles(string dir) => Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any();
    /// <summary>La partie habituelle d'un jeu n'est un monde qu'une fois commencée.</summary>
    static bool HasMain(GameEntry g) => g.PlaySeconds > 0 || HasFiles(AppState.Saves(g).Directory);
    public static IReadOnlyList<World> All() => [.. AppState.Library.SelectMany(Of).OrderByDescending(w => w.Recent)];
    public static IEnumerable<World> Of(GameEntry g)
    {
        // Une ancienne course peut utiliser la sauvegarde habituelle. Sa fiche « avec des amis »
        // l'affiche déjà. Une aventure habituelle nommée ou avec son propre défi a sa propre fiche.
        bool alreadyListed = g.WorldName.Length == 0 && g.Challenge is null or { Mode: ChallengeMode.None }
            && g.Runs.Any(r => !r.OwnSave && r.HostName.Length > 0);
        if (!alreadyListed && HasMain(g)) yield return new(g, null);
        foreach (var run in g.Runs) yield return new(g, run);
    }
    /// <summary>Un jeu et ses copies mélangées : pour le joueur, c'est un seul jeu.</summary>
    public static IEnumerable<GameEntry> Family(GameEntry g) => g.Randomized ? [g] : AppState.Library.Where(x => x == g || x.BaseSha1 != null && x.BaseSha1 == g.Sha1);
    public static IReadOnlyList<World> OfFamily(GameEntry g) => [.. Family(g).SelectMany(Of).OrderByDescending(w => w.Recent)];
    /// <summary>La partie que le gros bouton d'un jeu lance : la dernière jouée, sinon la dernière créée, sinon la partie habituelle.</summary>
    public static World Next(GameEntry g) { var l = OfFamily(g).Where(w => !w.Game.Missing).ToList(); return l.Where(w => w.LastPlayed > DateTime.MinValue).MaxBy(w => w.LastPlayed) ?? l.FirstOrDefault() ?? new(g, null); }
    /// <summary>Celui que « Continuer » relance : le dernier joué, sinon le dernier créé.</summary>
    public static World? Last() { var l = All().Where(w => !w.Game.Missing).ToList(); return l.Where(w => w.LastPlayed > DateTime.MinValue).MaxBy(w => w.LastPlayed) ?? l.FirstOrDefault(); }

    public static World Create(GameEntry g, string name, GamePreset p, RandomizerPlan plan)
    {
        var r = new RunEntry { Id = Guid.NewGuid().ToString("N"), Name = GamePreset.Clean(name, 40, "Nouveau monde"), Rules = p.Rules, OwnSave = true, Plan = plan, Speed = p.Speed, TopSpeed = p.TopSpeed, SameSpeed = p.SameSpeed };
        g.Runs.Add(r); AppState.Settings.LastWorld = p.ToJson(); AppState.SaveSettings(); AppState.SaveLibrary(); return new(g, r);
    }
    public static void Rename(World w, string name) { name = GamePreset.Clean(name, 40, w.Name); if (w.Run != null) w.Run.Name = name; else w.Game.WorldName = name; AppState.SaveLibrary(); }

    // ---- Suppression --------------------------------------------------------------------------
    static string TrashDir(string gameDir) => Path.Combine(gameDir, "Mondes supprimés");
    /// <summary>Courses qui n'ont pas de sauvegarde à elles : elles suivent la partie habituelle.</summary>
    public static IReadOnlyList<RunEntry> SharedRuns(GameEntry g) => [.. g.Runs.Where(r => !r.OwnSave)];

    /// <summary>Retire un monde avec sa sauvegarde. Rien n'est effacé : tout part dans « Mondes supprimés », d'où <see cref="Restore"/> peut le ramener.
    /// Si un fichier est bloqué, tout est remis en place et le monde reste dans la liste.</summary>
    public static TrashedWorld Delete(World w)
    {
        var g = w.Game; var main = AppState.GameDir(g); var t = new TrashedWorld { GameSha1 = g.Sha1, GameId = g.Id, GameTitle = g.Title, Name = w.Name, Run = w.Run };
        var label = w.Run?.Id ?? "partie habituelle"; var dir = Path.Combine(TrashDir(main), $"{t.Deleted:yyyy-MM-dd_HH-mm-ss} {label}"); for (int i = 2; Directory.Exists(dir); i++) dir = Path.Combine(TrashDir(main), $"{t.Deleted:yyyy-MM-dd_HH-mm-ss} {label} ({i})");
        t.Dir = dir;
        if (w.Run != null) Move(Pairs(AppState.RunDir(g, w.Run), dir), () => { Write(t); g.Runs.Remove(w.Run); AppState.SaveLibrary(); }, () => { if (!g.Runs.Contains(w.Run)) g.Runs.Add(w.Run); });
        else
        {
            t.Shared = [.. SharedRuns(g)]; (t.Challenge, t.Party, t.LastPlace, t.Badges, t.PlaySeconds, t.LastPlayed) = (g.Challenge, g.Party, g.LastPlace, g.Badges, g.PlaySeconds, g.LastPlayed); var name = g.WorldName;
            Move(MainPairs(g, dir, t.Shared, false), () => { Write(t); foreach (var r in t.Shared) g.Runs.Remove(r); (g.Challenge, g.Party, g.LastPlace, g.Badges, g.PlaySeconds, g.LastPlayed, g.WorldName) = (null, [], "", -1, 0, default, ""); AppState.SaveLibrary(); },
                () => { Fill(g, t); g.WorldName = name; });
        }
        return t;
    }
    static void Fill(GameEntry g, TrashedWorld t) { (g.Challenge, g.Party, g.LastPlace, g.Badges, g.PlaySeconds, g.LastPlayed) = (t.Challenge, t.Party, t.LastPlace, t.Badges, t.PlaySeconds, t.LastPlayed); foreach (var r in t.Shared) if (!g.Runs.Contains(r)) g.Runs.Add(r); }
    static void Write(TrashedWorld t) => AtomicFile.WriteText(Path.Combine(t.Dir, TrashedWorld.FileName), JsonSerializer.Serialize(t, AppState.Json));

    static List<(string From, string To)> Pairs(string from, string to) => Directory.Exists(from) ? [.. Directory.EnumerateFileSystemEntries(from).Where(e => Path.GetFileName(e) != TrashedWorld.FileName).Select(e => (e, Path.Combine(to, Path.GetFileName(e))))] : [];
    /// <summary>Les fichiers de la partie habituelle, sans ceux des autres mondes du même jeu. back : de la corbeille vers leur place.</summary>
    static List<(string From, string To)> MainPairs(GameEntry g, string dir, IEnumerable<RunEntry> shared, bool back)
    {
        var l = new List<(string Live, string Bin)> { (AppState.Saves(g).Directory, Path.Combine(dir, "Sauvegarde")), (PlaySession.ChallengeFile(g), Path.Combine(dir, "defi.json")), (AppState.CoverPath(g), Path.Combine(dir, "image.png")) };
        l.AddRange(shared.Select(r => (AppState.RunDir(g, r), Path.Combine(dir, "Mondes", r.Id)))); return [.. l.Select(p => back ? (p.Bin, p.Live) : p).Where(p => Exists(p.Item1))];
    }
    static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);
    static void MoveOne(string from, string to) { Directory.CreateDirectory(Path.GetDirectoryName(to)!); if (!Directory.Exists(from)) { File.Move(from, to); return; } if (Directory.Exists(to) && !HasFiles(to)) Directory.Delete(to, true); Directory.Move(from, to); }
    /// <summary>Déplace tout ou rien : au premier échec, ce qui a bougé revient à sa place.</summary>
    static void Move(List<(string From, string To)> pairs, Action done, Action undo)
    {
        var moved = new List<(string From, string To)>();
        try { foreach (var p in pairs) { MoveOne(p.From, p.To); moved.Add(p); } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Back(moved); throw new IOException("Des fichiers de ce monde sont utilisés par un autre programme. Rien n'a changé. " + e.Message, e); }
        try { done(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Back(moved); undo(); throw; }
    }
    static void Back(List<(string From, string To)> moved) { foreach (var (from, to) in Enumerable.Reverse(moved)) try { MoveOne(to, from); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log($"[mondes] {to} n'a pas pu revenir : {e.Message}"); } }

    // ---- Récupération --------------------------------------------------------------------------
    public static IReadOnlyList<TrashedWorld> Trash()
    {
        var l = new List<TrashedWorld>(); var root = Path.Combine(AppState.DataDir, "Parties"); if (!Directory.Exists(root)) return l;
        foreach (var bin in Directory.GetDirectories(root).Select(TrashDir).Where(Directory.Exists)) foreach (var d in Directory.GetDirectories(bin))
        {
            var f = Path.Combine(d, TrashedWorld.FileName); if (!File.Exists(f)) continue;
            try { if (JsonSerializer.Deserialize<TrashedWorld>(File.ReadAllText(f), AppState.Json) is { } t && (t.Run == null || RunEntry.ValidId(t.Run.Id)) && t.Shared.All(r => RunEntry.ValidId(r.Id))) { t.Dir = d; l.Add(t); } }
            catch (Exception e) when (e is JsonException or IOException) { AppState.Log($"[mondes] {f} : {e.Message}"); }
        }
        return [.. l.OrderByDescending(t => t.Deleted)];
    }
    /// <summary>Remet un monde supprimé à sa place. Il ne remplace jamais une partie existante.</summary>
    public static World Restore(TrashedWorld t)
    {
        var g = AppState.Library.FirstOrDefault(x => x.Sha1 == t.GameSha1) ?? throw new InvalidOperationException($"Ajoute d'abord la ROM de « {t.GameTitle} » à ta bibliothèque.");
        if (t.Run is { } run)
        {
            if (g.Runs.Any(r => r.Id == run.Id) || HasFiles(AppState.RunDir(g, run))) throw new InvalidOperationException("Ce monde existe déjà dans ta liste. Supprime-le d'abord si tu veux reprendre cette version.");
            Move(Pairs(t.Dir, AppState.RunDir(g, run)), () => { g.Runs.Add(run); AppState.SaveLibrary(); }, () => g.Runs.Remove(run)); Clear(t); return new(g, run);
        }
        if (HasMain(g) || t.Shared.Any(s => g.Runs.Any(r => r.Id == s.Id) || HasFiles(AppState.RunDir(g, s)))) throw new InvalidOperationException($"« {g.Title} » a déjà une partie habituelle. Supprime-la d'abord : elle restera récupérable elle aussi.");
        var name = g.WorldName; var before = new TrashedWorld { Challenge = g.Challenge, Party = g.Party, LastPlace = g.LastPlace, Badges = g.Badges, PlaySeconds = g.PlaySeconds, LastPlayed = g.LastPlayed };
        Move(MainPairs(g, t.Dir, t.Shared, true), () => { Fill(g, t); g.WorldName = t.Name == g.Title ? "" : t.Name; AppState.SaveLibrary(); }, () => { foreach (var r in t.Shared) g.Runs.Remove(r); Fill(g, before); g.WorldName = name; }); Clear(t); return new(g, null);
    }
    /// <summary>Le dossier de la corbeille est vide à présent : il ne reste que la fiche.</summary>
    static void Clear(TrashedWorld t)
    {
        try { File.Delete(Path.Combine(t.Dir, TrashedWorld.FileName)); var m = Path.Combine(t.Dir, "Mondes"); if (Directory.Exists(m) && !HasFiles(m)) Directory.Delete(m, true); if (!HasFiles(t.Dir)) Directory.Delete(t.Dir, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[mondes] " + e.Message); }
    }
}
