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

/// <summary>L'écran principal : une carte par jeu du dossier du joueur, la dernière partie à portée de clic, et de quoi rejoindre un ami.</summary>
public sealed class Library : Page
{
    public override string Menu => "jeux";
    public override string Hint => AppState.Games.Any() ? "Clique sur un jeu pour voir tout ce que tu peux y faire. Une ROM glissée dans la fenêtre s'ajoute aussi." : "Choisis le dossier où tu ranges tes ROM : chaque jeu aura sa carte ici.";
    public override UIElement? Start => _start;
    Button? _start; TextBox? _code; string _typed = "", _search = ""; readonly ContentControl _status = new() { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch }; ContentControl _games = new();

    public override void Refresh()
    {
        _start = null; var games = AppState.Games.ToList(); if (_status.Parent is Panel p) p.Children.Remove(_status);
        var top = Ui.G("", "*,372", Hero(games.Count > 0).At(0, 0), Join().M(10).At(0, 1)); top.Height = 136;
        _games = new() { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch }; Fill(games); Status();
        Content = Ui.G("Auto,Auto,*", "", UpdateFlow.Banner(Refresh)?.At(0), top.At(1), Ui.Panel("Mes jeux", "jeux", Ui.G("*,Auto", "", _games.At(0), _status.At(1)), Tools(games.Count), pad: new(6, 4, 6, 4)).M(0, 10).At(2));
    }

    // ---- Dernière partie et invitation ---------------------------------------------------------
    FrameworkElement Hero(bool any)
    {
        var w = MainWindow.Current; var last = Worlds.Last(); var s = AppState.Settings; var scene = new Grid { ClipToBounds = true };
        var land = Ui.Pic(PixelArt.Landscape(288, 60, DateTime.Now.DayOfYear + 7, DateTime.Now.TimeOfDay.TotalHours), 1); land.Width = land.Height = double.NaN; land.Stretch = Stretch.UniformToFill; scene.Children.Add(land);
        scene.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(120, 11, 18, 38)) });
        if (last == null)
        {
            scene.Children.Add(Ui.G("", "Auto,*", Ui.Avatar(s.Look, 4).M(22, 0, 0, 0).At(0, 0), Centered(Ui.V(4, Ui.T($"Bonjour {s.PlayerName} !", 30), Ui.T(any ? "Choisis un jeu ci-dessous pour commencer ta première partie." : "Dis à PokeCoop où sont tes ROM, et ta bibliothèque se remplit toute seule.", 20, Ui.Yellow, true))).M(22, 0, 16).At(0, 1)));
            return Ui.Frame(scene, Ui.Green);
        }
        var img = Ui.Load(File.Exists(last.Cover) ? last.Cover : AppState.CoverPath(last.Game), 320); FrameworkElement pic = img == null ? CoverArt.Show(last.Game) : new Image { Source = img, Stretch = Stretch.UniformToFill }; if (img != null) RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
        var shot = new Border { Width = 160, Height = 112, BorderBrush = Ui.Outline, BorderThickness = new(3), ClipToBounds = true, Child = pic, VerticalAlignment = VerticalAlignment.Center };
        var facts = Ui.H(14, last.Badges < 0 ? null : Ui.T($"{last.Badges} badge{(last.Badges > 1 ? "s" : "")}", 18), Ui.T(last.PlayTimeText, 18), Ui.T(WorldsPage.Day(last.LastPlayed), 18, Ui.Muted), WorldsPage.Tags(last));
        var place = last.LastPlace != "" ? Names.Place(last.LastPlace) : last.Started ? "Prêt pour la suite ?" : "Une nouvelle aventure t'attend.";
        _start = Ui.Btn(last.Started ? "Continuer" : "Commencer", w.Continue, $"Reprend « {last.Name} » là où tu t'es arrêté.", "Main", "jouer", 27); _start.Width = 196; _start.Height = 74; _start.VerticalAlignment = VerticalAlignment.Center;
        scene.Children.Add(Ui.G("", "Auto,*,Auto", shot.M(9).At(0, 0), Centered(Ui.V(3, Ui.T(last.Name, 27), Ui.T(GameNames.Short(last.Game.Title) == GameNames.Short(last.Name) ? place : $"{GameNames.Short(last.Game.Title)} · {place}", 20, Ui.Yellow), facts)).M(16, 0, 8).At(0, 1), _start.M(0, 0, 10).At(0, 2)));
        return Ui.Frame(scene, Ui.Green);
    }
    static T Centered<T>(T e) where T : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Center; return e; }

    FrameworkElement Join()
    {
        var w = MainWindow.Current; _code = Ui.Field(_typed, null, "Colle le code reçu d'un ami, puis Rejoindre.", 200); _code.Name("Code d'invitation"); _code.FontSize = 19; _code.Height = 36;
        var code = _code; code.TextChanged += (_, _) => _typed = code.Text; LookForInvite();
        async Task Enter() { if (_typed.Trim() == "") { w.Toast("Colle d'abord le code reçu de ton ami."); code.Focus(); return; } await CoopPage.Join(_typed); }
        code.KeyDown += async (_, e) => { if (e.Key != System.Windows.Input.Key.Return) return; e.Handled = true; try { await Enter(); } catch (OperationCanceledException) { } catch (Exception x) { AppState.Log("[rejoindre] " + x); w.Toast(x.Message, NoticeKind.Bad); } };
        return Ui.Frame(Ui.V(3, Ui.H(9, Ui.Icon("coop", 1.8), Ui.T("Rejoindre un ami", 20)).M(3), Ui.Hinted(code, "Colle ici le code reçu").M(3, 0, 3), Ui.G("", "*,*", Slim(Ui.Btn("Rejoindre", Enter, "Entre dans le salon de ton ami avec ce code.", "Main", size: 19)).At(0, 0), Slim(Ui.Btn("Créer un salon", () => w.Open("coop"), "Choisis un jeu et reçois un code à envoyer à tes amis.", size: 19)).At(0, 1))), pad: new(9, 5, 9, 2));
    }
    static Button Slim(Button b) { b.Padding = new(9, 4, 9, 5); b.Margin = new(3); return b; }
    /// <summary>Un code d'invitation dans le presse-papiers se pose tout seul dans le champ.</summary>
    public void LookForInvite()
    {
        try { if (_typed == "" && Invite.TryParse(AppState.Paste(), out var i)) { _typed = i.ToString(); if (_code != null) _code.Text = _typed; } } catch (System.Runtime.InteropServices.COMException) { }
    }

    // ---- Les cartes ----------------------------------------------------------------------------
    static readonly (LibrarySort Value, string Label)[] Sorts = [(LibrarySort.Recent, "Joués récemment"), (LibrarySort.Name, "Nom"), (LibrarySort.Console, "Console")];
    /// <summary>Trier n'a de sens qu'à partir de quelques jeux ; chercher, quand ils ne tiennent plus à l'écran.</summary>
    UIElement? Tools(int count)
    {
        var s = AppState.Settings; if (count < 4) return count == 0 ? null : Ui.T(count == 1 ? "1 jeu" : $"{count} jeux", 18, Ui.Muted); TextBox? find = null;
        if (count > 12) { find = Ui.Field(_search, t => { _search = t; Fill([.. AppState.Games]); }, "Écris une partie du nom, une console ou une langue.", 40); find.Name("Chercher un jeu"); find.Width = 210; find.Height = 30; find.FontSize = 18; find.Padding = new(0); }
        var sort = Ui.Btn(Ui.T($"Tri : {Sorts.First(x => x.Value == s.Sort).Label} ►", 18, Ui.Yellow), () => { s.Sort = Sorts[(Array.FindIndex(Sorts, x => x.Value == s.Sort) + 1) % Sorts.Length].Value; AppState.SaveSettings(); Refresh(); }, "Change l'ordre des jeux : joués récemment, nom ou console.", "Line").Name("Tri");
        return Ui.H(8, Ui.T($"{count} jeux", 18, Ui.Muted), find == null ? null : Ui.Icon("loupe", 1.7), find, sort);
    }
    static string Fold(string s) => new([.. s.Normalize(System.Text.NormalizationForm.FormD).Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).Select(char.ToLowerInvariant)]);
    void Fill(List<GameEntry> all)
    {
        var w = MainWindow.Current; var s = AppState.Settings; if (all.Count == 0) { _games.Content = Empty(); return; }
        var words = Fold(_search).Split(' ', StringSplitOptions.RemoveEmptyEntries); var by = StringComparer.CurrentCultureIgnoreCase; var games = all.Where(g => words.Length == 0 || Fold(g.Title + " " + GameNames.Kind(g)) is var t && words.All(t.Contains)).Select(g => (Game: g, Worlds: Worlds.OfFamily(g)));
        DateTime Last((GameEntry Game, IReadOnlyList<World> Worlds) x) => x.Worlds.Select(z => z.LastPlayed).Append(x.Game.LastPlayed).Max();
        games = s.Sort switch { LibrarySort.Name => games.OrderBy(x => x.Game.Title, by), LibrarySort.Console => games.OrderBy(x => x.Game.System == GameSystem.NintendoDS ? 0 : x.Game.System == GameSystem.GameBoyAdvance ? 1 : 2).ThenBy(x => x.Game.Title, by), _ => games.OrderByDescending(Last).ThenBy(x => x.Game.Title, by) };
        var grid = new CardGrid(all.Count switch { <= 3 => 320, <= 8 => 250, <= 12 => 200, _ => 172 }, 370, 10) { Margin = new(6) }; foreach (var (g, l) in games) grid.Children.Add(Card(g, l));
        _games.Content = grid.Children.Count == 0 ? Ui.T($"Aucun jeu ne correspond à « {_search} ».", 21, Ui.Muted).M(12, 20) : View(grid); if (_start == null && grid.Children.Count > 0) _start = (Button)grid.Children[0];
    }
    static ScrollViewer View(CardGrid grid) { var v = Ui.Scroll(grid); v.SizeChanged += (_, e) => grid.Room = e.NewSize.Height; return v; }
    public static Brush Shell(GameSystem s) => s switch { GameSystem.GameBoyAdvance => Gba, GameSystem.NintendoDS => Ds, GameSystem.GameBoyColor => Gbc, _ => Gb };
    static readonly Brush Gba = Ui.Hex("#5A48B8"), Ds = Ui.Hex("#2F6B8F"), Gbc = Ui.Hex("#2E8447"), Gb = Ui.Hex("#6A7A35"), Hack = Ui.Hex("#B4481E"), Lost = Ui.Hex("#A3202F"), Veil = new SolidColorBrush(Color.FromArgb(150, 11, 18, 38));
    /// <summary>L'affiche d'un jeu avec ses étiquettes : console, langue, hack, fichier absent.</summary>
    public static Grid Poster(GameEntry g)
    {
        var tags = Ui.H(4, Ui.Tag(g.System switch { GameSystem.GameBoyAdvance => "GBA", GameSystem.NintendoDS => "DS", GameSystem.GameBoyColor => "GBC", _ => "GB" }, Shell(g.System)), GameNames.Language(g).Tag is { Length: > 0 } l ? Ui.Tag(l, Ui.NavyDark) : null, GameNames.IsHack(g) ? Ui.Tag("HACK", Hack) : g.Randomized ? Ui.Tag("MÉLANGÉ", Hack) : null).M(6, 6); tags.HorizontalAlignment = HorizontalAlignment.Left; tags.VerticalAlignment = VerticalAlignment.Top;
        var art = Ui.G("", "", CoverArt.Show(g)); if (g.Missing) { art.Children.Add(new Border { Background = Veil }); var gone = Ui.Tag("FICHIER ABSENT", Lost); gone.HorizontalAlignment = HorizontalAlignment.Center; gone.VerticalAlignment = VerticalAlignment.Center; art.Children.Add(gone); } art.Children.Add(tags); return art;
    }
    static Button Card(GameEntry g, IReadOnlyList<World> worlds)
    {
        var last = worlds.Where(x => x.LastPlayed > DateTime.MinValue).MaxBy(x => x.LastPlayed); double time = Worlds.Family(g).Sum(x => x.PlaySeconds + x.Runs.Where(r => r.OwnSave).Sum(r => r.PlaySeconds)); int badges = last?.Badges ?? -1;
        var when = last == null ? worlds.Count > 0 ? "Partie prête à commencer" : "Jamais joué" : WorldsPage.ShortDay(last.LastPlayed);
        var line = string.Join(" · ", new[] { when, badges > 0 ? $"{badges} badge{(badges > 1 ? "s" : "")}" : "", time >= 60 ? GameEntry.Time(time) : "" }.Where(x => x != ""));
        var body = Ui.G("Auto,Auto", "", new Art { Child = Poster(g) }.At(0), Ui.V(0, Ui.T(GameNames.Short(g.Title), 21), Ui.T(line, 16, last == null ? Ui.Muted : Ui.Yellow)).M(9, 3, 7, 5).At(1));
        var b = Ui.Btn(body, () => MainWindow.Current.Go(new GamePage(g)), $"{g.Title} — {GameNames.Kind(g)}. {(g.Missing ? "Son fichier est absent : " : "Fichier : ")}{Path.GetFileName(g.Source != "" ? g.Source : g.RomPath)}{(last?.LastPlace is { Length: > 0 } z ? $". Dernier lieu : {Names.Place(z)}" : "")}."); b.Name(g.Title); b.Padding = new(0); b.Margin = new(0); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalContentAlignment = VerticalAlignment.Top; return b;
    }
    /// <summary>Une affiche fait toujours deux fois plus de large que de haut.</summary>
    sealed class Art : Decorator
    {
        protected override Size MeasureOverride(Size a) { double w = double.IsInfinity(a.Width) ? CoverArt.Width : a.Width; var s = new Size(w, Math.Round(w / 2)); Child.Measure(s); return s; }
        protected override Size ArrangeOverride(Size a) { Child.Arrange(new(a)); return a; }
    }

    // ---- Le dossier ----------------------------------------------------------------------------
    static string Near(string path) { if (path.Length <= 46) return path; var parts = path.Split('\\'); return parts.Length > 3 ? $"{parts[0]}\\…\\{string.Join('\\', parts[^2..])}" : "…" + path[^44..]; }
    FrameworkElement Empty()
    {
        var w = MainWindow.Current; var s = AppState.Settings; var state = RomFolder.State; Button Choose(string text) => _start = Ui.Btn(text, () => ChooseFolder(), "PokeCoop lit ce dossier et montre un jeu par ROM. Il n'y change rien.", "Main", "dossier", 24);
        var (title, text, buttons) = state switch
        {
            FolderState.Reading => ("Lecture de ton dossier…", "Chaque ROM est reconnue une seule fois : la prochaine ouverture sera immédiate.", (UIElement?)null),
            FolderState.Absent => ("Dossier introuvable", $"{s.RomFolder}\nIl a peut-être été déplacé, ou son disque est débranché. PokeCoop réessaie tout seul.", Choose("Choisir un autre dossier")),
            FolderState.Ready => ("Aucun jeu dans ce dossier", $"{s.RomFolder}\nPokeCoop lit les fichiers .gba, .gb, .gbc, .nds et .zip, sous-dossiers compris. Ajoutes-en un : il apparaîtra ici tout seul.", Choose("Choisir un autre dossier")),
            _ => ("Où sont tes ROM ?", "Choisis leur dossier : chaque jeu aura sa carte ici, et ceux que tu ajouteras plus tard apparaîtront tout seuls. PokeCoop ne fournit aucun jeu et ne modifie jamais tes fichiers.", Choose("Choisir mon dossier de ROM")),
        };
        if (buttons is Button b) { b.HorizontalAlignment = HorizontalAlignment.Center; b.Padding = new(22, 10, 22, 12); }
        var box = Ui.V(14, Ui.T(title, 32, align: TextAlignment.Center), Ui.T(text, 20, Ui.Muted, true, TextAlignment.Center), buttons); foreach (FrameworkElement e in box.Children) e.HorizontalAlignment = HorizontalAlignment.Center; box.MaxWidth = 720; box.VerticalAlignment = VerticalAlignment.Center; return box;
    }
    /// <summary>Ligne du bas : l'état du dossier. Redessinée seule pendant une lecture, sans toucher aux cartes.</summary>
    public void Status()
    {
        var s = AppState.Settings; int games = AppState.Games.Count(); var r = RomFolder.Last; Button Small(string text, Func<Task> a, string help, string style = "Card") { var b = Slim(Ui.Btn(text, a, help, style, size: 17)); return b; }
        FrameworkElement left = RomFolder.State switch
        {
            FolderState.Reading => Ui.H(9, Ui.Icon("dossier", 1.7), Ui.T("Lecture du dossier… " + RomFolder.Progress, 17, Ui.Yellow)).M(8),
            FolderState.Absent => games == 0 ? new Grid() : Ui.G("", "Auto,*", Small("Changer de dossier", () => ChooseFolder(), s.RomFolder, "Main").At(0, 0), Ui.T($"Dossier introuvable : {Near(s.RomFolder)}. Tes jeux et tes parties restent là.", 17, Ui.Yellow).M(8).At(0, 1)),
            FolderState.Ready => Ui.H(4, Ui.Btn(Ui.H(9, Ui.Icon("dossier", 1.7), Ui.T(Near(s.RomFolder), 17, Ui.Muted)), () => MainWindow.Current.Go(new SettingsPage("Bibliothèque")), $"Ton dossier de ROM : {s.RomFolder}. Clique pour en changer ou le relire.", "Line").Name("Dossier de ROM"),
                r.Skipped.Count == 0 ? null : Ui.Btn(Ui.T(r.Skipped.Count == 1 ? "1 fichier laissé de côté" : $"{r.Skipped.Count} fichiers laissés de côté", 17, r.Skipped.Any(x => x.Broken) ? Ui.Yellow : Ui.Muted), ShowSkipped, "Des fichiers que PokeCoop ne sait pas lancer. Clique pour savoir lesquels et pourquoi.", "Line").Name("Fichiers laissés de côté")),
            _ => games == 0 ? new Grid() : Ui.G("", "Auto,*", Small("Choisir mon dossier de ROM", () => ChooseFolder(), "PokeCoop y trouvera tes jeux tout seul. Ceux que tu as déjà gardent leurs parties.", "Main").At(0, 0), Ui.T("Tes jeux y seront trouvés tout seuls.", 17, Ui.Muted).M(8).At(0, 1)),
        };
        _status.Content = Ui.G("", "*,Auto", left.At(0, 0), Ui.H(0, Small("Ajouter une ROM", Browse, "Un jeu rangé ailleurs que dans ton dossier : .gba, .gb, .gbc, .nds ou .zip."), Small("Appliquer un patch", () => Patch(null, null), "Crée un nouveau jeu à partir d'une ROM et d'un patch de fan.")).At(0, 1));
    }
    public static async Task<bool> ChooseFolder(string? folder = null)
    {
        var w = MainWindow.Current; folder ??= Dialogs.Folder("Où sont tes ROM ?", AppState.Settings.RomFolder); if (folder == null) return false;
        if (RomFolder.Refuse(folder) is { } why) { await w.Ask("Ce dossier ne convient pas", why, "D'accord"); return false; }
        RomFolder.Choose(folder); return true;
    }
    public static Task ShowSkipped()
    {
        var l = RomFolder.Last.Skipped; var o = new StackPanel(); foreach (var f in l.OrderByDescending(f => f.Broken)) o.Children.Add(Ui.V(0, Ui.T(Path.GetFileName(f.Path), 19), Ui.T(f.Why, 17, f.Broken ? Ui.Yellow : Ui.Muted, true)).M(8, 5, 8, 5)); var s = Ui.Scroll(o); s.MaxHeight = 400;
        return MainWindow.Current.Sheet("Fichiers laissés de côté", _ => Ui.V(8, Ui.T("PokeCoop lit les jeux Game Boy, Game Boy Color, GBA et DS. Ces fichiers restent dans ton dossier, intacts.", 19, wrap: true), s), 760);
    }
    /// <summary>Efface les copies mélangées qui peuvent être refaites.</summary>
    public static async Task Free()
    {
        var w = MainWindow.Current; var (n, bytes) = Mixes.OnDisk(true); if (n == 0) { w.Toast("Aucune copie mélangée à effacer."); return; }
        if (await w.Ask("Libérer la place ?", $"{(n == 1 ? "La copie mélangée est effacée" : $"Les {n} copies mélangées sont effacées")} : {Mixes.Size(bytes)} en moins sur ton disque.\n\nTes mondes et tes sauvegardes ne bougent pas. PokeCoop refait la même copie quand tu rejoues à un monde : ce lancement-là est un peu plus long.", "Libérer", "Annuler") != 0) return;
        var done = Mixes.Free(); w.Toast(done.Count == 0 ? "Rien n'a pu être effacé : le jeu est peut-être ouvert." : $"{Mixes.Size(done.Bytes)} libérés.", done.Count == 0 ? NoticeKind.Warn : NoticeKind.Good); w.Shown?.Refresh();
    }

    // ---- Actions communes ----------------------------------------------------------------------
    /// <summary>Prévient avant de télécharger l'outil, si la copie d'un monde doit être refaite sans lui.</summary>
    static async Task<bool> CanStart(GameEntry g) => !Mixes.Absent(g) || !Mixes.CanRemake(g) || !Mixes.NeedsTool(g) || PlaySession.Randomizer.IsInstalled
        || await MainWindow.Current.Ask("Module à télécharger", "Le mélange de ce monde doit être refait. PokeCoop va télécharger Universal Pokémon Randomizer FVX, un logiciel libre, depuis GitHub (41 Mo, une seule fois).", "Télécharger", "Annuler") == 0;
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
                if (Directory.Exists(f)) { if (await w.Ask("Ton dossier de ROM ?", $"{f}\n\nPokeCoop peut lire ce dossier et montrer chacun de ses jeux. Il n'y changera rien.", "Utiliser ce dossier", "Annuler") == 0) await ChooseFolder(f); continue; }
                if (RomFile.PatchExtensions.Contains(ext)) { await Patch(null, f); continue; }
                if (ext is ".sav" or ".dsv" or ".srm") { if (await PickGame("Pour quel jeu est cette sauvegarde ?") is { } g) { await ImportSave(g, f); last = g; } continue; }
                if (ext == ".rnqs") { w.Go(new RandomizerPage(null, f)); return; }
                if (ext == GamePreset.Extension) { if (await PresetsPage.Import(f) is { } preset) w.Go(new PresetsPage(preset.Path)); continue; }
                last = await w.Busy("Ajout du jeu", (s, _, _) => { s.Report(Path.GetFileName(f)); return Task.Run(() => AppState.AddRom(f)); }); added++;
            }
            catch (Exception e) when (e is not OperationCanceledException) { AppState.Log("[ajout] " + e); w.Toast($"{Path.GetFileName(f)} : {e.Message}", NoticeKind.Bad); }
        }
        if (added > 0) w.Toast(added == 1 ? $"{last!.Title} est dans ta bibliothèque." : $"{added} jeux ajoutés.", NoticeKind.Good);
        w.UpdateWho(); if (last != null && added <= 1) w.Go(new GamePage(last)); else if (added > 0) w.Home();
    }
    public static async Task<GameEntry?> PickGame(string title, Func<GameEntry, bool>? filter = null, string? text = null)
    {
        var l = AppState.Games.Where(g => !g.Missing && (filter == null || filter(g))).OrderByDescending(g => g.LastActivity).ToList();
        if (l.Count == 0) { await MainWindow.Current.Ask(title, "Aucun jeu compatible dans ta bibliothèque. Ajoute d'abord une ROM.", "D'accord"); return null; }
        var i = await MainWindow.Current.Pick(title, l.Select(g => $"{g.Title}  ({GameNames.Kind(g)})").ToList(), -1, text); return i < 0 ? null : l[i];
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
                var k = await w.Pick("Limite de niveau", ["Aucune", "Celles du jeu — le niveau du meilleur Pokémon du prochain champion", "Ma liste…"], r.LevelCaps switch { "" => 0, LevelCaps.Auto => 1, _ => 2 }, "Selon le jeu, PokeCoop bloque le gain d'XP au niveau limite ou l'indique seulement. La fiche de chaque jeu le dit, dans « Ce que PokeCoop ajoute »."); if (k is 0 or 1) r = r with { LevelCaps = k == 0 ? "" : LevelCaps.Auto }; if (k != 2) return;
                var t = await w.Prompt("Ma liste", "Un niveau par badge, dans l'ordre, puis celui de la Ligue.", r.LevelCaps is "" or LevelCaps.Auto ? "14, 22, 26, 32, 37, 41, 44, 50, 62" : r.LevelCaps, max: 100); if (t == null) return; if (LevelCaps.Parse(t) is { } l) r = r with { LevelCaps = string.Join(", ", l) }; else w.Toast("Écris des nombres de 1 à 100, séparés par des virgules.", NoticeKind.Warn);
            }, room ? "En salon, la limite suit le joueur qui a le moins de badges." : "Aucun Pokémon au-dessus de l'as du prochain champion."));
            o.Children.Add(Ui.Toggle("Pas d'objet en combat", () => r.NoBattleItems, v => r = r with { NoBattleItems = v }, "Sur l'honneur : PokeCoop rappelle la règle mais ne peut pas la vérifier."));
            if (room) o.Children.Add(Ui.Toggle("Duel après chaque arène", () => r.GymDuels, v => r = r with { GymDuels = v }, "Dès que tout le monde a le badge, PokeCoop annonce le duel. Il se joue par câble link."));
        }
        Fill(); await w.Sheet("Règles du défi", end => { var s = Ui.Scroll(o); s.Height = 440; return Ui.V(10, s, Ui.Btn("Valider", () => { ok = true; end(); }, null, "Main")); }, 760); return ok ? r : null;
    }
}
