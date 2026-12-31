using System.IO;
using System.Windows;
using System.Windows.Controls;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Views;

/// <summary>Éditeur complet des réglages du randomizer. Sert aussi à l'hôte d'un salon.</summary>
public sealed class RandomizerPage : Page
{
    public override string Menu => "jeux";
    public override string Hint => "Choisis un modèle, ajuste ce que tu veux, puis crée un monde mélangé. Le jeu d'origine reste intact.";
    GameEntry? _game; readonly RandomizerEditor _ed; string _seed = Seeds.New().ToString();
    public RandomizerPage(GameEntry? g, string? rnqs = null, string? json = null)
    {
        _game = g; _ed = new(json ?? AppState.Settings.LastRandomizer);
        if (rnqs != null) try { _ed.Settings = RandomizerSettings.FromRnqsFile(rnqs); } catch (Exception e) { MainWindow.Current.Toast(e.Message, NoticeKind.Bad); }
    }
    public override void Refresh()
    {
        _ed.Generation = _game == null ? null : RomGeneration.Detect(_game.RomPath); var seed = Ui.Field(_seed, t => _seed = t, "Même jeu, mêmes réglages et même graine donnent toujours le même mélange.", 24); seed.Width = 210;
        var game = Ui.Btn(_game?.Title ?? "Choisir le jeu…", async () => { if (await Library.PickGame("Quel jeu mélanger ?", x => !x.Randomized) is { } g) { _game = g; Refresh(); } }, "Le jeu à mélanger. Il faut une ROM d'origine : les hacks marchent rarement.", _game == null ? "Main" : "Card", "jeux");
        var bar = Ui.G("", "*,Auto,Auto,Auto,Auto", game.At(0, 0), Ui.T("GRAINE", 16, Ui.Muted).M(10, 0, 6).At(0, 1), seed.At(0, 2), Ui.Btn(Ui.Icon("des", 2), () => { _seed = Seeds.New().ToString(); seed.Text = _seed; }, "Tire une autre graine.").Name("Nouvelle graine").At(0, 3), Ui.Btn("Mélanger", Create, "Fabrique la version mélangée, puis crée ton monde dessus.", "Main", "etoile", 22).At(0, 4));
        if (_game != null && _ed.Generation == null) bar.ToolTip = null;
        var save = Ui.Btn("Enregistrer comme preset", () => PresetsPage.SaveAs(new() { Name = "Mon mélange", Mix = _ed.Settings.Clone() }), "Enregistre les réglages actuellement affichés dans tes presets.", "Card", "etoile", 19);
        Content = Ui.Panel("Randomizer", "des", Ui.G("Auto,Auto,*", "", bar.At(0), save.At(1), _ed.Build().At(2)));
    }
    public static long ParseSeed(string t) { t = t.Trim(); if (long.TryParse(t, out var v)) return v; long h = 1469598103934665603; foreach (var c in t) h = unchecked((h ^ c) * 1099511628211); return h & 0x7FFFFFFFFFFF; }
    async Task Create()
    {
        var w = MainWindow.Current; if (_game == null) { w.Toast("Choisis d'abord le jeu à mélanger.", NoticeKind.Warn); return; }
        var json = _ed.Settings.ToJson(); AppState.Settings.LastRandomizer = json; AppState.SaveSettings();
        if (await Make(_game, new RandomizerPlan(true, true, ParseSeed(_seed), json)) is { } e) { w.Toast("Le mélange est prêt : crée ton monde.", NoticeKind.Good); w.Go(new NewWorldPage(null, e)); }
    }
    /// <summary>Fabrique la version mélangée d'un jeu. Null si le joueur renonce ou si le mélange échoue : le message est déjà affiché.</summary>
    public static async Task<GameEntry?> Make(GameEntry g, RandomizerPlan plan)
    {
        var w = MainWindow.Current;
        if (RomGeneration.Detect(g.RomPath) == null && await w.Ask("Jeu non reconnu", "Le randomizer ne reconnaît pas cette ROM : c'est souvent le cas des hacks. L'essai peut échouer ou donner un jeu instable.", "Essayer quand même", "Annuler") != 0) return null;
        if (plan.SettingsJson != "" && !PlaySession.Randomizer.IsInstalled && await w.Ask("Module à télécharger", "Le mélange utilise Universal Pokémon Randomizer FVX, un logiciel libre. PokeCoop va le télécharger depuis GitHub (41 Mo, une seule fois).", "Télécharger", "Annuler") != 0) return null;
        try { var e = await w.Busy(plan.AllMons ? "Pokémon de tous les jeux" : "Randomizer", (s, p, ct) => PlaySession.Randomized(g, plan, null, s, p, ct)); w.UpdateWho(); return e; }
        catch (RandomizerException e) { AppState.Log("[randomizer] " + e.Message + "\n" + e.Details); await w.Ask(plan.AllMons ? "La copie n'a pas pu être faite" : "Le mélange a échoué", e.Message + (plan.AllMons ? "" : e.Details is { Length: > 0 } d ? "\n\n" + (d.Length > 500 ? d[..500] + "…" : d) : ""), "D'accord"); return null; }
    }
}

public sealed class RandomizerEditor
{
    public RandomizerSettings Settings; public int? Generation; string _group = ""; ContentControl _host = null!; ScrollViewer? _leftScroll, _rightScroll; readonly Dictionary<string, double> _offsets = [];
    public RandomizerEditor(string json) { try { Settings = json == "" ? Presets.All[0].Settings : RandomizerSettings.FromJson(json); } catch (Exception) { Settings = Presets.All[0].Settings; } }
    /// <summary>Un nouveau cadre à chaque fois : la page peut être reconstruite pendant que l'ancien est encore affiché.</summary>
    public FrameworkElement Build() { _leftScroll = _rightScroll = null; _host = new() { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch }; Fill(); return _host; }
    void Fill(string? focusGroup = null)
    {
        var leftOffset = _leftScroll?.VerticalOffset ?? 0; if (_rightScroll != null && _group != "") _offsets[_group] = _rightScroll.VerticalOffset;
        var w = MainWindow.Current; var fields = RandomizerCatalog.Fields.Where(f => Generation is not { } g || f.Generations.Contains(g)).ToList(); var groups = fields.Select(f => f.Group).Distinct().ToList(); if (!groups.Contains(_group)) _group = groups[0];
        var left = new StackPanel(); left.Children.Add(Ui.Btn("Modèles", async () =>
        {
            List<(string Name, string Text, RandomizerSettings S)> p = [.. AppState.Presets.List().Where(x => x.Preset.Mix != null).Select(x => ("★ " + x.Preset.Name, x.Preset.Text != "" ? x.Preset.Text : "Ton preset.", x.Preset.Mix!)), .. Presets.All.Select(x => (x.Name, x.Description, x.Settings))];
            var i = await w.Pick("Modèles et presets", p.Select(x => $"{x.Name} — {x.Text}").ToList(), -1, "Remplace tous les réglages actuels. ★ : tes presets."); if (i >= 0) { Settings = p[i].S.Clone(); Fill(); w.Toast($"« {p[i].Name} » appliqué.", NoticeKind.Good); }
        }, "Des réglages tout prêts, et tes propres presets.", "Main", "etoile"));
        foreach (var g in groups)
        {
            int n = fields.Count(f => f.Group == g && Settings[f.Key] != f.Default); var b = Ui.Btn(Ui.G("", "*,Auto", Ui.T(g, 19).At(0, 0), n == 0 ? null : Ui.T(n.ToString(), 17, Ui.Yellow).At(0, 1)), () => { if (_rightScroll != null) _offsets[_group] = _rightScroll.VerticalOffset; _rightScroll = null; _group = g; Fill(g); }, n == 0 ? null : $"{n} réglage{(n > 1 ? "s" : "")} modifié{(n > 1 ? "s" : "")}.", "Line"); b.Name(g); if (g == _group) b.Tag = "on"; left.Children.Add(b); if (g == focusGroup) w.Dispatcher.BeginInvoke(() => b.Focus(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        left.Children.Add(Ui.Btn("Importer", async () =>
        {
            if (Dialogs.Open("Importer des réglages", Dialogs.AnyPreset) is not { } file) return;
            try { if (GamePreset.FromFile(file).Mix is { } m) { Settings = m; Fill(); w.Toast("Réglages importés.", NoticeKind.Good); } else await w.Ask("Rien à importer ici", "Ce preset ne contient pas de mélange, seulement des règles. Importe-le depuis Mondes, puis « Mes presets ».", "D'accord"); }
            catch (PresetException e) { await w.Ask("Import impossible", e.Message + "\n\nTes réglages actuels n'ont pas changé.", "D'accord"); }
        }, "Un preset .pokepreset, ou un fichier .rnqs d'Universal Pokémon Randomizer FVX.", size: 17));
        left.Children.Add(Ui.Btn("Exporter", () => PresetsPage.Export(new() { Name = "Mélange", Mix = Settings }), "Écrit ces réglages dans un fichier .pokepreset ou .rnqs.", size: 17));
        left.Children.Add(Ui.Btn("Enregistrer comme preset", () => PresetsPage.SaveAs(new() { Name = "Mon mélange", Mix = Settings.Clone() }), "Range ces réglages dans tes presets.", size: 17));
        left.Children.Add(Ui.Btn("Partager", async () =>
        {
            var i = await w.Ask("Partager les réglages", "Le code contient tous tes réglages, sans la graine ni le jeu.", "Copier mon code", "Coller un code", "Fermer");
            if (i == 0) { AppState.Copy(Settings.ToUprString()); w.Toast("Code copié.", NoticeKind.Good); }
            else if (i == 1) { var t = await w.Prompt("Coller un code", "", "", max: 8000); if (!string.IsNullOrWhiteSpace(t)) { Settings = RandomizerSettings.FromUprString(t.Trim()); Fill(); } }
        }, "Copie ou colle un code de réglages.", size: 17));
        var right = new StackPanel(); foreach (var f in fields.Where(f => f.Group == _group)) right.Children.Add(Line(f));
        _leftScroll = Ui.Scroll(left); _rightScroll = Ui.Scroll(right);
        var leftScroll = _leftScroll; var rightScroll = _rightScroll; var rightOffset = _offsets.GetValueOrDefault(_group);
        _host.Content = Ui.G("", "270,*", leftScroll.At(0, 0), new Border { Background = Ui.NavyDark, Margin = new(8, 6, 6, 6), Padding = new(4), Child = rightScroll }.At(0, 1));
        leftScroll.ScrollToVerticalOffset(leftOffset); rightScroll.ScrollToVerticalOffset(rightOffset);
    }
    Button Line(RandomizerField f) => f.Kind switch
    {
        FieldKind.Bool => Ui.Toggle(f.Label, () => Settings.Bool(f.Key), v => Settings.Set(f.Key, v), f.Help),
        FieldKind.Choice => Ui.Choice(f.Label, f.Choices.Select(c => (c.Value, c.Label)).ToList(), () => Settings[f.Key], v => Settings.Set(f.Key, v), f.Help),
        _ => Ui.Row(f.Label, () => Settings[f.Key], async () => { var t = await MainWindow.Current.Prompt(f.Label, $"{f.Help}\nEntre {f.Min} et {f.Max}.", Settings[f.Key], max: 6); if (t == null) return; if (int.TryParse(t, out var v) && v >= f.Min && v <= f.Max) Settings.Set(f.Key, v); else MainWindow.Current.Toast($"Entre un nombre de {f.Min} à {f.Max}.", NoticeKind.Warn); }, f.Help),
    };
}
