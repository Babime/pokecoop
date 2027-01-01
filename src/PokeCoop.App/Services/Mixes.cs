using System.IO;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Services;

/// <summary>
/// Copies mélangées, fabriquées par PokeCoop pour un monde. Elles pèsent autant que le jeu et se refont à l'identique depuis l'original, les réglages et la graine :
/// elles ne se gardent donc que tant qu'elles servent. Les sauvegardes, elles, ne sont jamais touchées.
/// </summary>
public static class Mixes
{
    /// <summary>Outil des mélanges faits avant que son numéro soit noté : il n'y en avait qu'un.</summary>
    const string FirstTool = "1.6.3";
    public static GameEntry? Original(GameEntry g) => g.BaseSha1 == null ? null : AppState.Library.FirstOrDefault(x => x.Sha1 == g.BaseSha1 && File.Exists(x.RomPath));
    /// <summary>Un autre numéro d'outil donnerait peut-être un autre jeu : la sauvegarde ne lui correspondrait plus.</summary>
    public static bool CanRemake(GameEntry g) => g.Randomized && (g.MixTool == "" ? FirstTool : g.MixTool) == AllMons.ToolOf(g.AllMons, g.RandomizerJson!) && Original(g) is { } o && (!g.AllMons || AllMons.Problem(o) == null);
    /// <summary>Le mélangeur sert à refaire cette copie. Sans autre mélange, les Pokémon de tous les jeux n'en ont pas besoin.</summary>
    public static bool NeedsTool(GameEntry g) => g.RandomizerJson is { Length: > 0 };
    /// <summary>Un fichier que PokeCoop a fabriqué dans son propre dossier. Un jeu rangé ailleurs par le joueur n'est jamais effacé.</summary>
    static bool Ours(GameEntry g) => g.Randomized && g.RomPath.Length > 0 && string.Equals(Path.GetDirectoryName(Path.GetFullPath(g.RomPath)), Path.GetFullPath(AppState.RomsDir), StringComparison.OrdinalIgnoreCase);
    /// <summary>Fichier où lire l'en-tête du jeu, même quand la copie mélangée n'est pas là.</summary>
    public static string HeaderPath(GameEntry g) => File.Exists(g.RomPath) ? g.RomPath : Original(g)?.RomPath ?? g.RomPath;
    public static bool Absent(GameEntry g) => g.Randomized && !File.Exists(g.RomPath);

    /// <summary>Refait la copie d'un monde si elle a été retirée, et vérifie que c'est exactement la même.</summary>
    public static async Task Ready(GameEntry g, IProgress<string>? status = null, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!Absent(g) || !CanRemake(g) || Original(g) is not { } original) return;
        status?.Report("Le mélange de ce monde est refait, à l'identique…"); Directory.CreateDirectory(AppState.RomsDir);
        // Sous un autre nom tant qu'il n'est pas vérifié.
        var path = Path.Combine(AppState.RomsDir, Path.GetFileName(g.RomPath)); var trial = Path.Combine(AppState.RomsDir, "essai-" + Path.GetFileName(path));
        var r = g.AllMons ? await AllMons.Make(original, g.RandomizerJson!, g.Seed, trial, status, progress, ct) : await (await PlaySession.Tool(status, progress, ct)).RunAsync(original.RomPath, trial, RandomizerSettings.FromJson(g.RandomizerJson!), g.Seed, status, ct);
        if (r.Sha1 != g.Sha1) { Erase(r.OutputPath); throw new RandomizerException("Le mélange refait n'est pas identique à celui de ce monde. Ta sauvegarde n'a pas bougé, mais elle ne peut pas être utilisée avec cette version."); }
        if (File.Exists(r.OutputPath + ".log")) File.Move(r.OutputPath + ".log", path + ".log", true);
        File.Move(r.OutputPath, path, true); g.RomPath = path; AppState.SaveLibrary();
    }

    /// <summary>Copies mélangées présentes sur le disque, et la place qu'elles prennent.</summary>
    public static (int Count, long Bytes) OnDisk(bool freeable = false) { var l = AppState.Library.Where(g => Ours(g) && File.Exists(g.RomPath) && (!freeable || CanRemake(g))).ToList(); return (l.Count, l.Sum(g => new FileInfo(g.RomPath).Length)); }
    /// <summary>Retire toutes les copies qui peuvent être refaites. Leurs mondes restent, et la copie revient quand on y rejoue.</summary>
    public static (int Count, long Bytes) Free() => Erase(AppState.Library.Where(g => Ours(g) && CanRemake(g)), false);
    /// <summary>Au démarrage : retire les copies dont plus aucun monde ne se sert. Celle d'un monde supprimé ne part que si elle peut être refaite.</summary>
    /// <param name="before">Une copie plus récente est peut-être en train d'être choisie pour un nouveau monde.</param>
    public static (int Count, long Bytes) Clean(DateTime before)
    {
        var trashed = Worlds.Trash().Select(t => t.GameSha1).ToHashSet();
        var idle = AppState.Library.Where(g => Ours(g) && !Worlds.Of(g).Any() && (CanRemake(g) || !trashed.Contains(g.Sha1)) && (!File.Exists(g.RomPath) || File.GetLastWriteTime(g.RomPath) < before)).ToList();
        var done = Erase(idle, true);
        // La fiche part aussi : le même mélange la retrouvera. Celle d'un monde supprimé reste, il en a besoin pour revenir.
        foreach (var g in idle) if (!File.Exists(g.RomPath) && !trashed.Contains(g.Sha1)) AppState.Remove(g);
        return done;
    }
    static (int, long) Erase(IEnumerable<GameEntry> games, bool log)
    {
        int n = 0; long bytes = 0;
        foreach (var g in games.ToList()) if (File.Exists(g.RomPath)) { long size = new FileInfo(g.RomPath).Length; if (!Erase(g.RomPath, log)) continue; n++; bytes += size; }
        return (n, bytes);
    }
    static bool Erase(string path, bool log = true)
    {
        try { File.Delete(path); if (log) File.Delete(path + ".log"); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log($"[mélanges] {path} : {e.Message}"); return false; }
    }
    public static string Size(long bytes) => bytes >= 1 << 30 ? $"{bytes / (double)(1 << 30):0.0} Go" : $"{Math.Max(1, bytes >> 20)} Mo";
}
