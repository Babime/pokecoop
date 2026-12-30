using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Views;

public sealed class HomePage : Page
{
    public override string Menu => "accueil";
    public override string Hint => AppState.Library.Count == 0 ? "Commence par ajouter une ROM : bouton ci-dessus, ou glisse le fichier dans la fenêtre." : "CONTINUER relance ton dernier monde.";
    public override void Refresh()
    {
        var w = MainWindow.Current; var last = Worlds.Last(); var s = AppState.Settings;
        var scene = new Grid { Height = 176, ClipToBounds = true };
        var land = Ui.Pic(PixelArt.Landscape(288, 60, DateTime.Now.DayOfYear + 7, DateTime.Now.TimeOfDay.TotalHours), 1); land.Width = land.Height = double.NaN; land.Stretch = Stretch.UniformToFill; scene.Children.Add(land);
        var team = Ui.H(10, Ui.Avatar(s.Look, 4)); team.HorizontalAlignment = HorizontalAlignment.Right; team.VerticalAlignment = VerticalAlignment.Bottom; team.Margin = new(0, 0, 90, 8); scene.Children.Add(team);
        var go = last == null ? null : Ui.Btn(last.Started ? "Continuer" : "Commencer", w.Continue, $"Lance « {last.Name} ».", "Main", "jouer", 26).M(-4, 10); if (go != null) { go.HorizontalAlignment = HorizontalAlignment.Left; go.Width = 230; }
        scene.Children.Add(Ui.V(2, Ui.T(last == null ? s.PlayerName : last.LastPlace != "" ? Names.Place(last.LastPlace) : last.Game.Title, 34), Ui.T(last == null ? (AppState.Library.Count == 0 ? "Ajoute un jeu pour commencer l'aventure." : "Crée ton premier monde.") : last.Party.Count > 0 ? $"Équipe : {string.Join(", ", last.Party.Take(3).Select(p => Names.Mon(p.Nickname, p.SpeciesName, p.NationalDex)))}{(last.Party.Count > 3 ? "…" : "")}" : last.Started ? "Prêt pour la suite ?" : "Une nouvelle aventure t'attend.", 24, Ui.Yellow), go).M(16, 10));
        var right = last == null ? null : Ui.H(20, Ui.T("TEMPS", 16, Ui.Muted), Ui.T(last.PlayTimeText, 23).M(-12), last.Badges < 0 ? null : Ui.T("BADGES", 16, Ui.Muted), last.Badges < 0 ? null : Ui.T(last.Badges.ToString(), 23).M(-12));
        var banner = Ui.Panel(last?.Name ?? "BIENVENUE", "coeur", scene, right, green: true, pad: new(0));

        UIElement body;
        if (AppState.Library.Count == 0)
            body = Ui.Panel("Pour commencer", "etoile", Ui.V(8, Ui.T("PokeCoop ne fournit aucun jeu. Utilise les copies de tes propres cartouches : .gba, .gb, .gbc, .nds ou .zip.", 20, wrap: true), Ui.Btn("Ajouter une ROM", Library.Browse, "Choisis un ou plusieurs fichiers sur ton PC.", "Main", "plus", 24), Ui.Btn("Rejoindre un ami", () => w.Open("coop"), "Tu as reçu un code d'invitation ? C'est par ici.", "Card", "coop", 24)), pad: new(14));
        else
        {
            var all = Worlds.All(); var grid = new UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Top }; grid.Children.Add(Ui.Btn("Nouveau monde", () => w.Go(new NewWorldPage()), "Un jeu, des règles, un mélange ou un de tes presets.", "Card", "plus", 23));
            foreach (var x in all.Where(x => x.Key != last?.Key).Take(5)) { var b = WorldsPage.Line(x); b.Click += (_, _) => w.Go(new WorldsPage(x.Key)); grid.Children.Add(b); }
            body = Ui.Panel("Mes mondes", "globe", Ui.Scroll(grid), Ui.T(all.Count.ToString(), 21));
        }
        Content = Ui.G("Auto,Auto,*", "", UpdateFlow.Banner(Refresh)?.At(0), banner.At(1), ((FrameworkElement)body).M(0, 12).At(2));
    }
}

public sealed class Library : Page
{
    public override string Menu => "jeux";
    public override string Hint => "Glisse une ROM, un patch (.ips, .bps, .ups, .xdelta) ou une sauvegarde dans la fenêtre pour l'ajouter.";
    public override void Refresh()
    {
        var grid = new UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Top };
        // Une copie mélangée appartient à son monde : elle se retrouve dans Mondes, pas ici.
        var games = AppState.Library.Where(g => !g.Randomized).OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList(); foreach (var g in games) grid.Children.Add(Card(g, false));
        var top = Ui.H(4, Ui.Btn("Ajouter une ROM", Browse, "Ajoute un ou plusieurs jeux : .gba, .gb, .gbc, .nds ou .zip.", "Main", "plus"), Ui.Btn("Appliquer un patch", () => Patch(null, null), "Crée un nouveau jeu à partir d'une ROM et d'un patch de fan.", "Card", "note"));
        var (mixes, bytes) = Mixes.OnDisk(true); var space = mixes == 0 ? null : Ui.Row("Jeux mélangés de tes mondes", () => $"{mixes} · {Mixes.Size(bytes)}", Free, "PokeCoop garde une copie du jeu par mélange, et retire celles dont plus aucun monde ne se sert. Clique pour libérer toute la place.");
        Content = Ui.Panel("Mes jeux", "jeux", Ui.G("Auto,*,Auto", "", top.At(0), space?.At(2), (games.Count == 0 ? (UIElement)Ui.T("Aucun jeu pour l'instant.", 22, Ui.Muted).M(10, 20) : Ui.Scroll(grid)).At(1)), Ui.T(games.Count.ToString(), 21));
    }
    async Task Free()
    {
        var w = MainWindow.Current; var (n, bytes) = Mixes.OnDisk(true);
        if (await w.Ask("Libérer la place ?", $"{(n == 1 ? "La copie mélangée est effacée" : $"Les {n} copies mélangées sont effacées")} : {Mixes.Size(bytes)} en moins sur ton disque.\n\nTes mondes et tes sauvegardes ne bougent pas. PokeCoop refait la même copie quand tu rejoues à un monde : ce lancement-là est un peu plus long.", "Libérer", "Annuler") != 0) return;
        var done = Mixes.Free(); w.Toast(done.Count == 0 ? "Rien n'a pu être effacé : le jeu est peut-être ouvert." : $"{Mixes.Size(done.Bytes)} libérés.", done.Count == 0 ? NoticeKind.Warn : NoticeKind.Good); Refresh();
    }
    /// <summary>Prévient avant de télécharger l'outil, si la copie d'un monde doit être refaite sans lui.</summary>
    static async Task<bool> CanStart(GameEntry g) => !Mixes.Absent(g) || !Mixes.CanRemake(g) || PlaySession.Randomizer.IsInstalled
        || await MainWindow.Current.Ask("Module à télécharger", "Le mélange de ce monde doit être refait. PokeCoop va télécharger Universal Pokémon Randomizer FVX, un logiciel libre, depuis GitHub (41 Mo, une seule fois).", "Télécharger", "Annuler") == 0;


    public static Button Card(GameEntry g, bool play)
    {
        var img = Ui.Load(AppState.CoverPath(g), 128); double w = 96, h = g.System == GameSystem.NintendoDS ? 72 : 64;
        FrameworkElement pic = img == null ? new Border { Width = w, Height = h, Background = Ui.NavyDark, Child = Ui.Icon("jeux", 3) } : new Image { Source = img, Width = w, Height = h, Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.NearestNeighbor); pic.VerticalAlignment = VerticalAlignment.Center;
        var tags = Ui.H(8, Ui.T(g.SystemName, 16, Ui.Muted), g.Randomized ? Ui.T("RANDOMISÉ", 15, Ui.Hex("#C9A0FF")) : null, g.Challenge is { Mode: not ChallengeMode.None } ? Ui.T("NUZLOCKE", 15, Ui.Red) : null, g.Missing ? Ui.T("FICHIER ABSENT", 15, Ui.Red) : null);
        var b = Ui.Btn(Ui.G("", "Auto,*", new Border { BorderBrush = Ui.Outline, BorderThickness = new(2), Child = pic, VerticalAlignment = VerticalAlignment.Center }.At(0, 0), Ui.V(1, Ui.T(g.Title, 23), tags, Ui.T(g.PlayTimeText, 16, Ui.Muted)).M(12).At(0, 1)),
            () => MainWindow.Current.Go(new GamePage(g)), $"{g.Title} — {g.SystemName}, {g.PlayTimeText.ToLower()}.{(g.LastPlace != "" ? " Dernier lieu : " + Names.Place(g.LastPlace) + "." : "")}"); b.Name(g.Title); b.MinHeight = 98; return b;
    }

    public static Task Browse()
    {
        var d = new OpenFileDialog { Multiselect = true, Title = "Ajouter des jeux", Filter = "Jeux et archives|*.gba;*.gb;*.gbc;*.nds;*.zip|Tous les fichiers|*.*" };
        return d.ShowDialog(MainWindow.Current) == true ? AddFiles(d.FileNames) : Task.CompletedTask;
    }
    public static async Task AddFiles(string[] files)
    {
        var w = MainWindow.Current; GameEntry? last = null; int added = 0;
        foreach (var f in files)
        {
            var ext = Path.GetExtension(f).ToLowerInvariant();
            try
            {
                if (RomFile.PatchExtensions.Contains(ext)) { await Patch(null, f); continue; }
                if (ext is ".sav" or ".dsv" or ".srm") { if (await PickGame("Pour quel jeu est cette sauvegarde ?") is { } g) { await ImportSave(g, f); last = g; } continue; }
                if (ext == ".rnqs") { w.Go(new RandomizerPage(null, f)); return; }
                if (ext == GamePreset.Extension) { if (await PresetsPage.Import(f) is { } preset) w.Go(new PresetsPage(preset.Path)); continue; }
                last = await w.Busy("Ajout du jeu", (s, _, _) => { s.Report(Path.GetFileName(f)); return Task.Run(() => AppState.AddRom(f)); }); added++;
            }
            catch (Exception e) when (e is not OperationCanceledException) { AppState.Log("[ajout] " + e); w.Toast($"{Path.GetFileName(f)} : {e.Message}", NoticeKind.Bad); }
        }
        if (added > 0) w.Toast(added == 1 ? $"{last!.Title} est dans ta bibliothèque." : $"{added} jeux ajoutés.", NoticeKind.Good);
        w.UpdateWho(); if (last != null && added <= 1) w.Go(new GamePage(last)); else if (added > 0) w.Go(new Library());
    }
    public static async Task<GameEntry?> PickGame(string title, Func<GameEntry, bool>? filter = null, string? text = null)
    {
        var l = AppState.Library.Where(g => !g.Missing && !g.Randomized && (filter == null || filter(g))).OrderByDescending(g => g.LastActivity).ToList();
        if (l.Count == 0) { await MainWindow.Current.Ask(title, "Aucun jeu compatible dans ta bibliothèque. Ajoute d'abord une ROM.", "D'accord"); return null; }
        var i = await MainWindow.Current.Pick(title, l.Select(g => $"{g.Title}  ({g.SystemName})").ToList(), -1, text); return i < 0 ? null : l[i];
    }
    public static Task ImportSave(GameEntry g, string? file = null) => ImportSave(new World(g, null), file);
    public static async Task ImportSave(World x, string? file = null)
    {
        file ??= Dialogs.Open("Importer une sauvegarde", "Sauvegardes|*.sav;*.dsv;*.srm;*.sa1|Tous les fichiers|*.*"); if (file == null) return; Directory.CreateDirectory(x.Saves.Directory);
        if (File.Exists(x.Saves.SavPath) && await MainWindow.Current.Ask("Remplacer la sauvegarde ?", $"« {x.Name} » a déjà une sauvegarde. L'ancienne sera gardée dans les copies de secours.", "Remplacer", "Annuler") != 0) return;
        x.Saves.Import(file); MainWindow.Current.Toast($"Sauvegarde importée dans « {x.Name} ».", NoticeKind.Good);
    }
    public static Task ExportSave(World x) { if (Dialogs.Save("Exporter la sauvegarde", x.Name + ".sav", "Sauvegarde|*.sav") is { } f) { File.Copy(x.Saves.SavPath, f, true); MainWindow.Current.Toast("Sauvegarde exportée.", NoticeKind.Good); } return Task.CompletedTask; }
    public static async Task Backups(World x)
    {
        var w = MainWindow.Current; var saves = x.Saves; var l = saves.Backups(); if (l.Count == 0) { w.Toast("Aucune copie de secours pour l'instant."); return; }
        var i = await w.Pick("Copies de secours", l.Select(f => DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd_HH-mm-ss", null, 0, out var d) ? d.ToString("dddd d MMMM yyyy 'à' HH:mm") : Path.GetFileName(f)).ToList(), -1, "Choisis une version à remettre en place. La sauvegarde actuelle sera gardée aussi.");
        if (i >= 0) { saves.Import(l[i]); w.Toast("Ancienne sauvegarde remise en place.", NoticeKind.Good); }
    }
    public static async Task Patch(GameEntry? g, string? file)
    {
        var w = MainWindow.Current;
        if (file == null) { var d = new OpenFileDialog { Title = "Choisir le patch", Filter = "Patchs|*.ips;*.bps;*.ups;*.xdelta;*.vcdiff|Tous les fichiers|*.*" }; if (d.ShowDialog(w) != true) return; file = d.FileName; }
        g ??= await PickGame("Sur quel jeu appliquer ce patch ?", text: "Prends la ROM indiquée par l'auteur du patch."); if (g == null) return;
        var name = await w.Prompt("Nom du nouveau jeu", "Le jeu d'origine n'est pas modifié.", Path.GetFileNameWithoutExtension(file), "Créer", 60); if (string.IsNullOrWhiteSpace(name)) return;
        if (!await CanStart(g)) return;
        var e = await w.Busy("Application du patch", async (s, p, ct) => { await Mixes.Ready(g, s, p, ct); return await Task.Run(() =>
        {
            Directory.CreateDirectory(AppState.RomsDir); var o = Path.Combine(AppState.RomsDir, PlaySession.Safe(name) + Path.GetExtension(g.RomPath)); if (File.Exists(o)) o = Path.Combine(AppState.RomsDir, $"{PlaySession.Safe(name)} {DateTime.Now:HHmmss}{Path.GetExtension(g.RomPath)}");
            RomPatcher.ApplyFile(g.RomPath, file, o); return AppState.AddRom(o, name.Trim());
        }); });
        w.UpdateWho(); w.Toast($"{e.Title} est prêt.", NoticeKind.Good); w.Go(new GamePage(e));
    }

    public static async Task Play(GameEntry g, bool resume = true, RunEntry? run = null)
    {
        if (!await CanStart(g)) return;
        try { MainWindow.Current.StartPlay(await MainWindow.Current.Busy("Démarrage", (st, p, ct) => { st.Report(run?.Name ?? g.Title); return PlaySession.Solo(g, resume, run, st, p, ct); })); }
        catch (PokeCoop.Randomizer.RandomizerException e) { AppState.Log("[randomizer] " + e.Message + "\n" + e.Details); await MainWindow.Current.Ask("Le mélange a échoué", e.Message, "D'accord"); }
    }
}

public sealed class GamePage(GameEntry g) : Page
{
    public override string Menu => "jeux";
    public override string Hint => $"{g.Title} — {g.SystemName}, {g.PlayTimeText.ToLower()}.";
    public override void Refresh()
    {
        var w = MainWindow.Current; var saves = AppState.Saves(g); var core = AppState.CoreFor(g, false, RoomMode.SharedWorld);
        var resume = File.Exists(saves.ResumePath(core.Id)); var original = g.BaseSha1 == null ? g : AppState.Library.FirstOrDefault(x => x.Sha1 == g.BaseSha1);
        var pic = Ui.Load(AppState.CoverPath(g)); FrameworkElement cover = pic == null ? new Border { Height = 180, Background = Ui.NavyDark, Child = Ui.Icon("jeux", 7) } : new Image { Source = pic, Height = 210, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(cover, BitmapScalingMode.NearestNeighbor);
        var party = new UniformGrid { Columns = 1 }; foreach (var p in g.Party.Take(6)) party.Children.Add(MonLine(p));
        var left = Ui.V(10, Ui.Frame(cover, back: Ui.NavyDark), Ui.Btn(resume ? "Reprendre" : "Jouer", () => Library.Play(g), resume ? "Reprend exactement là où tu t'es arrêté." : "Lance le jeu.", "Main", "jouer", 27), Ui.Btn("Jouer avec des amis", () => { w.Go(new CoopPage(g)); }, "Ouvre un salon avec ce jeu.", "Card", "coop", 23), party);
        var o = new StackPanel();
        void Add(UIElement e) => o.Children.Add(e); void Title(string t) => Add(Ui.T(t, 17, Ui.Muted).M(12, 10, 0, 2));
        Title("PARTIE");
        if (resume) Add(Ui.Row("Redémarrer depuis la sauvegarde", () => "", () => Library.Play(g, false), "Ignore la reprise automatique et passe par l'écran titre."));
        Add(Ui.Row("Défi Nuzlocke (solo)", () => g.Challenge is { Mode: ChallengeMode.Nuzlocke } c ? ChallengeEditor.Describe(c) : "Désactivé", Solo, "Une seule capture par zone, et un Pokémon K.O. est perdu. PokeCoop tient le tableau pour toi."));
        Add(Ui.Row("Codes de triche", () => g.Cheats.Count == 0 ? "Aucun" : $"{g.Cheats.Count(c => c.Enabled)}/{g.Cheats.Count} actifs", Cheats, "GameShark, Action Replay ou CodeBreaker."));
        Add(Ui.Choice("Moteur d'émulation", [((string?)null, "Automatique (conseillé)"), .. CoreCatalog.For(g.System).Select(c => ((string?)c.Id, c.DisplayName))], () => g.CoreId, v => { g.CoreId = v; AppState.SaveLibrary(); }, "Automatique choisit le plus fidèle en solo, et celui qui gère le câble link en salon."));
        Title("MONDES DE CE JEU");
        Add(Ui.Row("Nouveau monde", () => "", () => { w.Go(new NewWorldPage(null, g)); return Task.CompletedTask; }, "Une aventure neuve sur ce jeu, avec sa propre sauvegarde. Celle d'ici ne bouge pas."));
        foreach (var r in g.Runs.OrderByDescending(r => r.LastPlayed)) Add(Ui.Row(r.Name, () => $"{(r.Rules.Mode == ChallengeMode.None ? "Sans défi" : ChallengeEditor.Describe(r.Rules))}{(r.Badges > 0 ? $" · {r.Badges} badge{(r.Badges > 1 ? "s" : "")}" : "")}", () => { w.Go(new WorldsPage(new World(g, r).Key)); return Task.CompletedTask; }, $"{(r.OwnSave ? "Partie à part" : "Sur ta partie habituelle")}. {(r.LastPlayed == default ? "Pas encore commencé" : $"Dernière séance : {r.LastPlayed:d MMMM}")}{(r.LastPlace != "" ? ", " + Names.Place(r.LastPlace) : "")}."));
        Title("SAUVEGARDE");
        Add(Ui.Row("Importer une sauvegarde", () => ".sav, .dsv", async () => { await Library.ImportSave(g); Refresh(); }, "Continue une partie commencée ailleurs. L'ancienne est gardée en secours."));
        if (File.Exists(saves.SavPath))
        {
            Add(Ui.Row("Exporter la sauvegarde", () => ".sav", () => Library.ExportSave(new(g, null)), "Format standard, lu par tous les émulateurs."));
            Add(Ui.Row("Copies de secours", () => saves.Backups().Count.ToString(), async () => { await Library.Backups(new(g, null)); Refresh(); }, "PokeCoop garde les 12 dernières versions de ta sauvegarde."));
            Add(Ui.Row("Supprimer cette partie", () => "", () => WorldsPage.Delete(new(g, null)), "Retire la partie habituelle et sa sauvegarde. Tu pourras la récupérer dans Mondes."));
        }
        Title("JEU");
        if (g.Randomized) Add(Ui.Row("Version randomisée", () => $"Graine {g.Seed:X}", async () => { var i = await w.Ask("Version randomisée", $"Graine : {g.Seed}\nJeu d'origine : {original?.Title ?? "plus dans ta bibliothèque"}\n\nTes amis obtiennent exactement la même version en rejoignant ton salon : rien à leur envoyer.", "Copier la graine", "Refaire un mélange", "Fermer"); if (i == 0) AppState.Copy(g.Seed.ToString()); else if (i == 1 && original != null) w.Go(new RandomizerPage(original, null, g.RandomizerJson)); }, "Voir la graine ou relancer un autre mélange avec les mêmes réglages."));
        else Add(Ui.Row("Randomiser ce jeu", () => "", () => { w.Go(new RandomizerPage(g)); return Task.CompletedTask; }, "Crée une copie mélangée. Le jeu d'origine ne change pas."));
        Add(Ui.Row("Appliquer un patch", () => "", () => Library.Patch(g, null), "Pour jouer à un hack : .ips, .bps, .ups ou .xdelta."));
        Add(Ui.Row("Renommer", () => "", async () => { var n = await w.Prompt("Renommer", "", g.Title, max: 60); if (!string.IsNullOrWhiteSpace(n)) { g.Title = n.Trim(); AppState.SaveLibrary(); Refresh(); } }));
        Add(Ui.Row("Ouvrir le dossier de la partie", () => "", () => { Directory.CreateDirectory(AppState.GameDir(g)); System.Diagnostics.Process.Start("explorer.exe", $"\"{AppState.GameDir(g)}\""); return Task.CompletedTask; }));
        Add(Ui.Row("Retirer de la bibliothèque", () => "", async () => { if (await w.Ask("Retirer ce jeu ?", $"{g.Title} et ses mondes disparaissent des listes. La ROM et tes sauvegardes restent sur ton PC : ajoute la même ROM pour tout retrouver.", "Retirer", "Annuler") == 0) { AppState.Remove(g); w.Open("jeux"); } }));
        Content = Ui.G("", "330,*", Ui.Scroll(left).At(0, 0), Ui.Panel(g.Title, "jeux", Ui.Scroll(o), Ui.T(g.SystemName, 18, Ui.Muted), pad: new(4, 2, 4, 6)).M(14).At(0, 1));
    }
    public static FrameworkElement MonLine(PartyMon p)
    {
        var card = new Border { Background = Ui.Navy, BorderBrush = Ui.BlueDeep, BorderThickness = new(2), Padding = new(9, 4, 9, 5), Margin = new(0, 0, 0, 4) };
        if (p.Egg) { card.Child = Ui.T("Œuf", 18); return card; }

        var name = Ui.T((p.Shiny ? "★ " : "") + Names.Mon(p.Nickname, p.SpeciesName, p.NationalDex), 19, p.Hp == 0 ? Ui.Red : null);
        var level = Ui.T($"N.{p.Level}  {p.Hp}/{p.MaxHp}", 16, Ui.Muted);
        string values = p.IVs switch
        {
            { UsesDvs: true } dv => $"DV / 15 · PV {dv.Hp} · Atq {dv.Attack} · Déf {dv.Defense} · Spé {dv.SpecialAttack} · Vit {dv.Speed}",
            { } iv => $"IV / 31 · PV {iv.Hp} · Atq {iv.Attack} · Déf {iv.Defense} · Atq Spé {iv.SpecialAttack} · Déf Spé {iv.SpecialDefense} · Vit {iv.Speed}",
            null => "IV indisponibles"
        };
        card.Child = Ui.V(2, Ui.G("", "*,Auto", name.At(0, 0), level.At(0, 1)), new HpBar(p.Hp, p.MaxHp), Ui.T(values, 15, Ui.Muted, wrap: true));
        if (p.Friendship is { } f) ((Panel)card.Child).Children.Add(Ui.T($"Bonheur {f} / 255", 15, Ui.Muted));
        return card;
    }

    /// <summary>Défi solo. Le tableau d'un défi coupé est gardé : on demande avant de le reprendre ou d'en commencer un autre.</summary>
    async Task Solo()
    {
        var w = MainWindow.Current; var r = await ChallengeEditor.Edit(g.Challenge ?? new(ChallengeMode.Nuzlocke), false); if (r == null) return; var file = PlaySession.ChallengeFile(g);
        if (g.Challenge == null && r.Mode != ChallengeMode.None && File.Exists(file))
        {
            var k = await w.Ask("Un tableau existe déjà", "Ce jeu a déjà un tableau de défi. Veux-tu le reprendre, ou repartir d'un tableau vide ? L'ancien sera gardé dans le dossier de la partie.", "Reprendre", "Repartir de zéro", "Annuler");
            if (k is not (0 or 1)) return; if (k == 1) File.Move(file, Path.Combine(AppState.GameDir(g), $"defi {DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json"));
        }
        g.Challenge = r.Mode == ChallengeMode.None ? null : r; AppState.SaveLibrary(); Refresh();
    }
    async Task Cheats()
    {
        var w = MainWindow.Current; var list = new StackPanel();
        void Fill()
        {
            list.Children.Clear(); if (g.Cheats.Count == 0) list.Children.Add(Ui.T("Aucun code. Ils s'activent au prochain lancement du jeu.", 19, Ui.Muted, true).M(8, 8));
            foreach (var c in g.Cheats) list.Children.Add(Ui.G("", "*,Auto", Ui.Toggle(c.Name, () => c.Enabled, v => { c.Enabled = v; AppState.SaveLibrary(); }, c.Code.ReplaceLineEndings(" ")).At(0, 0), Ui.Btn("Supprimer", () => { g.Cheats.Remove(c); AppState.SaveLibrary(); Fill(); }, size: 16).At(0, 1)));
        }
        Fill();
        await w.Sheet("Codes de triche", _ => { var s = Ui.Scroll(list); s.MaxHeight = 380; return Ui.V(8, s, Ui.Btn("Ajouter un code", async () => { var n = await w.Prompt("Nom du code", "", "", max: 40); if (string.IsNullOrWhiteSpace(n)) return; var c = await w.Prompt(n, "Colle le code, une ligne par ligne.", "", max: 4000, lines: true); if (string.IsNullOrWhiteSpace(c)) return; g.Cheats.Add(new() { Name = n.Trim(), Code = c.Trim() }); AppState.SaveLibrary(); Fill(); }, null, "Main", "plus"), Ui.T("Dans une partie partagée, les codes sont coupés pour que tout le monde garde la même partie.", 16, Ui.Muted, true)); });
        Refresh();
    }
}

/// <summary>Règles Nuzlocke / Soul Link, pour le solo et pour l'hôte d'un salon.</summary>
public static class ChallengeEditor
{
    static string S(int n) => n > 1 ? "s" : "";
    static string LivesText(ChallengeRules r) => r.Lives == 0 ? "Sans" : $"{r.Lives} {(r.LivesFor == LivesScope.WholeTeam ? "pour l'équipe" : "chacun")}";
    static string CapsText(ChallengeRules r) => r.LevelCaps switch { "" => "Aucune", LevelCaps.Auto => "Celles du jeu", var l => l };
    public static string Describe(ChallengeRules r) => r.Mode == ChallengeMode.None ? "Aucun" : ChallengePresets.All.FirstOrDefault(p => p.Rules == r)?.Name
        ?? (r.Mode == ChallengeMode.SoulLink ? "Soul Link" : "Nuzlocke") + (r.Lives > 0 ? $" · {r.Lives} vie{S(r.Lives)}" : " personnalisé");
    /// <summary>Les règles en clair, pour les lire avant d'entrer dans un salon.</summary>
    public static string Summary(ChallengeRules r)
    {
        if (r.Mode == ChallengeMode.None) return "Pas de défi : partie libre.";
        var l = new List<string> { r.Mode == ChallengeMode.SoulLink ? "Soul Link : une capture par zone, et vos captures sont liées. Si l'une tombe, l'autre aussi." : "Nuzlocke : une capture par zone, un Pokémon K.O. est perdu." };
        if (r.Lives > 0) l.Add(r.LivesFor == LivesScope.WholeTeam ? $"{r.Lives} vie{S(r.Lives)} pour toute l'équipe." : $"{r.Lives} vie{S(r.Lives)} chacun."); if (r.LevelCaps != "") l.Add("Limite de niveau jusqu'au prochain badge.");
        if (r.OnlyType != "") l.Add($"Type {Names.Type(r.OnlyType)} seulement."); if (r.NoLegendaries) l.Add("Pas de légendaire."); if (r.NoBattleItems) l.Add("Pas d'objet en combat (sur l'honneur)."); if (r.GymDuels) l.Add("Un duel entre vous après chaque arène."); if (r.EnforceDeaths) l.Add("Un Pokémon perdu ne se relève pas.");
        return "• " + string.Join("\n• ", l);
    }
    public static async Task<ChallengeRules?> Edit(ChallengeRules r, bool room)
    {
        var w = MainWindow.Current; var o = new StackPanel(); bool ok = false; void Again() => w.Dispatcher.BeginInvoke(Fill);
        void Title(string t) => o.Children.Add(Ui.T(t, 17, Ui.Muted).M(12, 8, 0, 2));
        void Fill()
        {
            o.Children.Clear();
            o.Children.Add(Ui.Row("Modèle", () => Describe(r), async () =>
            {
                var l = ChallengePresets.All.Where(p => room || p.Rules is { Mode: not ChallengeMode.SoulLink, GymDuels: false }).ToList(); var k = await w.Pick("Modèle de règles", ["Aucun défi", .. l.Select(p => $"{p.Name} — {p.Text}")], l.FindIndex(p => p.Rules == r) + 1);
                if (k >= 0) { r = k == 0 ? new() : l[k - 1].Rules; Again(); }
            }, "Un point de départ : chaque règle reste modifiable ensuite."));
            var modes = new List<(ChallengeMode, string)> { (ChallengeMode.None, "Aucun"), (ChallengeMode.Nuzlocke, "Nuzlocke") }; if (room) modes.Add((ChallengeMode.SoulLink, "Soul Link"));
            o.Children.Add(Ui.Choice("Défi", modes, () => r.Mode, v => { r = r with { Mode = v }; Again(); }));
            if (r.Mode == ChallengeMode.None) return;
            if (r.Mode == ChallengeMode.SoulLink)
            {
                Title("LIENS");
                o.Children.Add(Ui.Choice("Lier les Pokémon", [(LinkBy.Route, "Par zone"), (LinkBy.Order, "Par ordre de capture")], () => r.LinkBy, v => r = r with { LinkBy = v }, "Par zone : les captures d'une même route sont liées. Par ordre : la 3e capture de chacun est liée à la 3e des autres."));
                o.Children.Add(Ui.Toggle("Starters liés", () => r.StartersLinked, v => r = r with { StartersLinked = v }, "Les Pokémon de départ forment le premier lien."));
                o.Children.Add(Ui.Choice("Règle des types", [(TypeClause.Off, "Aucune"), (TypeClause.NoSharedPrimary, "Type principal différent"), (TypeClause.NoSharedType, "Aucun type en commun")], () => r.TypeClause, v => r = r with { TypeClause = v }, "Contrainte entre les Pokémon liés."));
            }
            Title("CAPTURES");
            o.Children.Add(Ui.Toggle("Commencer aux premières Poké Balls", () => r.StartAtFirstBalls, v => r = r with { StartAtFirstBalls = v }, "Avant d'avoir des Poké Balls, aucune zone n'est utilisée et aucun Pokémon n'est perdu."));
            o.Children.Add(Ui.Toggle("Doublons ignorés", () => r.DupesClause, v => r = r with { DupesClause = v }, "Croiser une espèce déjà capturée n'utilise pas la zone."));
            o.Children.Add(Ui.Toggle("Chromatiques libres", () => r.ShinyClause, v => r = r with { ShinyClause = v }, "Un chromatique peut toujours être capturé."));
            o.Children.Add(Ui.Toggle("Pas de légendaire", () => r.NoLegendaries, v => r = r with { NoLegendaries = v }, "Un légendaire croisé ne compte pas et n'utilise pas la zone."));
            o.Children.Add(Ui.Row("Un seul type", () => r.OnlyType == "" ? "Non" : Names.Type(r.OnlyType), async () => { var k = await w.Pick("Type autorisé", ["Tous les types", .. ChallengeEngine.TypeNames.Select(Names.Type)], r.OnlyType == "" ? 0 : ChallengeEngine.TypeNames.ToList().IndexOf(r.OnlyType) + 1); if (k >= 0) r = r with { OnlyType = k == 0 ? "" : ChallengeEngine.TypeNames[k - 1] }; }, "Un Pokémon sauvage d'un autre type n'utilise pas la zone."));
            Title("PERTES");
            o.Children.Add(Ui.Row("Vies", () => LivesText(r), async () => { var t = await w.Prompt("Vies", "Chaque Pokémon perdu coûte une vie. De 1 à 99, ou 0 pour jouer sans vies : le défi s'arrête alors quand toute l'équipe est tombée.", r.Lives.ToString(), max: 2); if (t == null) return; if (int.TryParse(t.Trim(), out var n) && n is >= 0 and <= 99) { r = r with { Lives = n }; Again(); } else w.Toast("Écris un nombre de 0 à 99.", NoticeKind.Warn); }));
            if (room && r.Lives > 0) o.Children.Add(Ui.Choice("Compteur de vies", [(LivesScope.EachPlayer, "Un par joueur"), (LivesScope.WholeTeam, "Commun")], () => r.LivesFor, v => { r = r with { LivesFor = v }; Again(); }, r.Mode == ChallengeMode.SoulLink ? "Commun : chaque Pokémon perdu compte, donc une paire liée coûte une vie par joueur." : "Commun : les pertes de tout le monde se cumulent."));
            o.Children.Add(Ui.Toggle("Un Pokémon perdu ne se relève pas", () => r.EnforceDeaths, v => r = r with { EnforceDeaths = v }, "Même soigné, il retombe à zéro PV. PokeCoop l'écrit dans la partie, seulement sur les jeux bien reconnus."));
            Title("DIFFICULTÉ");
            o.Children.Add(Ui.Row("Limite de niveau", () => CapsText(r), async () =>
            {
                var k = await w.Pick("Limite de niveau", ["Aucune", "Celles du jeu — le niveau du meilleur Pokémon du prochain champion", "Ma liste…"], r.LevelCaps switch { "" => 0, LevelCaps.Auto => 1, _ => 2 }, "Le gain d'XP en combat est bloqué au niveau limite sur Émeraude française et Noir 2 anglaise, randomisées ou non, et sur Émeraude anglaise d'origine, en solo et en monde partagé. Sur les autres jeux, la limite est indicative."); if (k is 0 or 1) r = r with { LevelCaps = k == 0 ? "" : LevelCaps.Auto }; if (k != 2) return;
                var t = await w.Prompt("Ma liste", "Un niveau par badge, dans l'ordre, puis celui de la Ligue.", r.LevelCaps is "" or LevelCaps.Auto ? "14, 22, 26, 32, 37, 41, 44, 50, 62" : r.LevelCaps, max: 100); if (t == null) return; if (LevelCaps.Parse(t) is { } l) r = r with { LevelCaps = string.Join(", ", l) }; else w.Toast("Écris des nombres de 1 à 100, séparés par des virgules.", NoticeKind.Warn);
            }, room ? "En salon, la limite suit le joueur qui a le moins de badges." : "Aucun Pokémon au-dessus de l'as du prochain champion."));
            o.Children.Add(Ui.Toggle("Pas d'objet en combat", () => r.NoBattleItems, v => r = r with { NoBattleItems = v }, "Sur l'honneur : PokeCoop rappelle la règle mais ne peut pas la vérifier."));
            if (room) o.Children.Add(Ui.Toggle("Duel après chaque arène", () => r.GymDuels, v => r = r with { GymDuels = v }, "Dès que tout le monde a le badge, PokeCoop annonce le duel. Il se joue par câble link."));
        }
        Fill(); await w.Sheet("Règles du défi", end => { var s = Ui.Scroll(o); s.Height = 440; return Ui.V(10, s, Ui.Btn("Valider", () => { ok = true; end(); }, null, "Main")); }, 760); return ok ? r : null;
    }
}
