using System.IO;
using Path = System.IO.Path;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Roms;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Views;

public enum NoticeKind { Info, Good, Warn, Bad }

/// <summary>Une page du menu principal.</summary>
public abstract class Page : ContentControl
{
    protected Page() { Focusable = false; HorizontalContentAlignment = HorizontalAlignment.Stretch; VerticalContentAlignment = VerticalAlignment.Stretch; }
    /// <summary>Entrée du menu de gauche à surligner.</summary>
    public abstract string Menu { get; }
    public virtual string Hint => "";
    public abstract void Refresh();
    /// <summary>Retour à l'intérieur de la page (étape précédente). Faux : la fenêtre revient à la page d'avant.</summary>
    public virtual bool Back() => false;
}

public sealed class MainWindow : Window
{
    public static MainWindow Current { get; private set; } = null!;
    readonly Grid _root = new(), _shell = new(), _overlay = new(), _ui = new(); readonly StackPanel _toasts = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Margin = new(0, 18, 0, 0) };
    readonly ContentControl _page = new() { Focusable = false }; readonly PixelText _help = Ui.T("", 21, wrap: true, maxLines: 2); readonly StackPanel _menu = new(); readonly Border _who = new();
    readonly Stack<Page> _back = []; readonly ScaleTransform _scale = new(1, 1); readonly Button _backButton;
    readonly DispatcherTimer _pad = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) }; PadButtons _held; long _repeatAt;
    PlayView? _play; WindowState _normal; bool _closing;
    public double UiScale => _scale.ScaleX;
    public bool InGame => _play != null;
    /// <summary>Vrai si la manette doit agir sur le jeu : fenêtre active, aucun dialogue ouvert. Lu depuis le fil d'émulation.</summary>
    public static bool Accepts => _accepts; static volatile bool _accepts;
    public static bool TypingInGame => _typingInGame;
    static volatile bool _typingInGame;
    public PlayView? Play => _play;

    public MainWindow()
    {
        Current = this; Title = "PokeCoop"; Width = 1320; Height = 800; MinWidth = 860; MinHeight = 540; Background = Ui.Outline; WindowStartupLocation = WindowStartupLocation.CenterScreen; AllowDrop = true; UseLayoutRounding = true;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/PokeCoop;component/Assets/pokecoop.ico"));
        FontFamily = Ui.Font; Foreground = Brushes.White;

        var land = Ui.Pic(PixelArt.Landscape(480, 270, DateTime.Now.DayOfYear, DateTime.Now.TimeOfDay.TotalHours), 1); land.Width = land.Height = double.NaN; land.Stretch = Stretch.UniformToFill;
        _backButton = Ui.Btn("RETOUR", GoBack, "Revient à l'écran précédent (Échap, ou B à la manette).", "Card", "retour", 27); _backButton.Margin = new(12, 0, 0, 0); _backButton.Width = 190;
        var info = Ui.Frame(_help, Ui.Grey, Ui.GreyDeep, new(18, 0, 18, 0)); _help.VerticalAlignment = VerticalAlignment.Center;
        var bottom = Ui.G("", "*,Auto", info.At(0, 0), _backButton.At(0, 1)).At(2, 0, 1, 2);
        var logo = Logo(); logo.HorizontalAlignment = HorizontalAlignment.Left; logo.VerticalAlignment = VerticalAlignment.Center;
        _who.HorizontalAlignment = HorizontalAlignment.Right; _who.VerticalAlignment = VerticalAlignment.Center;
        foreach (var r in new[] { new GridLength(78), new GridLength(1, GridUnitType.Star), new GridLength(80) }) _shell.RowDefinitions.Add(new() { Height = r });
        _shell.ColumnDefinitions.Add(new() { Width = new(276) }); _shell.ColumnDefinitions.Add(new());
        _shell.Margin = new(44, 10, 44, 20);
        foreach (var e in new UIElement[] { logo.At(0, 0), _who.At(0, 1), Ui.Frame(_menu, pad: new(0, 12, 0, 12)).M(0, 0, 14, 14).At(1, 0), _page.M(0, 0, 0, 14).At(1, 1), bottom }) _shell.Children.Add(e);

        _ui.LayoutTransform = _scale; _overlay.LayoutTransform = _scale; _toasts.LayoutTransform = _scale;
        _ui.Children.Add(_shell); _root.Children.Add(land); _root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(60, 11, 18, 38)) }); _root.Children.Add(_ui); _root.Children.Add(_overlay); _root.Children.Add(_toasts); Content = _root;

        BuildMenu(); Ui.HelpChanged = t => _help.Text = t;
        SizeChanged += (_, _) => Rescale(); PreviewKeyDown += OnKey; Drop += async (_, e) => { if (_play == null && e.Data.GetData(DataFormats.FileDrop) is string[] f) await Library.AddFiles(f); }; DragOver += (_, e) => { e.Effects = _play == null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        _pad.Tick += (_, _) => PadMenu(); _pad.Start(); Closing += OnClosing; Loaded += async (_, _) => { Rescale(); Go(new HomePage()); if (AppState.Settings.Fullscreen) ToggleFullscreen(); if (!AppState.Settings.Welcomed) await Welcome(); CleanMixes(); await UpdateFlow.SearchQuietly(); };
        Deactivated += (_, _) => { _accepts = false; _play?.DeactivateInput(); };
    }

    void Rescale() { var s = Math.Clamp(Math.Min(ActualWidth / 1300, ActualHeight / 780), .62, 2.4); _scale.ScaleX = _scale.ScaleY = s; _play?.Rescale(s); }

    static Grid Logo()
    {
        Polygon P(string pts, Brush b) => new() { Points = PointCollection.Parse(pts), Fill = b };
        var g = new Grid { Width = 250, Height = 62 }; g.Children.Add(P("0,0 250,0 224,62 0,62", Ui.Outline)); g.Children.Add(P("4,4 243,4 220,58 4,58", Ui.Hex("#5C86D6"))); g.Children.Add(P("8,8 236,8 217,54 8,54", Ui.Hex("#27407A")));
        var t = Ui.H(0, Ui.T("POKE", 40, Ui.Hex("#EAF2FF")), Ui.T("COOP", 40, Ui.Hex("#6CC8FF")).M(6)); t.Margin = new(18, 0, 0, 2); t.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(t); return g;
    }

    static readonly (string Key, string Icon, string Text, string Help)[] Entries =
    [
        ("accueil", "maison", "ACCUEIL", "L'écran titre : ton dernier monde, prêt à reprendre."),
        ("mondes", "globe", "MONDES", "Tous tes mondes : joue, renomme, supprime, ou crées-en un nouveau."),
        ("coop", "coop", "À PLUSIEURS", "Ouvre un monde à tes amis, ou rejoins-les avec leur code."),
        ("banque", "boite", "BANQUE", "Range tes Pokémon et fais-les passer d'un monde à l'autre."),
        ("presets", "etoile", "PRESETS", "Retrouve, modifie et partage tes presets."),
        ("jeux", "jeux", "MES JEUX", "Tes ROM, tes patchs et tes versions mélangées."),
        ("reglages", "reglages", "RÉGLAGES", "Jeu, image, son, commandes, multijoueur."),
        ("quitter", "quitter", "QUITTER", "Ferme PokeCoop. Ta progression est déjà enregistrée."),
    ];
    void CleanMixes()
    {
        try { if (Mixes.Clean(DateTime.Now.AddDays(-1)) is { Count: > 0 } x) { Toast($"{(x.Count == 1 ? "Une copie mélangée ne servait" : $"{x.Count} copies mélangées ne servaient")} plus à aucun monde : {Mixes.Size(x.Bytes)} libérés.", NoticeKind.Good); if (Shown is Library or HomePage) Shown.Refresh(); } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[mélanges] " + e.Message); }
    }
    void BuildMenu()
    {
        foreach (var (key, icon, text, help) in Entries)
        {
            var b = Ui.Btn(Ui.H(16, Ui.Icon(icon, 2.6), Ui.T(text, 26)), () => { if (key == "quitter") Close(); else Open(key); return Task.CompletedTask; }, help, "Menu"); b.Name(text); b.Height = 52; b.Uid = key; _menu.Children.Add(b);
        }
    }
    public void Open(string key) { _back.Clear(); Go(key switch { "mondes" => new WorldsPage(), "presets" => new PresetsPage(), "jeux" => new Library(), "coop" => new CoopPage(), "mix" => new RandomizerPage(null), "banque" => new BankPage(), "reglages" => new SettingsPage(), _ => new HomePage() }); }
    /// <summary>Écran titre : le dernier monde et les suivants.</summary>
    public void Home() => Open("");
    /// <summary>Relance le dernier monde ; sans monde, l'écran titre explique par où commencer.</summary>
    public async Task Continue() { if (Worlds.Last() is { } w) await Library.Play(w.Game, run: w.Run); else { Home(); Toast("Aucun monde à continuer. Crée le premier !"); } }
    public Page? Shown => _page.Content as Page;
    public bool HasDialog => _overlay.Children.Count > 0;
    /// <summary>Le jeu dont vient une version mélangée ; le jeu lui-même s'il est d'origine, ou null si l'original n'est plus là.</summary>
    public GameEntry? Original(GameEntry g) => g.BaseSha1 == null ? g : AppState.Library.FirstOrDefault(x => x.Sha1 == g.BaseSha1 && !x.Missing);
    public void Go(Page p) { if (_page.Content is Page old && p.GetType() != old.GetType()) _back.Push(old); Show(p); }
    void Show(Page p)
    {
        _page.Content = p; p.Refresh(); _help.Text = p.Hint; UpdateWho(); _backButton.IsEnabled = _back.Count > 0 || p is not HomePage;
        foreach (Button b in _menu.Children) b.Tag = b.Uid == p.Menu ? "on" : null;
        if (Keyboard.FocusedElement is not DependencyObject d || !_menu.IsAncestorOf(d)) Dispatcher.BeginInvoke(() => { if (_overlay.Children.Count == 0 && _play == null) ((UIElement?)_menu.Children.Cast<Button>().FirstOrDefault(b => b.Uid == p.Menu))?.Focus(); }, DispatcherPriority.Loaded);
    }
    public void GoBack() { if (Shown?.Back() == true) return; if (_back.Count > 0) Show(_back.Pop()); else if (Shown is not HomePage) Home(); }
    public void UpdateWho()
    {
        var s = AppState.Settings; var n = Worlds.All().Count;
        _who.Child = Ui.Frame(Ui.H(12, Ui.T(Gamepad.Connected ? "MANETTE PRÊTE" : "", 16, Ui.Good), Ui.T(n == 0 ? "AUCUN MONDE" : n == 1 ? "1 MONDE" : $"{n} MONDES", 18, Ui.Muted), Ui.T(s.PlayerName, 24), Ui.Avatar(s.Look, 2)), pad: new(16, 3, 14, 3));
    }

    // ---- Jeu -------------------------------------------------------------------------------
    public void StartPlay(PlaySession s)
    {
        _play = new PlayView(s); _ui.Children.Clear(); _root.Children.Insert(3, _play); _play.Rescale(_scale.ScaleX); _play.Focus(); Title = $"{s.Game.Title} — PokeCoop";
    }
    public async Task StopPlay(string? why = null)
    {
        if (_play == null) return; var p = _play; _play = null; p.Close(); _root.Children.Remove(p); _ui.Children.Add(_shell); Title = "PokeCoop";
        await p.Session.DisposeAsync(); _back.Clear(); Show(new HomePage()); if (why != null) Toast(why, NoticeKind.Warn);
    }
    async void OnClosing(object? s, System.ComponentModel.CancelEventArgs e)
    {
        if (_play == null || _closing) return;
        e.Cancel = true; if (_play.Session.Online && await Ask("Quitter la partie ?", "Ta progression est enregistrée. Les autres joueurs verront que tu es parti.", "Quitter", "Rester") != 0) return;
        _closing = true; try { await StopPlay(); } catch (Exception x) { AppState.Log("[fermeture] " + x); } Close();
    }
    public void ToggleFullscreen()
    {
        if (WindowStyle != WindowStyle.None) { _normal = WindowState; WindowState = WindowState.Normal; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowState = WindowState.Maximized; }
        else { WindowStyle = WindowStyle.SingleBorderWindow; ResizeMode = ResizeMode.CanResize; WindowState = _normal; }
        AppState.Settings.Fullscreen = WindowStyle == WindowStyle.None; AppState.SaveSettings();
    }

    // ---- Clavier et manette dans les menus ----------------------------------------------------
    void OnKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.F11 || e.Key == Key.System && e.SystemKey == Key.Return) { ToggleFullscreen(); e.Handled = true; return; }
        if (_cancel != null && e.Key == Key.Escape) { _cancel(); e.Handled = true; return; }
        if (_play != null || _overlay.Children.Count > 0) return;
        if (e.Key == Key.Escape && Keyboard.FocusedElement is not TextBox { Text.Length: > 0 }) { GoBack(); e.Handled = true; }
    }
    void PadMenu()
    {
        bool game = _play is { WantsPad: false } && _overlay.Children.Count == 0;
        _typingInGame = game && Keyboard.FocusedElement is TextBox;
        bool active = IsActive || Gamepad.Simulated != null;
        _accepts = active && game;
        var raw = Gamepad.Raw();
        // Un bouton à choisir ne doit ni valider ni fermer la fenêtre qui l'attend.
        if (_capture is { } capture) { _held = (PadButtons)0xFFFF; if (active) capture(raw); return; }
        _play?.PadHotkeys(raw, _accepts);
        if (!active || game) { _held = raw; return; }
        var now = Gamepad.Remap(raw, AppState.Settings.Pad); var t = Environment.TickCount64; var fresh = now & ~_held; if (fresh != 0) _repeatAt = t + 380; var fire = fresh;
        if (now != 0 && now == _held && t > _repeatAt) { fire = now & (PadButtons.Up | PadButtons.Down | PadButtons.Left | PadButtons.Right); _repeatAt = t + 90; }
        _held = now; if (fire == 0) return;
        if ((fire & PadButtons.A) != 0 && Keyboard.FocusedElement is Button b && b.IsEnabled) { ((IInvokeProvider)new ButtonAutomationPeer(b)).Invoke(); return; }
        if ((fire & PadButtons.B) != 0) { if (_cancel != null) _cancel(); else if (_play != null) _play.ToggleMenu(); else GoBack(); return; }
        if ((fire & PadButtons.Start) != 0 && _play != null) { _play.ToggleMenu(); return; }
        var dir = (fire & PadButtons.Up) != 0 ? FocusNavigationDirection.Up : (fire & PadButtons.Down) != 0 ? FocusNavigationDirection.Down : (fire & PadButtons.Left) != 0 ? FocusNavigationDirection.Left : (fire & PadButtons.Right) != 0 ? FocusNavigationDirection.Right : (FocusNavigationDirection?)null;
        if (dir is { } d) { if (Keyboard.FocusedElement is UIElement f && f is not Window) f.MoveFocus(new(d)); else (_overlay.Children.Count > 0 ? (UIElement)_overlay : _menu).MoveFocus(new(FocusNavigationDirection.First)); }
    }

    // ---- Fenêtres intégrées --------------------------------------------------------------------
    Action? _cancel;
    async Task<T> Modal<T>(UIElement body, TaskCompletionSource<T> done, Action? cancel, double width = 620)
    {
        var before = Keyboard.FocusedElement; var oldCancel = _cancel;
        var layer = new Grid { Background = new SolidColorBrush(Color.FromArgb(170, 8, 12, 26)) }; var box = new Border { Child = body, MaxWidth = width, MinWidth = Math.Min(width, 460), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new(20) };
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle); KeyboardNavigation.SetDirectionalNavigation(layer, KeyboardNavigationMode.Contained);
        layer.Children.Add(box); _accepts = false; _overlay.Children.Add(layer); _cancel = cancel ?? (() => { });
        _ = Dispatcher.BeginInvoke(() => box.MoveFocus(new(FocusNavigationDirection.First)), DispatcherPriority.Loaded);
        try { return await done.Task; } finally { _overlay.Children.Remove(layer); _cancel = oldCancel; if (_play != null && !_play.WantsPad) _play.Focus(); else before?.Focus(); }
    }
    static UniformGrid Buttons(params Button[] b) { var g = new UniformGrid { Rows = 1, Margin = new(0, 12, 0, 0) }; foreach (var x in b) g.Children.Add(x); return g; }

    /// <summary>Renvoie l'indice du bouton choisi, -1 si annulé.</summary>
    public Task<int> Ask(string title, string text, params string[] buttons)
    {
        var t = new TaskCompletionSource<int>(); var bs = buttons.Select((b, i) => Ui.Btn(b, () => t.TrySetResult(i), null, i == 0 ? "Main" : "Card")).ToArray();
        return Modal(Ui.Panel(title, null, Ui.V(0, Ui.T(text, 20, wrap: true), Buttons(bs)), pad: new(20, 16, 20, 12)), t, () => t.TrySetResult(-1), 700);
    }
    public Task<string?> Prompt(string title, string text, string initial = "", string ok = "Valider", int max = 200, bool lines = false)
    {
        var t = new TaskCompletionSource<string?>(); var f = Ui.Field(initial, max: max); if (lines) { f.AcceptsReturn = true; f.Height = 150; f.TextWrapping = TextWrapping.Wrap; f.VerticalContentAlignment = VerticalAlignment.Top; } f.SelectAll(); if (!lines) f.KeyDown += (_, e) => { if (e.Key == Key.Return) t.TrySetResult(f.Text); };
        return Modal(Ui.Panel(title, null, Ui.V(10, text == "" ? null : Ui.T(text, 20, wrap: true), f, Buttons(Ui.Btn(ok, () => t.TrySetResult(f.Text), null, "Main"), Ui.Btn("Annuler", () => t.TrySetResult(null)))), pad: new(20, 16, 20, 12)), t, () => t.TrySetResult(null));
    }
    public Task<int> Pick(string title, IReadOnlyList<string> items, int current, string? text = null)
    {
        var t = new TaskCompletionSource<int>(); var list = new StackPanel(); for (int k = 0; k < items.Count; k++) { int i = k; var b = Ui.Btn(Ui.T(items[i], 19, wrap: true), () => t.TrySetResult(i), null, "Line").Name(items[i]); if (i == current) b.Tag = "on"; list.Children.Add(b); }
        var s = Ui.Scroll(list); s.MaxHeight = 470;
        return Modal(Ui.Panel(title, null, Ui.V(8, text == null ? null : Ui.T(text, 19, Ui.Muted, true), s, Ui.Btn("Annuler", () => t.TrySetResult(-1))), pad: new(12)), t, () => t.TrySetResult(-1));
    }
    public async Task<T> Busy<T>(string title, Func<IProgress<string>, IProgress<double>, CancellationToken, Task<T>> work)
    {
        using var cts = new CancellationTokenSource(); var t = new TaskCompletionSource<bool>(); var label = Ui.T("Un instant…", 20, wrap: true); var bar = new ProgressLine();
        var show = Modal(Ui.Panel(title, null, Ui.V(12, label, bar, Ui.Btn("Annuler", cts.Cancel)), pad: new(20, 16, 20, 12)), t, cts.Cancel);
        try { return await work(new Progress<string>(s => { label.Text = s; bar.Value = -1; }), new Progress<double>(v => bar.Value = v), cts.Token); }
        finally { t.TrySetResult(true); await show; }
    }
    Action<PadButtons>? _capture;
    /// <summary>Attend un appui sur la manette. Clear : le joueur a demandé de retirer le bouton.</summary>
    public async Task<(PadButtons? Button, bool Clear)> CapturePad(string title, bool canClear)
    {
        PadButtons? got = null; bool clear = false; var wait = new PadCapture(); var before = _capture;
        try
        {
            await Sheet(title, end =>
            {
                _capture = raw => { if (got == null && wait.Feed(raw) is { } b) { got = b; end(); } };
                return Ui.V(8, Ui.T("Appuie sur le bouton de la manette à utiliser.", 20), Ui.T("Échap pour annuler. Les clics de stick restent réservés au menu.", 17, Ui.Muted, true), canClear ? Ui.Btn("Retirer le bouton", () => { clear = true; end(); }) : null);
            }, 560);
        }
        finally { _capture = before; }
        return (got, clear);
    }
    /// <summary>Affiche un contenu libre avec un bouton Fermer.</summary>
    public Task<bool> Sheet(string title, Func<Action, UIElement> body, double width = 820)
    {
        var t = new TaskCompletionSource<bool>(); void End() => t.TrySetResult(true); var content = body(End);
        return Modal(Ui.Panel(title, null, Ui.G("*,Auto", "", content.At(0), Ui.Btn("Fermer", End).M(0, 10).At(1)), pad: new(16, 12, 16, 10)), t, End, width);
    }

    public void Toast(string text, NoticeKind kind = NoticeKind.Info)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => Toast(text, kind)); return; }
        if (_toasts.Children.OfType<FrameworkElement>().Any(x => x.Tag as string == text)) return;   // déjà affiché : une panne répétée ne remplit pas l'écran
        var b = Ui.Frame(Ui.T(text, 20, wrap: true, maxLines: 5), kind switch { NoticeKind.Good => Ui.Green, NoticeKind.Warn => Ui.Hex("#D79A21"), NoticeKind.Bad => Ui.Hex("#E8364A"), _ => Ui.Blue }, pad: new(16, 8, 16, 8)); b.MaxWidth = 760; b.Margin = new(0, 0, 0, 6); b.Tag = text;
        while (_toasts.Children.Count > 3) _toasts.Children.RemoveAt(0); _toasts.Children.Add(b);
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(text.Length / 14.0, 3, 9)) }; t.Tick += (_, _) => { t.Stop(); _toasts.Children.Remove(b); }; t.Start();
    }

    async Task Welcome()
    {
        var s = AppState.Settings; var looks = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        void Fill() { looks.Children.Clear(); for (int k = 0; k < PixelArt.LookCount; k++) { int i = k; var b = Ui.Btn(Ui.Avatar(i, 3), () => { s.Look = i; Fill(); }); b.Name($"Apparence {i + 1}"); if (s.Look == i) b.Tag = "on"; looks.Children.Add(b); } }
        Fill(); var name = Ui.Field(s.PlayerName, max: 16);
        await Sheet("Bienvenue dans PokeCoop", _ => Ui.V(12, Ui.T("Joue à tes jeux Pokémon GBA, Game Boy et DS avec tes amis, où qu'ils soient. PokeCoop ne fournit aucun jeu : ajoute tes propres ROM, ou glisse-les dans la fenêtre.", 20, wrap: true), Ui.T("Ton nom, visible par les autres joueurs", 18, Ui.Muted), name, Ui.T("Ton apparence", 18, Ui.Muted), looks), 860);
        s.PlayerName = Wire.CleanName(name.Text, 16, s.PlayerName); s.Welcomed = true; AppState.SaveSettings(); UpdateWho(); (_page.Content as Page)?.Refresh();
    }
}

public sealed class ProgressLine : FrameworkElement
{
    double _v = -1; public double Value { get => _v; set { _v = value; InvalidateVisual(); } }
    protected override Size MeasureOverride(Size a) => new(double.IsInfinity(a.Width) ? 200 : a.Width, 18);
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Ui.Outline, null, new(0, 0, ActualWidth, 18)); double w = ActualWidth - 6;
        if (_v >= 0) dc.DrawRectangle(Ui.Green, null, new(3, 3, Math.Round(w * Math.Clamp(_v, 0, 1)), 12)); else for (double x = 0; x < w; x += 24) dc.DrawRectangle(Ui.Blue, null, new(3 + x, 3, Math.Min(12, w - x), 12));
    }
}
