using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Core.Roms;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Views;

/// <summary>La fiche d'un jeu : le gros bouton pour jouer, puis tout ce qu'on peut faire avec ce jeu, seul ou à plusieurs, et ses parties.</summary>
public sealed class GamePage(GameEntry g) : Page
{
    public override string Menu => "jeux";
    public override string Hint => $"{g.Title} — {GameNames.Kind(g)}. Fichier : {Path.GetFileName(g.Source != "" ? g.Source : g.RomPath)}";
    public override UIElement? Start => _play;
    Button? _play;
    static Task Now(Action a) { a(); return Task.CompletedTask; }
    static string S(int n) => n > 1 ? "s" : "";

    public override void Refresh()
    {
        var worlds = Worlds.OfFamily(g); var next = Worlds.Next(g); var asked = GameFeatures.Of(g); var features = asked.IsCompletedSuccessfully ? asked.Result : null; if (!asked.IsCompleted) _ = Later(asked);
        Content = Ui.G("", "334,*", Ui.Scroll(Left(next, worlds)).At(0, 0), Ui.G("Auto,*", "*,360", Ways(features).At(0, 0, 1, 2), Mine(worlds).M(0, 10, 10).At(1, 0), Extras(features, asked.IsCompleted).M(0, 10).At(1, 1)).M(12).At(0, 1));
    }
    async Task Later(Task t) { await t; if (ReferenceEquals(MainWindow.Current.Shown, this) && !MainWindow.Current.InGame) Refresh(); }

    // ---- À gauche : jouer, et ce qui concerne ce jeu --------------------------------------------
    StackPanel Left(World next, IReadOnlyList<World> worlds)
    {
        var w = MainWindow.Current; var art = Library.Poster(g); art.Height = 164;
        Border Head(UIElement? more) => Ui.Frame(Ui.V(0, art, Ui.V(1, Ui.T(g.Title, 26, wrap: true, maxLines: 2), Ui.T(GameNames.Kind(g), 17, Ui.Muted), more).M(11, 5, 8, 8)));
        if (g.Missing)
        {
            _play = Ui.Btn("Retrouver le fichier", Find, "Montre à PokeCoop où est la ROM : tes parties reviennent avec elle.", "Main", "dossier", 23);
            return Ui.V(8, Head(null), Ui.Frame(Ui.T($"Son fichier n'est plus là, alors ce jeu ne peut pas se lancer. Rebranche le disque ou remets la ROM à sa place. Tes parties sont gardées.\n\n{Path.GetFileName(g.Source != "" ? g.Source : g.RomPath)}", 17, Ui.Yellow, true), pad: new(11, 6, 8, 8)), _play, Tools(worlds));
        }
        bool named = next.Run != null || next.Name != g.Title; var word = next.Started ? "Continuer" : next.Run != null ? "Commencer" : "Jouer";
        _play = Ui.Btn(Ui.H(14, Ui.Icon("jouer", 3), Ui.V(0, Ui.T(word, 31), named ? Ui.T(next.Name, 17, Ui.Hex("#CFE1FF")) : null)), () => Library.Play(next.Game, run: next.Run), next.Started ? $"Reprend « {next.Name} » exactement là où tu t'es arrêté." : $"Lance « {next.Name} » depuis le début.", "Main").Name(word); _play.MinHeight = 74; _play.Margin = new(0, 2, 0, 0); _play.HorizontalContentAlignment = HorizontalAlignment.Center;
        if (named) ((FrameworkElement)((StackPanel)((StackPanel)_play.Content).Children[1]).Children[1]).MaxWidth = 230;
        var facts = !next.Started ? null : Ui.T(string.Join(" · ", new[] { next.LastPlace != "" ? Names.Place(next.LastPlace) : "", next.Badges > 0 ? $"{next.Badges} badge{S(next.Badges)}" : "", next.PlayTimeText, next.LastPlayed == default ? "" : WorldsPage.ShortDay(next.LastPlayed).ToLower() }.Where(x => x != "")), 17, Ui.Yellow, true, maxLines: 2);
        return Ui.V(8, Head(facts), _play, Tools(worlds));
    }
    Border Tools(IReadOnlyList<World> worlds)
    {
        var w = MainWindow.Current; var o = new StackPanel(); void Add(string icon, string text, Func<string> value, Func<Task> a, string help)
        {
            var v = Ui.T(value(), 17, Ui.Yellow); v.MaxWidth = 150; var b = Ui.Btn(Ui.G("", "Auto,*,Auto", Ui.Icon(icon, 1.6).At(0, 0), Ui.T(text, 18).M(9).At(0, 1), v.M(8).At(0, 2)), async () => { await a(); v.Text = value(); }, help, "Line").Name(text); b.Padding = new(12, 4, 10, 4); o.Children.Add(b);
        }
        var with = worlds.FirstOrDefault(x => x.Party.Count > 0); int saves = worlds.Count(x => x.HasOwnSave && x.Started);
        Add("coeur", "Équipe", () => with == null ? "" : $"{with.Party.Count} Pokémon", () => Team(with), "Tes Pokémon à la dernière séance : niveau, PV, IV et bonheur.");
        Add("note", "Sauvegardes", () => saves == 0 ? "" : saves.ToString(), Saves, "Importer, exporter, ou revenir à une sauvegarde plus ancienne.");
        Add("boite", "Banque", () => "", () => g.AllMons ? w.Ask("Banque fermée pour cette partie", Noir2Copie.NoBank, "D'accord") : Now(() => w.Go(new BankPage())), "Range les Pokémon de ce jeu, ou fais-les passer vers un autre.");
        Add("etoile", "Codes de triche", () => g.Cheats.Count == 0 ? "" : $"{g.Cheats.Count(c => c.Enabled)} actif{S(g.Cheats.Count(c => c.Enabled))}", Cheats, "GameShark, Action Replay ou CodeBreaker.");
        Add("manette", "Moteur", () => CoreCatalog.All.FirstOrDefault(c => c.Id == g.CoreId)?.DisplayName.Split(" (")[0] ?? "Automatique", Engine, "Automatique choisit le plus fidèle en solo, et celui qui gère le câble link en salon.");
        Add("reglages", "Plus d'options", () => "", More, "Défi solo, patch, nom, dossier de la partie, retirer ce jeu…");
        return Ui.Frame(o, pad: new(2, 3, 2, 3));
    }
    async Task Find()
    {
        var w = MainWindow.Current; if (Dialogs.Open("Où est la ROM de " + g.Title + " ?", "Jeux et archives|*.gba;*.gb;*.gbc;*.nds;*.zip|Tous les fichiers|*.*") is not { } f) return;
        var x = await w.Busy("Lecture du fichier", (s, _, _) => { s.Report(Path.GetFileName(f)); return Task.Run(() => AppState.AddRom(f)); });
        if (x == g) w.Toast($"{g.Title} est de retour.", NoticeKind.Good); else await w.Ask("Ce n'est pas le même fichier", $"PokeCoop a reconnu {x.Title}, dans une autre version. Il a sa propre carte, et les parties de {g.Title} attendent toujours leur ROM.", "D'accord"); Refresh();
    }
    static Task Team(World? x)
    {
        if (x == null) { MainWindow.Current.Toast("Ton équipe s'affichera ici après ta première séance."); return Task.CompletedTask; }
        var l = new UniformGrid { Columns = 2 }; foreach (var p in x.Party.Take(6)) l.Children.Add(MonLine(p).M(3, 0, 3, 6)); var s = Ui.Scroll(l); s.MaxHeight = 470; return MainWindow.Current.Sheet("Équipe de " + x.Name, _ => s, 900);
    }
    async Task Saves()
    {
        var main = new World(g, null); List<World> l = [main, .. Worlds.OfFamily(g).Where(x => x.HasOwnSave && x.Run != null)]; int i = l.Count == 1 ? 0 : await MainWindow.Current.Pick("Quelle partie ?", [.. l.Select(x => x.Run == null ? $"Partie habituelle{(x.Started ? "" : " — pas encore commencée")}" : $"{x.Name}{(x.Started ? "" : " — pas encore commencée")}")], -1, "Chaque partie a sa propre sauvegarde."); if (i >= 0) await WorldsPage.SavesOf(l[i]);
    }
    async Task Engine()
    {
        List<CoreInfo> l = [.. CoreCatalog.For(g.System)]; int i = await MainWindow.Current.Pick("Moteur d'émulation", ["Automatique (conseillé)", .. l.Select(c => c.DisplayName)], l.FindIndex(c => c.Id == g.CoreId) + 1, "Automatique choisit le plus fidèle en solo, et celui qui gère le câble link en salon."); if (i < 0) return; g.CoreId = i == 0 ? null : l[i - 1].Id; AppState.SaveLibrary(); Refresh();
    }
    Task More()
    {
        var w = MainWindow.Current; return w.Sheet("Plus d'options", end =>
        {
            var o = new StackPanel(); void Add(string text, Func<string> value, Func<Task> a, string help, bool leave = true) => o.Children.Add(Ui.V(0, Ui.Row(text, value, async () => { if (leave) end(); await a(); }, help), Ui.T(help, 16, Ui.Muted, true).M(12, 0, 12, 4)));
            Add("Défi solo sur ma partie habituelle", () => g.Challenge is { Mode: ChallengeMode.Nuzlocke } c ? ChallengeEditor.Describe(c) : "Désactivé", Solo, "Une seule capture par zone, un Pokémon K.O. est perdu. PokeCoop tient le tableau pour toi.");
            if (g.Randomized) Add("Version randomisée", () => $"Graine {g.Seed:X}", Seed, "Voir la graine, ou refaire un mélange avec les mêmes réglages.");
            else Add("Tous les réglages du randomizer", () => "", () => Now(() => w.Go(new RandomizerPage(g))), "Prépare un mélange en détail, avec ta propre graine. Le jeu d'origine ne change pas.");
            Add("Appliquer un patch", () => "", () => Library.Patch(g, null), "Pour jouer à un hack : .ips, .bps, .ups ou .xdelta. Crée un nouveau jeu à côté de celui-ci.");
            Add("Renommer", () => g.Title, async () => { var n = await w.Prompt("Renommer", "", g.Title, max: 60); if (!string.IsNullOrWhiteSpace(n)) { g.Title = n.Trim(); AppState.SaveLibrary(); Refresh(); } }, "Le nom sur la carte. Le fichier garde le sien.");
            Add("Ouvrir le dossier de la partie", () => "", () => { Directory.CreateDirectory(AppState.GameDir(g)); System.Diagnostics.Process.Start("explorer.exe", $"\"{AppState.GameDir(g)}\""); return Task.CompletedTask; }, "Sauvegardes, états et copies de secours, dans l'explorateur de Windows.", false);
            Add("Retirer de la bibliothèque", () => "", Remove, "La ROM et les sauvegardes restent sur ton PC."); var s = Ui.Scroll(o); s.MaxHeight = 470; return s;
        }, 720);
    }
    async Task Seed()
    {
        var w = MainWindow.Current; var original = AppState.Library.FirstOrDefault(x => x.Sha1 == g.BaseSha1);
        var i = await w.Ask("Version randomisée", $"Graine : {g.Seed}\nJeu d'origine : {original?.Title ?? "plus dans ta bibliothèque"}\n\nTes amis obtiennent exactement la même version en rejoignant ton salon : rien à leur envoyer.", "Copier la graine", "Refaire un mélange", "Fermer"); if (i == 0) AppState.Copy(g.Seed.ToString()); else if (i == 1 && original != null) w.Go(g.AllMons ? new NewWorldPage(new() { AllMons = true, Mix = g.RandomizerJson is { Length: > 0 } json ? Randomizer.RandomizerSettings.FromJson(json) : null }, original) : new RandomizerPage(original, null, g.RandomizerJson));
    }
    async Task Remove()
    {
        var w = MainWindow.Current; bool folder = g.Source != ""; if (await w.Ask("Retirer ce jeu ?", $"{g.Title} et ses mondes disparaissent des listes. La ROM et tes sauvegardes restent sur ton PC.\n\n{(folder ? "Il reste dans ton dossier de ROM : pour le revoir ici, va dans Réglages, Bibliothèque, puis « Jeux masqués »." : "Ajoute la même ROM pour tout retrouver.")}", "Retirer", "Annuler") != 0) return;
        if (folder && !AppState.Settings.HiddenRoms.Contains(g.Sha1)) { AppState.Settings.HiddenRoms.Add(g.Sha1); AppState.SaveSettings(); } AppState.Remove(g); w.Home();
    }

    // ---- En haut : toutes les façons de jouer ---------------------------------------------------
    Border Ways(GameFeatures? f)
    {
        var w = MainWindow.Current; bool here = !g.Missing; bool seen = f?[FeatureKind.Friends].Works ?? true;
        Button Tile(string icon, string title, string text, Func<Task> a, string help, bool warn = false) { var b = Ui.Btn(Ui.G("", "Auto,*", Ui.Icon(icon, 2.2).At(0, 0), Ui.V(1, Ui.T(title, 21), Ui.T(text, 16, warn ? Ui.Yellow : Ui.Muted, true, maxLines: 2)).M(9).At(0, 1)), a, help).Name(title); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Margin = new(3); b.Padding = new(8, 6, 5, 7); b.MinHeight = 74; b.IsEnabled = here || icon == "bulle"; return b; }
        FrameworkElement Group(string icon, string text) { var v = Ui.V(3, Ui.Icon(icon, 2), Ui.T(text, 14, Ui.Muted, align: TextAlignment.Center)); foreach (FrameworkElement e in v.Children) e.HorizontalAlignment = HorizontalAlignment.Center; v.VerticalAlignment = VerticalAlignment.Center; return v; }
        var mix = g.Randomized ? Tile("des", "Refaire un mélange", $"Ce jeu est déjà mélangé. Graine {g.Seed:X}.", Seed, "Voir la graine de ce mélange, ou en refaire un autre.")
            : Tile("des", "Jeu mélangé", f?.MixTrouble != null ? "Les hacks sont souvent refusés." : "Rencontres, starters, dresseurs…", () => Now(() => w.Go(new NewWorldPage(null, g, NewWorldKind.Mix))), f?.MixTrouble is { } trouble ? trouble + " Le jeu d'origine ne risque rien : l'essai se fait sur une copie." : "Randomizer complet, avec une graine à partager. Le jeu d'origine ne change pas.", f?.MixTrouble != null);
        var grid = Ui.G("Auto,Auto", "78,*,*,*", Group("seul", "SEUL").At(0, 0), Group("coop", "À PLUSIEURS").At(1, 0),
            Tile("plus", "Nouvelle partie", "Depuis le début, sauvegarde à part.", () => Now(() => w.Go(new NewWorldPage(null, g, NewWorldKind.Normal))), "Une aventure neuve sur ce jeu. Tes autres parties ne bougent pas.").At(0, 1),
            Tile("defi", "Défi", "Nuzlocke, Soul Link, vies, type imposé…", () => Now(() => w.Go(new NewWorldPage(null, g, NewWorldKind.Challenge))), "Des règles qui corsent l'aventure. PokeCoop tient le tableau et prévient quand un Pokémon est perdu.").At(0, 2), mix.At(0, 3),
            Tile("globe", "Monde partagé", seen ? "Chacun sa partie, dans le même monde." : "Chacun sa partie, sans se voir.", () => Now(() => w.Go(new CoopPage(g))), "Ouvre un salon : tes amis te rejoignent avec un code, chacun avec sa copie du jeu et sa sauvegarde.").At(1, 1),
            Tile("manette", "Partie partagée", "Une seule partie, manette commune.", () => Now(() => w.Go(new CoopPage(g, null, RoomMode.SharedGame))), "Ouvre un salon où tout le monde joue la même partie, sur la même image. Marche avec tous les jeux.").At(1, 2),
            Tile("bulle", "Rejoindre un ami", "Entre dans son salon avec le code.", Join, "Colle le code d'invitation de ton ami. PokeCoop vérifie que tu as le bon jeu.").At(1, 3));
        var presets = Ui.Btn(Ui.H(8, Ui.Icon("etoile", 1.6), Ui.T("Partir d'un preset", 18)), Preset, "Un de tes presets, ou un modèle tout prêt : défi, mélange et vitesse déjà réglés.", "Line").Name("Partir d'un preset"); presets.IsEnabled = here;
        return Ui.Panel("Jouer autrement", "manette", grid, presets, pad: new(4));
    }
    static async Task Join()
    {
        string code = ""; try { if (Invite.TryParse(AppState.Paste(), out var i)) code = i.ToString(); } catch (System.Runtime.InteropServices.COMException) { }
        if (await MainWindow.Current.Prompt("Rejoindre un ami", "Colle le code reçu de l'hôte, par exemple « mot-mot-mot-mot/ABC123 ».", code, "Rejoindre") is { } t && t.Trim() != "") await CoopPage.Join(t);
    }
    async Task Preset()
    {
        var mine = AppState.Presets.List().Select(p => p.Preset).ToList(); List<GamePreset> l = [.. mine, .. GameModels.All.Where(m => m.Name != GameModels.Mono)];
        var i = await MainWindow.Current.Pick("Quel preset ?", [.. l.Select((p, n) => $"{(n < mine.Count ? "★ " : "")}{p.Name} — {(p.Text != "" ? p.Text : NewWorldPage.Brief(p))}"), "Gérer mes presets…"], -1, "★ : tes presets. La partie commence de zéro, avec sa propre sauvegarde."); if (i < 0) return;
        if (i == l.Count) MainWindow.Current.Go(new PresetsPage()); else MainWindow.Current.Go(new NewWorldPage(l[i], g));
    }

    // ---- En bas : les parties de ce jeu, et ce que PokeCoop y ajoute ------------------------------
    Border Mine(IReadOnlyList<World> worlds)
    {
        var w = MainWindow.Current; var o = new StackPanel(); void Line(World x, bool ghost)
        {
            var b = WorldsPage.Line(x, true); b.Margin = new(3); b.Click += (_, _) => { if (ghost) _ = Library.Play(x.Game); else w.Go(new WorldsPage(x.Key)); };
            var play = Ui.Btn(Ui.Icon("jouer", 2.4), () => Library.Play(x.Game, run: x.Run), $"Joue à « {x.Name} » tout de suite.", "Main").Name("Jouer à " + x.Name); play.Margin = new(3); play.Width = 58; play.IsEnabled = !x.Game.Missing; o.Children.Add(Ui.G("", "*,Auto", b.At(0, 0), play.At(0, 1)));
        }
        foreach (var x in worlds) Line(x, false);
        // La partie habituelle reste proposée même quand seuls des mondes à part existent.
        if (worlds.Count > 0 && !g.Randomized && worlds.All(x => x.Run is { OwnSave: true })) Line(new(g, null), true);
        if (worlds.Count == 0) o.Children.Add(Ui.T(g.Missing ? "Aucune partie sur ce jeu." : "Aucune partie pour l'instant : « Jouer » commence la première. Tu pourras en avoir plusieurs, chacune avec sa sauvegarde.", 18, Ui.Muted, true).M(10, 10, 10));
        return Ui.Panel("Mes parties", "globe", Ui.Scroll(o), worlds.Count == 0 ? null : Ui.T(worlds.Count.ToString(), 20, Ui.Muted), pad: new(4));
    }
    Border Extras(GameFeatures? f, bool done)
    {
        var o = new StackPanel(); if (f == null) o.Children.Add(Ui.T(done ? "Le fichier du jeu n'est pas lisible pour l'instant." : "Lecture du jeu…", 18, Ui.Muted, true).M(10, 8));
        else foreach (var x in f.All)
            {
                var b = Ui.Btn(Ui.G("", "Auto,*,Auto", Ui.Icon(x.Works ? "oui" : "non", 1.4).At(0, 0), Ui.T(x.Name, 18, x.Works ? null : Ui.Muted).M(9).At(0, 1), Ui.T(x.State, 16, x.Works ? Ui.Good : Ui.Hex("#8593B0")).M(8).At(0, 2)), () => Explain(x), x.Why, "Line").Name(x.Name); b.Padding = new(11, 4, 10, 4); o.Children.Add(b);
            }
        return Ui.Panel("Ce que PokeCoop ajoute", "etoile", Ui.Scroll(o), pad: new(2, 4, 2, 4));
    }
    async Task Explain(Feature x)
    {
        var w = MainWindow.Current;
        if (x.Kind == FeatureKind.Split && PokeCoop.Pokemon.Categories.MoveSplits.Offered(g.Identity()))
        {
            int k = await w.Ask(x.Name, GameFeatures.SplitText + "\n\nCe réglage vaut pour toutes tes parties de ce jeu. En salon, c'est l'hôte qui choisit. Tu peux aussi le changer en jeu, avec Échap.", g.MoveSplit ? "Garder" : "Activer", g.MoveSplit ? "Revenir à la règle d'origine" : "Annuler");
            if (k == (g.MoveSplit ? 1 : 0)) { bool on = !g.MoveSplit; foreach (var e in Worlds.Family(g)) e.MoveSplit = on; AppState.SaveLibrary(); Refresh(); }
            return;
        }
        if (x is not { Kind: FeatureKind.MultiXp, Works: true }) { await w.Ask(x.Name, x.Why, "D'accord"); return; }
        if (await MultiXpSheet.Edit("MultiXP", "Les Pokémon restés en réserve reçoivent une part de l'expérience. Ce réglage vaut pour toutes tes parties de ce jeu ; tu peux aussi le changer en jeu, avec Échap.", g.MultiXp, false) is { } share) { foreach (var e in Worlds.Family(g)) e.MultiXp = share; AppState.SaveLibrary(); Refresh(); }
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

