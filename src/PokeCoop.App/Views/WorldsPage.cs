using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Pokemon;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Views;

/// <summary>Tous les mondes : la liste à gauche, la fiche de celui qui est choisi à droite.</summary>
public sealed class WorldsPage(string? selected = null) : Page
{
    public override string Menu => "mondes";
    public override string Hint => "Chaque monde garde son équipe, ses règles et sa sauvegarde.";
    string? _key = selected; ContentControl _detail = new(); StackPanel _list = new(); Button? _play;

    public override void Refresh()
    {
        var w = MainWindow.Current; var all = Worlds.All(); var trash = Worlds.Trash().Count; _list = new(); _detail = new() { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch }; if (all.All(x => x.Key != _key)) _key = all.FirstOrDefault()?.Key;
        foreach (var x in all) { var b = Line(x); b.Click += (_, _) => { Select(x); _play?.Focus(); }; b.GotKeyboardFocus += (_, _) => Select(x); if (x.Key == _key) b.Tag = "on"; b.Uid = x.Key; _list.Children.Add(b); }
        if (all.Count == 0) _list.Children.Add(Ui.T("Aucun monde pour l'instant. Crée le premier !", 19, Ui.Muted, true).M(8, 10));
        var left = Ui.G("Auto,*,Auto", "", Ui.Btn("Nouveau monde", () => w.Go(new NewWorldPage()), "Choisis un jeu, des règles et un mélange, ou reprends un de tes presets.", "Main", "plus", 23).At(0), Ui.Scroll(_list).At(1),
            Ui.V(0, Ui.Btn("Mes presets", () => w.Go(new PresetsPage()), "Tes configurations toutes prêtes : crée, importe, exporte.", "Card", "etoile"), Ui.Btn(trash == 0 ? "Mondes supprimés" : $"Mondes supprimés ({trash})", () => Trash(), "Récupère un monde supprimé, avec sa sauvegarde.", "Card", "boite", 18)).At(2));
        if (all.FirstOrDefault(x => x.Key == _key) is { } cur) Select(cur); else _detail.Content = Ui.Panel("Nouveau monde", "globe", Ui.T("Un monde, c'est une aventure avec sa propre sauvegarde. Tu peux en avoir plusieurs sur le même jeu : une histoire normale, un Nuzlocke, un mélange…", 20, wrap: true), pad: new(16));
        Content = Ui.G("", "330,*", left.At(0, 0), _detail.M(12).At(0, 1));
    }
    void Select(World x) { if (_key == x.Key && _detail.Content != null && ReferenceEquals(_detail.Tag, x)) return; _key = x.Key; _detail.Tag = x; foreach (var b in _list.Children.OfType<Button>()) b.Tag = b.Uid == _key ? "on" : null; _detail.Content = Detail(x); }

    static string S(int n) => n > 1 ? "s" : "";
    public static string Day(DateTime d) => d == default ? "Pas encore commencé" : d.Date == DateTime.Today ? $"Aujourd'hui à {d:HH:mm}" : d.Date == DateTime.Today.AddDays(-1) ? $"Hier à {d:HH:mm}" : d.ToString(d.Year == DateTime.Today.Year ? "d MMMM" : "d MMMM yyyy");
    public static string ShortDay(DateTime d) => d.Date == DateTime.Today ? "Aujourd'hui" : d.Date == DateTime.Today.AddDays(-1) ? "Hier" : d.ToString(d.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy");
    public static StackPanel Tags(World x) => Ui.H(8, x.Game.AllMons ? Ui.T("TOUS LES POKÉMON", 15, Ui.Hex("#FFB3D9")) : null, x.Game.RandomizerJson is { Length: > 0 } ? Ui.T("RANDOMISÉ", 15, Ui.Hex("#C9A0FF")) : null, x.Rules.Mode switch { ChallengeMode.Nuzlocke => Ui.T("NUZLOCKE", 15, Ui.Red), ChallengeMode.SoulLink => Ui.T("SOUL LINK", 15, Ui.Red), _ => null }, x.Run?.HostName is { Length: > 0 } ? Ui.T("AVEC DES AMIS", 15, Ui.Hex("#9CCBFF")) : null, x.Run is { Over: true } ? Ui.T("TERMINÉ", 15, Ui.Yellow) : null, x.Game.Missing ? Ui.T("FICHIER ABSENT", 15, Ui.Red) : null);
    static FrameworkElement Picture(World x, double w, double h)
    {
        var img = Ui.Load(File.Exists(x.Cover) ? x.Cover : AppState.CoverPath(x.Game), (int)w * 2); FrameworkElement pic = img == null ? new Border { Width = w, Height = h, Child = CoverArt.Show(x.Game) } : new Image { Source = img, Width = w, Height = h, Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.NearestNeighbor); return new Border { BorderBrush = Ui.Outline, BorderThickness = new(2), Child = pic, VerticalAlignment = VerticalAlignment.Center };
    }
    /// <summary>Carte d'un monde, pour la liste et l'accueil.</summary>
    /// <param name="own">Sur la fiche du jeu : son titre n'est pas répété.</param>
    public static Button Line(World x, bool own = false)
    {
        var about = own && x.Rules.Mode != ChallengeMode.None ? $"{ChallengeEditor.Describe(x.Rules)} · {Day(x.LastPlayed)}" : own || x.Name == x.Game.Title ? Day(x.LastPlayed) : $"{x.Game.Title} · {Day(x.LastPlayed)}"; if (own && x.Badges > 0) about += $" · {x.Badges} badge{S(x.Badges)}";
        var b = Ui.Btn(Ui.G("", "Auto,*", Picture(x, 72, 54).At(0, 0), Ui.V(0, Ui.T(own && x.Run == null && x.Name == x.Game.Title ? "Partie habituelle" : x.Name, 20), Ui.T(about, 16, Ui.Muted), Tags(x)).M(10).At(0, 1)), () => { }, $"{x.Name} — {x.Game.Title}, {x.PlayTimeText.ToLower()}.{(x.LastPlace != "" ? " Dernier lieu : " + Names.Place(x.LastPlace) + "." : "")}"); b.Name(x.Name); b.MinHeight = 80; b.Padding = new(8, 5, 8, 5); return b;
    }

    UIElement Detail(World x)
    {
        var w = MainWindow.Current; var g = x.Game; var facts = Ui.V(3, Ui.T(g.Title + "  ·  " + g.SystemName, 18, Ui.Muted), Tags(x), Ui.T(x.LastPlace != "" ? Names.Place(x.LastPlace) : x.Started ? "Début de l'aventure" : "Aventure à commencer", 23, Ui.Yellow),
            Ui.H(16, x.Badges < 0 ? null : Ui.T($"{x.Badges} badge{S(x.Badges)}", 19), Ui.T(x.PlayTimeText, 19), Ui.T(Day(x.LastPlayed), 19, Ui.Muted)), x.Run is { Falls: > 0 } r ? Ui.T($"{r.Falls} Pokémon perdu{S(r.Falls)}{(r.Over ? " · défi terminé" : "")}", 18, Ui.Red) : null);
        var acts = new StackPanel(); void Act(string text, string icon, Func<Task> a, string help, string style = "Line") { var b = Ui.Btn(Ui.H(12, Ui.Icon(icon, 1.8), Ui.T(text, 20)), a, help, style).Name(text); acts.Children.Add(b); }
        Task Now(Action a) { a(); return Task.CompletedTask; }
        _play = Ui.Btn(x.Started ? "Jouer" : "Commencer", () => Library.Play(g, run: x.Run), x.Started ? "Reprend exactement là où tu t'es arrêté." : "Lance ce monde pour la première fois.", "Main", "jouer", 26); _play.IsEnabled = !g.Missing;
        Act("Jouer avec des amis", "coop", () => Now(() => w.Go(new CoopPage(g, x.Run))), "Ouvre ce monde à tes amis : ils te rejoignent avec un code.");
        Act("Règles de ce monde", "defi", () => Rules(x), "Son défi, son mélange et sa graine.");
        Act("Garder comme preset", "etoile", () => PresetsPage.SaveAs(x.ToPreset()), "Enregistre sa configuration pour la réutiliser ou l'envoyer à un ami.");
        Act("Refaire le même", "des", () => Now(() => w.Go(new NewWorldPage(x.ToPreset() with { Name = "" }, w.Original(g)))), "Mêmes règles et même mélange, avec une nouvelle graine et une partie neuve.");
        if (x.HasOwnSave) Act("Sauvegardes", "note", () => SavesOf(x), "Importer, exporter ou revenir à une sauvegarde plus ancienne.");
        Act("Renommer", "bulle", async () => { var n = await w.Prompt("Renommer ce monde", "Son aventure ne change pas.", x.Name, max: 40); if (!string.IsNullOrWhiteSpace(n)) { Worlds.Rename(x, n); Refresh(); } }, "Donne un autre nom à ce monde.");
        Act("Fiche du jeu", "jeux", () => Now(() => w.Go(new GamePage(g))), "Moteur, codes de triche et réglages communs à tous les mondes de ce jeu.");
        var remove = Ui.Btn("Supprimer ce monde", () => Delete(x), "Retire ce monde et sa sauvegarde. Tu pourras le récupérer.", "Card", "quitter", 19);
        var party = new StackPanel(); party.Children.Add(Ui.T("ÉQUIPE", 16, Ui.Muted).M(4, 0, 0, 4)); foreach (var p in x.Party.Take(6)) party.Children.Add(GamePage.MonLine(p)); if (x.Party.Count == 0) party.Children.Add(Ui.T("Elle s'affichera ici après ta première séance.", 17, Ui.Muted, true).M(4, 4));
        var top = Ui.G("", "Auto,*", Picture(x, 176, 124).At(0, 0), facts.M(16).At(0, 1)); facts.VerticalAlignment = VerticalAlignment.Center;
        return Ui.Panel(x.Name, "globe", Ui.G("Auto,*,Auto", "*,*", top.At(0, 0, 1, 2), Ui.Scroll(Ui.V(2, _play, acts)).M(0, 10, 8).At(1, 0), remove.M(0, 6, 8).At(2, 0), Ui.Scroll(party).M(0, 14).At(1, 1, 2)), pad: new(12, 10, 10, 8));
    }

    public static async Task Delete(World x, Action? after = null)
    {
        var w = MainWindow.Current; var name = x.Name; string what;
        if (x.Run is { OwnSave: false }) what = $"« {name} » se joue sur la partie habituelle de {x.Game.Title} : seuls son tableau et ses règles partent, ta sauvegarde ne change pas.";
        else
        {
            var bits = new List<string>(); if (x.PlaySeconds >= 60) bits.Add(x.PlayTimeText + " de jeu"); if (x.Badges >= 0) bits.Add($"{x.Badges} badge{S(x.Badges)}"); if (x.Party.Count > 0) bits.Add($"une équipe de {x.Party.Count}");
            what = $"« {name} » part avec SA SAUVEGARDE, ses états et ses copies de secours{(bits.Count > 0 ? " : " + string.Join(", ", bits) : "")}.";
            if (x.Run == null && Worlds.SharedRuns(x.Game) is { Count: > 0 } l) what += $"\n\n{(l.Count > 1 ? $"{l.Count} mondes se jouent" : "Un monde se joue")} sur cette même sauvegarde et part{(l.Count > 1 ? "ent" : "")} avec elle : {string.Join(", ", l.Select(r => r.Name))}.";
        }
        if (await w.Ask("Supprimer ce monde ?", what + "\n\nTu pourras le récupérer dans Mondes, puis « Mondes supprimés ». Le jeu reste dans ta bibliothèque.", "Garder ce monde", "Supprimer le monde") != 1) return;
        Worlds.Delete(x); w.Toast($"« {name} » est supprimé. Il reste récupérable dans « Mondes supprimés ».", NoticeKind.Good);
        if (after != null) after(); else if (w.Shown is { } p) p.Refresh(); w.UpdateWho();
    }
    async Task Trash()
    {
        var w = MainWindow.Current; var l = Worlds.Trash(); if (l.Count == 0) { w.Toast("Aucun monde supprimé."); return; }
        var i = await w.Pick("Mondes supprimés", [.. l.Select(t => $"{t.Name} — {t.GameTitle}, supprimé le {t.Deleted:d MMMM 'à' HH:mm}")], -1, "Choisis un monde à récupérer, avec sa sauvegarde."); if (i < 0) return;
        var x = Worlds.Restore(l[i]); _key = x.Key; Refresh(); w.UpdateWho(); w.Toast($"« {x.Name} » est de retour.", NoticeKind.Good);
    }
    public static Task Rules(World x) => MainWindow.Current.Sheet(x.Name, _ => { var s = Ui.Scroll(Ui.T(Describe(x), 20, wrap: true)); s.MaxHeight = 420; return s; }, 760);
    public static string Describe(World x)
    {
        var p = x.ToPreset(); var t = ChallengeEditor.Summary(x.Rules) + "\n\n" + MixText(p, x.Run?.Plan is { Enabled: true } plan ? plan.Seed : x.Game.Randomized ? x.Game.Seed : null);
        if (x.Run?.HostName is { Length: > 0 } h) t += $"\n\nDernier hôte : {h}. Accéléré du salon : {SpeedText(p)}."; return t + (x.Run != null ? "\n\nCes règles sont fixées depuis la création du monde." : "\n\nPartie habituelle du jeu : son défi se change dans la fiche du jeu.");
    }
    public static string MixText(GamePreset p, long? seed) => p.Mix == null && !p.AllMons ? "Jeu d'origine, sans mélange." : $"{(p.AllMons ? AllMons.Name + "." : "")}{(p.AllMons && p.Mix != null ? " " : "")}{(p.Mix == null ? "" : $"Jeu mélangé : {Changed(p.Mix)} réglage{S(Changed(p.Mix))} modifié{S(Changed(p.Mix))}.")} Graine : {(seed is { } n ? n.ToString() : "nouvelle à chaque monde")}.{(p.SameMixForAll ? "" : " Mélange différent pour chaque joueur.")}";
    public static int Changed(RandomizerSettings s) => RandomizerCatalog.Fields.Count(f => s[f.Key] != f.Default);
    public static string SpeedText(GamePreset p) => CoopPage.Speeds.First(s => s.Item1 == p.Speed).Item2.ToLower() + (p.Speed is SpeedRule.Vote or SpeedRule.Direct ? $", ×{p.TopSpeed} au plus{(p.SameSpeed ? ", même vitesse pour tous" : "")}" : "");

    /// <summary>Tout ce qui touche à la sauvegarde d'une partie, depuis sa fiche ou celle de son jeu.</summary>
    internal static async Task SavesOf(World x)
    {
        var w = MainWindow.Current; var saves = x.Saves; bool has = File.Exists(saves.SavPath); var items = new List<(string, Func<Task>)> { ("Importer une sauvegarde (.sav, .dsv)", () => Library.ImportSave(x)) };
        if (has) { items.Add(("Exporter la sauvegarde (.sav)", () => Library.ExportSave(x))); items.Add(($"Revenir à une sauvegarde plus ancienne ({saves.Backups().Count})", () => Library.Backups(x))); items.Add(("Redémarrer depuis la dernière sauvegarde du jeu", () => Library.Play(x.Game, false, x.Run))); if (x.Run == null) items.Add(("Supprimer cette partie", () => Delete(x))); }
        var i = await w.Pick("Sauvegardes de " + x.Name, [.. items.Select(z => z.Item1)], -1, "PokeCoop garde les 12 dernières versions de chaque monde."); if (i < 0) return; await items[i].Item2(); if (!w.InGame) w.Shown?.Refresh();
    }
}

/// <summary>Lignes de réglage d'une configuration de partie, pour créer un monde ou modifier un preset.</summary>
public sealed class PresetEditor(GamePreset p, bool friends, Action changed)
{
    public GamePreset P = p; public int? Generation; public bool Friends = friends; public bool AlreadyMixed; /// <summary>Le jeu du monde à créer ; null dans un preset, qui sert à plusieurs jeux.</summary>
    public GameEntry? Game; readonly StackPanel _host = new();
    void Set(GamePreset p) { P = p; changed(); MainWindow.Current.Dispatcher.BeginInvoke(Fill); }
    public StackPanel Build() { if (_host.Parent is ContentControl c) c.Content = null; else if (_host.Parent is Decorator d) d.Child = null; Fill(); return _host; }
    void Fill()
    {
        var w = MainWindow.Current; _host.Children.Clear(); void Add(UIElement e) => _host.Children.Add(e); void Title(string t) => Add(Ui.T(t, 17, Ui.Muted).M(12, 10, 0, 2));
        Title("DÉFI");
        Add(Ui.Row("Règles", () => ChallengeEditor.Describe(P.Rules), async () => { if (await ChallengeEditor.Edit(P.Rules, Friends) is { } r) Set(P with { Rules = r }); }, Friends ? "Nuzlocke, Soul Link, vies, limite de niveau…" : "Nuzlocke, vies, limite de niveau, type imposé…"));
        Title("RANDOMIZER");
        if (AlreadyMixed) Add(Ui.T("Ce jeu est déjà mélangé : le monde garde ce mélange.", 18, Ui.Muted, true).M(12, 2, 12, 4));
        else
        {
            if (Game == null || AllMons.Offered(Game)) Add(AllMons.Toggle(Game, () => P.AllMons, v => Set(P with { AllMons = v })));
            Add(Ui.Toggle("Mélanger le jeu", () => P.Mix != null, v => Set(P with { Mix = v ? Start() : null }), "Rencontres, starters, dresseurs, talents, objets… Le jeu d'origine reste intact."));
            if (P.Mix != null) Add(Ui.Row("Réglages du mélange", () => $"{WorldsPage.Changed(P.Mix)} modifiés", async () => { var ed = new RandomizerEditor(P.Mix.ToJson()) { Generation = Generation }; await w.Sheet("Réglages du mélange", _ => new Border { Height = 460, Child = ed.Build() }, 980); Set(P with { Mix = ed.Settings }); }, "Ouvre tous les réglages, avec les modèles et l'import de fichiers." + (P.AllMons ? " Avec les Pokémon de tous les jeux, les sauvages, les starters et les dresseurs changent dans tous les cas." : "")));
            if (P.Mix != null || P.AllMons)
            {
                Add(Ui.Row("Graine", () => P.Seed?.ToString() ?? "Nouvelle à chaque fois", async () => { var t = await w.Prompt("Graine", "Un nombre ou un mot : la même graine redonne le même mélange. Laisse vide pour en tirer une nouvelle à chaque monde.", P.Seed?.ToString() ?? "", max: 24); if (t != null) Set(P with { Seed = t.Trim() == "" ? null : RandomizerPage.ParseSeed(t) }); }, "Impose une graine pour refaire exactement le même jeu, par exemple pour une course entre amis."));
                if (Friends) Add(Ui.Choice("Mélange entre amis", [(true, "Le même pour tous"), (false, "Différent par joueur")], () => P.SameMixForAll, v => Set(P with { SameMixForAll = v }), "Le même : tout le monde trouve les mêmes Pokémon aux mêmes endroits."));
            }
        }
        if (!Friends) return;
        Title("AVEC DES AMIS");
        Add(Ui.Choice("Accéléré", CoopPage.Speeds, () => P.Speed, v => Set(P with { Speed = v }), "Qui décide de la vitesse quand ce monde est ouvert à des amis."));
        if (P.Speed is SpeedRule.Vote or SpeedRule.Direct)
        {
            Add(Ui.Choice("Vitesse la plus haute", [(2, "×2"), (3, "×3"), (4, "×4")], () => P.TopSpeed, v => Set(P with { TopSpeed = v })));
            Add(Ui.Toggle("Même vitesse pour tous", () => P.SameSpeed, v => Set(P with { SameSpeed = v }), CoopPage.SameSpeedHelp));
        }
    }
    internal static RandomizerSettings Start() { try { if (AppState.Settings.LastRandomizer != "") return RandomizerSettings.FromJson(AppState.Settings.LastRandomizer); } catch (System.Text.Json.JsonException) { } return Presets.All[0].Settings; }
}

public enum NewWorldKind { Ask, Normal, Challenge, Mix }

/// <summary>Création d'un monde en quatre étapes : jeu et nom, genre de partie, réglages, récapitulatif.</summary>
public sealed class NewWorldPage : Page
{
    public override string Menu => "mondes";
    public override string Hint => "Rien n'est créé avant la dernière étape.";
    GameEntry? _game; string _name = ""; bool _friends, _named; int _step; bool _models; GamePreset _p; string _from = "Aventure normale"; readonly bool _given;
    static readonly string[] Steps = ["Jeu et nom", "Genre de partie", "Réglages", "Récapitulatif"];
    readonly NewWorldKind _kind;
    /// <param name="kind">Genre déjà choisi sur la fiche du jeu : les étapes qui ne servent plus sont sautées.</param>
    public NewWorldPage(GamePreset? preset = null, GameEntry? game = null, NewWorldKind kind = NewWorldKind.Ask)
    {
        _kind = kind; if (kind == NewWorldKind.Normal) preset = new() { Name = "Aventure normale" };
        _game = game ?? AppState.Library.Where(g => !g.Missing && !g.Randomized).OrderByDescending(g => g.LastActivity).FirstOrDefault() ?? AppState.Library.Where(g => !g.Missing).MaxBy(g => g.LastActivity); _p = preset ?? new(); _given = preset != null; if (preset != null) { _from = preset.Name != "" ? preset.Name : "Comme un autre monde"; _friends = GameModels.ForFriends(preset.Rules); FitGame(); }
        if (kind == NewWorldKind.Challenge) (_step, _models) = (1, true); else if (kind == NewWorldKind.Mix) { _step = 2; _from = "Jeu mélangé"; _p = new() { Mix = PresetEditor.Start() }; FitGame(); }
        _name = Suggest();
    }
    string Suggest() { var b = _from is "Aventure normale" or "Comme un autre monde" or "Comme la dernière fois" or "Règles à ma façon" or "Jeu mélangé" ? _game?.Title ?? "Nouveau monde" : _from; var used = Worlds.All().Select(w => w.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase); if (!used.Contains(b)) return b; for (int i = 2; ; i++) if (!used.Contains($"{b} ({i})")) return $"{b} ({i})"; }
    /// <summary>Un preset mélangé part toujours du jeu d'origine.</summary>
    void FitGame() { if ((_p.Mix != null || _p.AllMons) && _game is { Randomized: true } g) _game = MainWindow.Current.Original(g) ?? _game; }
    protected override object Place => (_step, _models);
    public override bool Back() { if (_kind == NewWorldKind.Challenge && _step == 1 || _kind == NewWorldKind.Mix && _step == 2) return false; if (_kind == NewWorldKind.Challenge && _step == 2) _models = true; else if (_models) { _models = false; Refresh(); return true; } if (_step == 0) return false; _step = _given && _step == 3 ? 0 : _step - 1; Refresh(); return true; }

    public override void Refresh()
    {
        var w = MainWindow.Current; if (AppState.Library.All(g => g.Missing)) { Content = Ui.Panel("Nouveau monde", "plus", Ui.V(10, Ui.T("Il te faut d'abord un jeu : ajoute la ROM d'une de tes cartouches.", 21, wrap: true), Ui.Btn("Ajouter une ROM", Library.Browse, "Choisis un ou plusieurs fichiers sur ton PC.", "Main", "plus", 24)), pad: new(16)); return; }
        var next = _step switch { 0 => Ui.Btn(_given ? "Vérifier" : "Suivant", Next, null, "Main", "jouer", 23), 2 => Ui.Btn("Vérifier", Next, null, "Main", "jouer", 23), _ => null };
        var trail = Ui.H(18, [.. Steps.Select((s, i) => Ui.T($"{i + 1}. {s}", 17, i == _step ? Ui.Yellow : Ui.Muted))]);
        var body = _step switch { 0 => First(), 1 => Kinds(), 2 => Config(), _ => Review() };
        Content = Ui.Panel("Nouveau monde", "plus", Ui.G("Auto,*,Auto", "", trail.M(8, 4, 0, 8).At(0), new Border { Background = Ui.NavyDark, Padding = new(8), Child = Ui.Scroll(body) }.At(1), next?.M(0, 8).At(2)), Ui.T($"{_step + 1}/{Steps.Length}", 21));
        Dispatcher.BeginInvoke(() => { if (IsVisible && !w.HasDialog) MoveFocus(new(System.Windows.Input.FocusNavigationDirection.First)); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }
    async Task Next()
    {
        var w = MainWindow.Current; if (_step == 0 && _game == null) { w.Toast("Choisis d'abord un jeu.", NoticeKind.Warn); return; }
        if (_step == 0 && string.IsNullOrWhiteSpace(_name)) { w.Toast("Donne un nom à ce monde.", NoticeKind.Warn); return; }
        _step = _given && _step == 0 ? 3 : _step + 1; Refresh(); await Task.CompletedTask;
    }
    UIElement First()
    {
        var w = MainWindow.Current; var name = Ui.Field(_name, t => { _name = t; _named = true; }, "Il t'aide à retrouver ce monde. Tu pourras le changer.", 40); name.FontSize = 22;
        return Ui.V(4, Ui.T("NOM DU MONDE", 17, Ui.Muted).M(12, 4, 0, 2), name.M(10, 0, 10, 6),
            Ui.Row("Jeu", () => _game?.Title ?? "Choisir…", async () => { if (await Library.PickGame("Dans quel jeu ?") is { } g) { _game = g; FitGame(); if (!_named) _name = Suggest(); Refresh(); } }, "Un des jeux de ta bibliothèque. Tu peux avoir plusieurs mondes sur le même."),
            Ui.Choice("Pour jouer", [(false, "Seul"), (true, "Avec des amis")], () => _friends, v => _friends = v, "Avec des amis : le salon s'ouvre dès que le monde est créé. Un monde créé seul peut être ouvert plus tard."),
            _given ? Ui.T($"Configuration : {_from}", 19, Ui.Yellow).M(12, 10) : null, Ui.T("La partie commence de zéro, avec sa propre sauvegarde. Tes autres mondes ne bougent pas.", 18, Ui.Muted, true).M(12, 10, 12));
    }
    static Button Big(string title, string text, string icon, Func<Task> a, UIElement? tag = null) { var b = Ui.Btn(Ui.G("", "Auto,*", Ui.Icon(icon, 3).At(0, 0), Ui.V(2, Ui.H(12, Ui.T(title, 23), tag), text == "" ? null : Ui.T(text, 17, Ui.Muted, true)).M(14).At(0, 1)), a, text); return b.Name(title); }
    Task Take(GamePreset p, string from, bool edit) { _p = p; _from = from; _models = false; if (GameModels.ForFriends(p.Rules)) _friends = true; FitGame(); if (!_named) _name = Suggest(); _step = edit ? 2 : 3; Refresh(); return Task.CompletedTask; }
    UIElement Kinds()
    {
        var o = new StackPanel(); var w = MainWindow.Current; void Add(UIElement e) => o.Children.Add(e);
        if (_models)
        {
            Add(Ui.T("CHOISIS UN DÉFI — chaque règle reste modifiable ensuite", 17, Ui.Muted).M(8, 4, 0, 4));
            foreach (var m in GameModels.All) Add(Big(m.Name, m.Text, m.Mix != null ? "des" : "defi", async () =>
            {
                if (m.Name == GameModels.Mono)
                {
                    var types = ChallengeTypes; var k = await w.Pick("Quel type ?", ["Au hasard", .. types.Select(Names.Type)], 0, "Tu ne pourras capturer que des Pokémon de ce type."); if (k < 0) return; if (k == 0) { k = 1 + Random.Shared.Next(types.Count); w.Toast($"Le sort a choisi : type {Names.Type(types[k - 1])} !", NoticeKind.Good); }
                    await Take(m with { Rules = m.Rules with { OnlyType = types[k - 1] } }, $"{m.Name} {types[k - 1]}", true); return;
                }
                await Take(m, m.Name, true);
            }, GameModels.ForFriends(m.Rules) ? Ui.T("À PLUSIEURS", 15, Ui.Hex("#9CCBFF")) : m.Mix != null ? Ui.T("RANDOMISÉ", 15, Ui.Hex("#C9A0FF")) : null));
            Add(Big("Règles à ma façon", "Pars d'un Nuzlocke et règle tout toi-même.", "reglages", () => Take(new() { Rules = new(ChallengeMode.Nuzlocke) }, "Règles à ma façon", true))); return o;
        }
        Add(Big("Aventure normale", "Toute l'histoire, sans règle spéciale. Un mélange si tu veux.", "maison", () => Take(new(), "Aventure normale", true)));
        Add(Big("Défi", "Nuzlocke, Soul Link, vies, type imposé, Randomlocke : des règles qui corsent l'aventure.", "defi", () => { _models = true; Refresh(); return Task.CompletedTask; }));
        if (AppState.Settings.LastWorld != "" && Try(AppState.Settings.LastWorld) is { } last) Add(Big("Comme la dernière fois", $"Mêmes réglages que ton dernier monde : {Brief(last)}", "retour", () => Take(last with { Name = "" }, "Comme la dernière fois", false)));
        var broken = new List<string>(); var mine = AppState.Presets.List(broken); Add(Ui.T("MES PRESETS", 17, Ui.Muted).M(8, 10, 0, 4));
        foreach (var s in mine) Add(Big(s.Preset.Name, s.Preset.Text != "" ? s.Preset.Text : Brief(s.Preset), "etoile", () => Take(s.Preset, s.Preset.Name, false)));
        Add(Ui.Btn("Importer un preset", async () => { if (await PresetsPage.Import() != null) Refresh(); }, "Un fichier .pokepreset reçu d'un ami, ou des réglages .rnqs.", "Card", "plus", 19)); return o;
    }
    static IReadOnlyList<string> ChallengeTypes => PokeCoop.Pokemon.ChallengeEngine.TypeNames;
    static GamePreset? Try(string json) { try { return GamePreset.FromJson(json); } catch (PresetException) { return null; } }
    public static string Brief(GamePreset p) => $"{(p.Rules.Mode == ChallengeMode.None ? "sans défi" : ChallengeEditor.Describe(p.Rules))}, {(p.AllMons ? "Pokémon de tous les jeux" + (p.Mix == null ? "" : ", jeu mélangé") : p.Mix == null ? "jeu d'origine" : "jeu mélangé")}.";

    UIElement Config() { PresetEditor e = null!; e = new(_p, _friends, () => _p = e.P) { Game = _game, AlreadyMixed = _game is { Randomized: true }, Generation = _game is { } g ? RomGeneration.Detect(Mixes.HeaderPath(g)) : null }; return e.Build(); }
    /// <summary>Le preset demande peut-être les Pokémon de tous les jeux pour un jeu qui ne les a pas.</summary>
    bool All => _p.AllMons && AllMons.Offered(_game);
    bool Mixed => (_p.Mix != null || All) && _game is { Randomized: false };
    UIElement Review()
    {
        var solo = GameModels.ForFriends(_p.Rules) && !_friends;
        var name = _kind is NewWorldKind.Challenge or NewWorldKind.Mix ? (UIElement)Ui.Row(_name, () => "Changer le nom", async () => { var n = await MainWindow.Current.Prompt("Nom du monde", "Il t'aide à le retrouver.", _name, max: 40); if (!string.IsNullOrWhiteSpace(n)) { _name = n.Trim(); _named = true; Refresh(); } }) : Ui.T(_name, 27, Ui.Yellow).M(8, 2);
        return Ui.V(8, name, Ui.T($"{_game!.Title} · {_from}", 19, Ui.Muted).M(8), Ui.T(ChallengeEditor.Summary(_p.Rules), 20, wrap: true).M(8, 4, 8),
            Ui.T(_game.Randomized ? $"Jeu déjà mélangé, graine {_game.Seed}." : WorldsPage.MixText(_p with { AllMons = All }, _p.Seed), 20, wrap: true).M(8, 4, 8), AllMons.Offered(_game) ? AllMons.Toggle(_game, () => _p.AllMons, v => { _p = _p with { AllMons = v }; Dispatcher.BeginInvoke(Refresh); }) : _p.AllMons && _game is { Randomized: false } ? Ui.T($"« {AllMons.Name} » existe seulement pour Pokémon Noir 2 en anglais : ce monde ne l'aura pas.", 19, Ui.Yellow, true).M(8, 4, 8) : null, _friends ? Ui.T($"Accéléré du salon : {WorldsPage.SpeedText(_p)}.", 20, wrap: true).M(8, 4, 8) : null,
            solo ? Ui.T("Ces règles sont prévues pour plusieurs joueurs. Seul, il n'y aura ni lien ni duel.", 19, Ui.Yellow, true).M(8, 4, 8) : null, Ui.T("Partie neuve, avec sa propre sauvegarde. Les règles ne changent plus une fois le monde commencé.", 18, Ui.Muted, true).M(8, 4, 8),
            Ui.G("", "*,*", Ui.Btn(_friends ? "Créer et inviter" : "Commencer", () => Start(_friends), _friends ? "Crée le monde, puis prépare le salon." : "Crée le monde et lance le jeu.", "Main", "jouer", 25).At(0, 0), Ui.Btn("Changer les réglages", () => { _step = 2; Refresh(); }, "Revient à l'étape des réglages.", "Card", "reglages", 20).At(0, 1)),
            Ui.Btn("Garder comme preset", () => PresetsPage.SaveAs(_p with { Name = _name }), "Enregistre cette configuration pour la réutiliser en un clic.", "Card", "etoile", 19));
    }
    async Task Start(bool friends)
    {
        var w = MainWindow.Current; var g = _game!; var plan = RandomizerPlan.Off;
        if (Mixed)
        {
            if (All && AllMons.Problem(g) is { } why) { await w.Ask(AllMons.Name, why + "\n\nTu peux aussi couper cette option dans les réglages.", "D'accord"); Refresh(); return; }
            plan = new(true, _p.SameMixForAll, _p.Seed ?? Seeds.New(), _p.Mix?.ToJson() ?? "", All); if (_p.Mix != null) { AppState.Settings.LastRandomizer = plan.SettingsJson; AppState.SaveSettings(); }
            if (await RandomizerPage.Make(g, CoopPage.Mine(plan)) is not { } mixed) return; g = mixed;
        }
        else if (g.Randomized) plan = new(true, true, g.Seed, g.RandomizerJson!, g.AllMons);
        var world = Worlds.Create(g, _name, _p, plan); w.Home(); w.Go(new GamePage(w.Original(g) ?? g)); if (friends) w.Go(new CoopPage(g, world.Run)); else await Library.Play(g, false, world.Run);
    }
}

/// <summary>Les presets du joueur : créer, modifier, importer, exporter, et partir d'eux pour un nouveau monde.</summary>
public sealed class PresetsPage(string? selected = null) : Page
{
    public override string Menu => "mondes";
    public override string Hint => "Un preset garde toutes les règles d'une partie. Glisse un fichier .pokepreset dans la fenêtre pour l'ajouter.";
    string? _path = selected; bool _told;
    public override void Refresh()
    {
        var w = MainWindow.Current; var broken = new List<string>(); var all = AppState.Presets.List(broken); if (broken.Count > 0 && !_told) { _told = true; w.Toast("Preset illisible, ignoré — " + broken[0], NoticeKind.Warn); }
        var cur = all.FirstOrDefault(p => p.Path == _path) ?? all.FirstOrDefault(); _path = cur?.Path; var list = new StackPanel();
        foreach (var s in all) { var b = Ui.Btn(Ui.V(0, Ui.T(s.Preset.Name, 20), Ui.T(NewWorldPage.Brief(s.Preset), 15, Ui.Muted)), () => { _path = s.Path; Refresh(); }, null, "Line").Name(s.Preset.Name); if (s == cur) b.Tag = "on"; list.Children.Add(b); }
        if (all.Count == 0) list.Children.Add(Ui.T("Aucun preset pour l'instant.", 19, Ui.Muted, true).M(8, 10));
        var left = Ui.G("Auto,*,Auto", "", Ui.Btn("Créer un preset", Create, "Pars d'un modèle connu, puis change ce que tu veux.", "Main", "plus", 21).At(0), Ui.Scroll(list).At(1), Ui.Btn("Importer un fichier", async () => { if (await Import() is { } p) { _path = p.Path; Refresh(); } }, "Un fichier .pokepreset, ou des réglages .rnqs d'Universal Pokémon Randomizer.", "Card", "dossier", 19).At(2));
        UIElement right;
        if (cur == null) right = Ui.Panel("Presets", "etoile", Ui.T("Règle une partie une seule fois, puis réutilise-la en un clic : défi, mélange complet, graine, vitesse. Un preset se partage par fichier. Il ne contient ni ROM, ni sauvegarde, ni nom de joueur.", 20, wrap: true), pad: new(16));
        else
        {
            var stored = cur; PresetEditor ed = null!; ed = new(cur.Preset, true, () => { stored = AppState.Presets.Update(stored, ed.P); });
            async Task Edit(string title, string text, string was, int max, Func<string, GamePreset> set) { var t = await w.Prompt(title, text, was, max: max); if (t != null) { AppState.Presets.Update(stored, set(t)); Refresh(); } }
            var acts = new UniformGrid { Columns = 3 }; void Act(string text, string icon, Func<Task> a, string help, string style = "Card") => acts.Children.Add(Ui.Btn(text, a, help, style, icon, 18));
            Act("Nouveau monde", "jouer", () => { w.Go(new NewWorldPage(stored.Preset)); return Task.CompletedTask; }, "Crée un monde avec ce preset : il ne reste que le jeu et le nom à choisir.", "Main");
            Act("Exporter", "dossier", () => Export(stored.Preset), "Écrit un fichier à garder ou à envoyer."); Act("Renommer", "bulle", () => Edit("Nom du preset", "", stored.Preset.Name, GamePreset.MaxName, t => stored.Preset with { Name = GamePreset.Clean(t, GamePreset.MaxName, stored.Preset.Name) }), "Change son nom.");
            Act("Description", "note", () => Edit("Description", "Une phrase pour t'y retrouver. Elle part avec le fichier exporté.", stored.Preset.Text, GamePreset.MaxText, t => stored.Preset with { Text = t }), "Ajoute une phrase.");
            Act("Dupliquer", "etoile", () => { _path = AppState.Presets.Add(stored.Preset).Path; Refresh(); return Task.CompletedTask; }, "Pars de ce preset pour en faire un autre.");
            Act("Supprimer", "quitter", async () => { if (await w.Ask("Supprimer ce preset ?", $"« {stored.Preset.Name} » disparaît de la liste. Les mondes déjà créés ne changent pas.", "Garder", "Supprimer le preset") == 1) { AppState.Presets.Remove(stored); _path = null; Refresh(); } }, "Le retire de ta liste.");
            right = Ui.Panel(cur.Preset.Name, "etoile", Ui.G("Auto,Auto,*", "", acts.At(0), cur.Preset.Text == "" ? null : Ui.T(cur.Preset.Text, 18, Ui.Muted, true).M(12, 8, 12).At(1), new Border { Background = Ui.NavyDark, Margin = new(4, 8, 4, 4), Padding = new(4), Child = Ui.Scroll(ed.Build()) }.At(2)), pad: new(6));
        }
        Content = Ui.G("", "300,*", left.At(0, 0), ((FrameworkElement)right).M(12).At(0, 1));
    }
    async Task Create()
    {
        var w = MainWindow.Current; var m = GameModels.All; var k = await w.Pick("Partir de quel modèle ?", ["Aventure normale — Aucune règle au départ.", .. m.Select(p => $"{p.Name} — {p.Text}")], -1); if (k < 0) return;
        var model = k == 0 ? new GamePreset { Name = "Mon preset" } : m[k - 1]; var n = await w.Prompt("Nom du preset", "", model.Name, "Créer", GamePreset.MaxName); if (string.IsNullOrWhiteSpace(n)) return; _path = AppState.Presets.Add(model with { Name = n.Trim() }).Path; Refresh();
    }
    /// <summary>Enregistre une configuration dans les presets du joueur.</summary>
    public static async Task SaveAs(GamePreset p)
    {
        var w = MainWindow.Current; var n = await w.Prompt("Garder comme preset", $"Règles : {NewWorldPage.Brief(p)} Une nouvelle graine sera tirée à chaque monde, sauf si tu en imposes une.", p.Name, "Enregistrer", GamePreset.MaxName); if (string.IsNullOrWhiteSpace(n)) return;
        var s = AppState.Presets.Add(p with { Name = n.Trim() }); w.Toast($"Preset « {s.Preset.Name} » enregistré.", NoticeKind.Good);
    }
    /// <summary>Importe un fichier après l'avoir vérifié. En cas d'erreur, un message l'explique et rien n'est ajouté.</summary>
    public static async Task<StoredPreset?> Import(string? file = null)
    {
        var w = MainWindow.Current; file ??= Dialogs.Open("Importer un preset", Dialogs.AnyPreset); if (file == null) return null; var notes = new List<string>();
        try { var s = AppState.Presets.Add(GamePreset.FromFile(file, notes)); w.Toast($"Preset « {s.Preset.Name} » importé. {string.Join(" ", notes)}".Trim(), NoticeKind.Good); return s; }
        catch (PresetException e) { await w.Ask("Import impossible", $"{Path.GetFileName(file)}\n\n{e.Message}\n\nRien n'a été ajouté.", "D'accord"); return null; }
    }
    public static Task Export(GamePreset p)
    {
        if (Dialogs.Save("Exporter le preset", p.Name + GamePreset.Extension, p.Mix == null ? Dialogs.PresetFilter : Dialogs.PresetFilter + "|Réglages Universal Pokémon Randomizer (mélange seulement)|*.rnqs") is not { } f) return Task.CompletedTask;
        if (Path.GetExtension(f).Equals(".rnqs", StringComparison.OrdinalIgnoreCase) && p.Mix != null) { var c = p.Mix.Clone(); c["romName"] = RandomizerSettings.Defaults["romName"]; c.ToRnqsFile(f); } else Core.Storage.AtomicFile.WriteText(f, p.ToJson());
        MainWindow.Current.Toast($"Exporté : {Path.GetFileName(f)}", NoticeKind.Good); return Task.CompletedTask;
    }
}
