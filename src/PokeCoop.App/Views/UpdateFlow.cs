using System.Windows;
using System.Windows.Controls;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
namespace PokeCoop.App.Views;

/// <summary>Proposer, télécharger et installer une nouvelle version, sans jamais interrompre une partie.</summary>
static class UpdateFlow
{
    /// <summary>Au lancement : un PC hors ligne ou GitHub en panne ne dérange pas le joueur.</summary>
    public static async Task SearchQuietly()
    {
        try { if (await Updates.Search() != null && MainWindow.Current is { InGame: false, Shown: Library home }) home.Refresh(); }
        catch (Exception e) { AppState.Log("[mise à jour] recherche : " + e.Message); }
    }

    /// <summary>Depuis les réglages : la réponse est toujours affichée.</summary>
    public static async Task SearchNow()
    {
        var w = MainWindow.Current; if (!Updates.Feed.CanInstall) { await OfferDownload("Cette copie de PokeCoop ne sait pas se mettre à jour toute seule. Installe une fois la dernière version : les suivantes s'installeront d'un clic. Tes parties sont gardées."); return; }
        NewVersion? found;
        try { found = await w.Busy("Recherche d'une mise à jour", (_, _, _) => Updates.Search()); }
        catch (Exception e) { AppState.Log("[mise à jour] recherche : " + e); w.Toast("Impossible de chercher une mise à jour. Vérifie ta connexion et réessaie.", NoticeKind.Warn); return; }
        if (found == null) w.Toast($"PokeCoop {Updates.Current} est la dernière version.", NoticeKind.Good); else await Offer(found);
    }

    static async Task OfferDownload(string text)
    {
        if (await MainWindow.Current.Ask("Mise à jour", text, "Ouvrir la page", "Fermer") == 0) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updates.DownloadPage) { UseShellExecute = true });
    }

    static async Task Offer(NewVersion v)
    {
        if (await MainWindow.Current.Ask($"PokeCoop {v.Version}", (v.Notes == "" ? "Une nouvelle version est disponible." : v.Notes) + "\n\nPokeCoop se ferme, s'installe et se rouvre. Tes parties ne bougent pas.", "Installer et redémarrer", "Plus tard") == 0) await Install(v);
    }

    public static async Task Install(NewVersion v)
    {
        var w = MainWindow.Current;
        if (w.InGame) { w.Toast("Quitte d'abord ta partie : la mise à jour ferme PokeCoop.", NoticeKind.Warn); return; }
        if (Updates.RunningTwice()) { w.Toast("PokeCoop est ouvert deux fois. Ferme l'autre fenêtre, puis recommence.", NoticeKind.Warn); return; }
        try
        {
            await w.Busy($"PokeCoop {v.Version}", async (s, p, ct) => { s.Report("Téléchargement…"); await Updates.Feed.Download(v, p, ct); return true; });
            Updates.Feed.InstallAfterExit(v);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { AppState.Log("[mise à jour] installation : " + e); w.Toast("La mise à jour n'a pas pu être téléchargée. Rien n'a changé, tu peux réessayer.", NoticeKind.Bad); return; }
        w.Close();
    }

    /// <summary>Bandeau de la bibliothèque, ou null s'il n'y a rien à proposer.</summary>
    public static FrameworkElement? Banner(Action refresh)
    {
        if (Updates.Available is not { } v) return null;
        var text = Ui.T($"PokeCoop {v.Version} est disponible", 21); text.VerticalAlignment = VerticalAlignment.Center;
        var buttons = Ui.H(0, Ui.Btn("Installer et redémarrer", () => Install(v), "Télécharge la nouvelle version, ferme PokeCoop et le rouvre. Tes parties ne bougent pas.", "Main", size: 19),
            Ui.Btn("Nouveautés", () => Offer(v), "Ce qui change dans cette version.", size: 19),
            Ui.Btn("Plus tard", () => { Updates.Postpone(); refresh(); }, "PokeCoop le proposera au prochain lancement.", size: 19));
        return Ui.Frame(Ui.G("", "*,Auto", text.At(0, 0), buttons.At(0, 1)), pad: new(16, 4, 6, 4)).M(0, 0, 0, 12);
    }

    /// <summary>L'hôte n'a pas la même version. Vrai s'il faut continuer à entrer dans le salon.</summary>
    public static async Task<bool> JoinWith(string hostVersion)
    {
        int gap = Updates.Compare(hostVersion); if (gap == 0) return true; var w = MainWindow.Current; var host = Version.Parse(hostVersion).ToString(3);
        if (gap < 0) { w.Toast($"L'hôte a une version plus ancienne ({host}, toi {Updates.Current}). Certains réglages du salon peuvent manquer.", NoticeKind.Warn); return true; }
        int choice = await w.Ask("Version différente", $"L'hôte utilise PokeCoop {host}, toi {Updates.Current}. Vous pouvez jouer, mais certains réglages du salon ne marcheront pas chez toi.", "Mettre à jour", "Rejoindre quand même", "Annuler");
        if (choice == 0) await SearchNow();
        return choice == 1;
    }
}
