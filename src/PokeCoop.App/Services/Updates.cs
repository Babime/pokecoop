using System.Diagnostics;
using System.IO;
using Velopack;
using Velopack.Sources;
namespace PokeCoop.App.Services;

/// <summary>Une version plus récente que celle-ci. Notes : texte simple, une nouveauté par ligne.</summary>
public sealed record NewVersion(string Version, string Notes, object? Source = null);

/// <summary>D'où viennent les mises à jour. Remplaçable pour les essais.</summary>
public interface IUpdateFeed
{
    /// <summary>Vrai si cette copie sait se remplacer elle-même. Faux pour une copie d'un ancien zip ou de développement.</summary>
    bool CanInstall { get; }
    Task<NewVersion?> Find();
    /// <summary>Télécharge et vérifie l'empreinte. Rien n'est changé tant que <see cref="InstallAfterExit"/> n'est pas appelé.</summary>
    Task Download(NewVersion version, IProgress<double> progress, CancellationToken ct);
    /// <summary>Remplace le programme dès qu'il est fermé, puis le rouvre. À l'appelant de le fermer.</summary>
    void InstallAfterExit(NewVersion version);
}

public static class Updates
{
    public const string Repository = "https://github.com/Babime/pokecoop", DownloadPage = Repository + "/releases/latest";
    public static IUpdateFeed Feed { get; set; } = new VelopackFeed();
    public static string Current { get; } = typeof(Updates).Assembly.GetName().Version!.ToString(3);
    /// <summary>La version proposée au joueur, si une recherche en a trouvé une.</summary>
    public static NewVersion? Available { get; private set; }

    public static async Task<NewVersion?> Search() => Available = Feed.CanInstall ? await Feed.Find() : null;
    /// <summary>« Plus tard » : la proposition revient au prochain lancement.</summary>
    public static void Postpone() => Available = null;

    /// <summary>Compare avec la version annoncée par un autre joueur : positif si elle est plus récente, 0 si elle est identique ou illisible.</summary>
    public static int Compare(string? other) => Version.TryParse(other, out var o) && o.Build >= 0 ? new Version(o.Major, o.Minor, o.Build).CompareTo(Version.Parse(Current)) : 0;

    /// <summary>Une autre fenêtre du même programme : l'installation la fermerait, avec la partie en cours.</summary>
    public static bool RunningTwice()
    {
        using var me = Process.GetCurrentProcess(); bool found = false;
        foreach (var p in Process.GetProcessesByName(me.ProcessName))
        {
            try { found |= p.Id != me.Id && string.Equals(p.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            finally { p.Dispose(); }
        }
        return found;
    }

    /// <summary>Les notes de version sont écrites en Markdown : on n'en garde que le texte.</summary>
    public static string PlainNotes(string? markdown)
    {
        var lines = (markdown ?? "").Split('\n').Select(l => l.Trim().Replace("**", "").Replace("`", "")).Where(l => l.Length > 0 && !l.StartsWith('#')).Select(l => l.StartsWith("- ") || l.StartsWith("* ") ? "• " + l[2..] : l);
        var text = new string(string.Join('\n', lines).Where(c => c == '\n' || !char.IsControl(c)).ToArray()); return text.Length > 1500 ? text[..1500] + "…" : text;
    }
}

/// <summary>Mises à jour publiées dans les « Releases » du dépôt GitHub, installées par Velopack.</summary>
sealed class VelopackFeed : IUpdateFeed
{
    UpdateManager? _manager; readonly TimeSpan _silence = TimeSpan.FromSeconds(60);
    public VelopackFeed() { }
    internal VelopackFeed(UpdateManager manager, TimeSpan silence) { _manager = manager; _silence = silence; }
    // POKECOOP_MAJ : dossier ou adresse d'essai à la place de GitHub.
    UpdateManager Manager => _manager ??= Environment.GetEnvironmentVariable("POKECOOP_MAJ") is { Length: > 0 } test ? new(test) : new(new GithubSource(Updates.Repository, null, false));
    public bool CanInstall { get { try { return Manager.IsInstalled; } catch (Exception e) { AppState.Log("[mise à jour] " + e.Message); return false; } } }
    public async Task<NewVersion?> Find()
    {
        var found = await Manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(20)); if (found == null) return null;
        return new(found.TargetFullRelease.Version.ToString(), Updates.PlainNotes(found.TargetFullRelease.NotesMarkdown), found);
    }
    public async Task Download(NewVersion version, IProgress<double> progress, CancellationToken ct)
    {
        // Une connexion perdue sans prévenir laisserait attendre très longtemps : on abandonne quand plus rien n'arrive. On attend la fin réelle, pour que le verrou soit rendu et qu'un nouvel essai marche.
        using var stalled = new CancellationTokenSource(_silence); using var both = CancellationTokenSource.CreateLinkedTokenSource(ct, stalled.Token); int last = -1;
        void Report(int p) { if (p == last) return; last = p; if (!stalled.IsCancellationRequested) stalled.CancelAfter(_silence); progress.Report(p / 100.0); }
        try { await Manager.DownloadUpdatesAsync((UpdateInfo)version.Source!, Report, both.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("Le téléchargement n'avance plus."); }
    }
    public void InstallAfterExit(NewVersion version) => Manager.WaitExitThenApplyUpdates(((UpdateInfo)version.Source!).TargetFullRelease, silent: false, restart: true);
}
