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
    string _last = "";
    protected Page()
    {
        Focusable = false; HorizontalContentAlignment = HorizontalAlignment.Stretch; VerticalContentAlignment = VerticalAlignment.Stretch;
        AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, e) => { if (e.NewFocus is Button b && NameOf(b) is { Length: > 0 } n) _last = n; }), true);
    }
    /// <summary>Onglet à surligner.</summary>
    public abstract string Menu { get; }
    public virtual string Hint => "";
    public abstract void Refresh();
    /// <summary>Retour à l'intérieur de la page (étape précédente). Faux : la fenêtre revient à la page d'avant.</summary>
    public virtual bool Back() => false;
    /// <summary>Ce que la page met en avant : la sélection s'y pose à l'arrivée.</summary>
    public virtual UIElement? Start => null;
    /// <summary>Où l'on est dans la page. Tant que ça ne change pas, une page redessinée garde sa sélection et son défilement.</summary>
    protected virtual object Place => "";
    object? _place;

    static string NameOf(DependencyObject o) => System.Windows.Automation.AutomationProperties.GetName(o);
    static IEnumerable<T> Find<T>(DependencyObject o) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in Find<T>(c)) yield return x; } }
    /// <summary>Pose la sélection : là où elle était, sinon sur le bouton principal, sinon sur le premier élément.</summary>
    public void TakeFocus()
    {
        if (Find<Button>(this).FirstOrDefault(b => b.IsVisible && b.IsEnabled && b.Focusable && NameOf(b) == _last) is { } same && same.Focus()) return;
        if (Start is { IsVisible: true, IsEnabled: true } s && s.Focus()) return; MoveFocus(new(FocusNavigationDirection.First));
    }
    protected override void OnContentChanged(object old, object now)
    {
        base.OnContentChanged(old, now); if (old is not Visual was) { _place = Place; return; }
        bool same = Equals(_place, Place); _place = Place; bool held = Keyboard.FocusedElement is Visual f && was.IsAncestorOf(f); if (!same) { _last = ""; return; }
        var at = Find<ScrollViewer>(was).Where(s => !IsField(s)).Select(s => s.VerticalOffset).ToArray(); if (!held && at.All(y => y == 0)) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(Content, now)) return; var views = Find<ScrollViewer>(this).Where(s => !IsField(s)).ToArray(); if (views.Length == at.Length) for (int i = 0; i < at.Length; i++) if (at[i] > 0) views[i].ScrollToVerticalOffset(at[i]);
            if (held && !MainWindow.Current.HasDialog && !MainWindow.Current.InGame) TakeFocus();
        }, DispatcherPriority.Loaded);
    }
    static bool IsField(ScrollViewer s) => s.TemplatedParent is TextBox;
}

public sealed class MainWindow : Window
{
    public static MainWindow Current { get; private set; } = null!;
    readonly Grid _root = new(), _shell = new(), _overlay = new(), _ui = new(); readonly StackPanel _toasts = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Margin = new(0, 18, 0, 0) };
    readonly ContentControl _page = new() { Focusable = false }; readonly PixelText _help = Ui.T("", 19, wrap: true, maxLines: 2); readonly StackPanel _menu = new() { Orientation = Orientation.Horizontal }; readonly Border _who = new(); readonly FrameworkElement _bar;
    readonly Stack<Page> _back = []; readonly ScaleTransform _scale = new(1, 1); readonly Button _backButton;
    readonly DispatcherTimer _pad = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) }; PadButtons _held; long _repeatAt;
    PlayView? _play; WindowState _normal; bool _closing;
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
        _backButton = Ui.Btn("RETOUR", GoBack, "Revient à l'écran précédent (Échap, ou B à la manette).", "Card", "retour", 22); _backButton.Margin = new(10, 0, 0, 0); _backButton.Width = 150; _backButton.Padding = new(8, 2, 8, 2);
        var info = Ui.Frame(_help, Ui.Grey, Ui.GreyDeep, new(14, 0, 14, 0)); _help.VerticalAlignment = VerticalAlignment.Center;
        var bottom = Ui.G("", "*,Auto", info.At(0, 0), _backButton.At(0, 1)).At(2);
        // En haut : le logo, les cinq onglets, le joueur. Le reste de la fenêtre appartient à la page.
        _bar = Ui.Frame(Ui.G("", "Auto,*,Auto", Logo().At(0, 0), _menu.M(8).At(0, 1), Ui.H(0, _who, Ui.Btn(Ui.Icon("quitter", 2), () => Close(), "Ferme PokeCoop. Ta progression est déjà enregistrée.", "Tab").Name("Quitter")).At(0, 2)));
        foreach (var r in new[] { new GridLength(60), new GridLength(1, GridUnitType.Star), new GridLength(52) }) _shell.RowDefinitions.Add(new() { Height = r });
        _shell.Margin = new(22, 10, 22, 10);
        foreach (var e in new UIElement[] { _bar.At(0), _page.M(0, 10, 0, 10).At(1), bottom }) _shell.Children.Add(e);

        _ui.LayoutTransform = _scale; _overlay.LayoutTransform = _scale; _toasts.LayoutTransform = _scale;
        _ui.Children.Add(_shell); _root.Children.Add(land); _root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(60, 11, 18, 38)) }); _root.Children.Add(_ui); _root.Children.Add(_overlay); _root.Children.Add(_toasts); Content = _root;

        BuildMenu(); Ui.HelpChanged = t => _help.Text = t;
        SizeChanged += (_, _) => Rescale(); PreviewKeyDown += OnKey; Drop += async (_, e) => { if (_play == null && e.Data.GetData(DataFormats.FileDrop) is string[] f) await Library.AddFiles(f); }; DragOver += (_, e) => { e.Effects = _play == null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        _pad.Tick += (_, _) => PadMenu(); _pad.Start(); Closing += OnClosing; Loaded += async (_, _) => { Rescale(); Go(AppState.Settings.Welcomed ? new Library() : new WelcomePage()); if (AppState.Settings.Fullscreen) ToggleFullscreen(); RomFolder.Changed += FolderChanged; RomFolder.Start(); CleanMixes(); await UpdateFlow.SearchQuietly(); };
        Closed += (_, _) => RomFolder.Stop(); Activated += (_, _) => { if (_play == null && Shown is Library l) l.LookForInvite(); };
        Deactivated += (_, _) => { _accepts = false; _play?.DeactivateInput(); };
    }

    /// <summary>
    /// Les menus sont dessinés pour 1160 × 720. Une fenêtre plus petite les réduit ; une plus grande les agrandit moins vite qu'elle, pour montrer aussi plus de choses.
    /// Le jeu garde son propre calcul : son menu de pause a besoin de toute la hauteur.
    /// </summary>
    void Rescale()
    {
        double w = _root.ActualWidth > 0 ? _root.ActualWidth : ActualWidth, h = _root.ActualHeight > 0 ? _root.ActualHeight : ActualHeight, s = Math.Min(w / 1160, h / 720); if (s > 1) s = 1 + (s - 1) * .6;
        _scale.ScaleX = _scale.ScaleY = Math.Clamp(s, .6, 2.4); _play?.Rescale(PlayScale);
    }
    double PlayScale => Math.Clamp(Math.Min(ActualWidth / 1300, ActualHeight / 780), .62, 2.4);

    static Grid Logo()
    {
        Polygon P(string pts, Brush b) => new() { Points = PointCollection.Parse(pts), Fill = b };
        var g = new Grid { Width = 168, Height = 50 }; g.Children.Add(P("0,0 168,0 148,50 0,50", Ui.Hex("#5C86D6"))); g.Children.Add(P("0,0 162,0 143,50 0,50", Ui.Hex("#27407A")));
        var t = Ui.H(0, Ui.T("POKE", 28, Ui.Hex("#EAF2FF")), Ui.T("COOP", 28, Ui.Hex("#6CC8FF")).M(4)); t.Margin = new(12, 0, 0, 2); t.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(t); return g;
    }

    static readonly (string Key, string Icon, string Text, string Help)[] Entries =
    [
        ("jeux", "jeux", "MES JEUX", "Tous tes jeux. Clique sur l'un d'eux pour voir tout ce que tu peux y faire."),
        ("mondes", "globe", "MONDES", "Tous tes mondes : joue, renomme, supprime, ou crées-en un nouveau."),
        ("coop", "coop", "À PLUSIEURS", "Ouvre un salon à tes amis, ou rejoins-les avec leur code."),
        ("banque", "boite", "BANQUE", "Range tes Pokémon et fais-les passer d'un monde à l'autre."),
        ("reglages", "reglages", "RÉGLAGES", "Dossier de ROM, jeu, image, son, commandes, multijoueur, profil."),
    ];
    void CleanMixes()
    {
        try { if (Mixes.Clean(DateTime.Now.AddDays(-1)) is { Count: > 0 } x) { Toast($"{(x.Count == 1 ? "Une copie mélangée ne servait" : $"{x.Count} copies mélangées ne servaient")} plus à aucun monde : {Mixes.Size(x.Bytes)} libérés.", NoticeKind.Good); if (Shown is Library) Shown.Refresh(); } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[mélanges] " + e.Message); }
    }
    void BuildMenu()
    {
        foreach (var (key, icon, text, help) in Entries)
        {
            var b = Ui.Btn(Ui.H(8, Ui.Icon(icon, 1.7), Ui.T(text, 21)), () => Open(key), help, "Tab"); b.Name(text); b.Uid = key; _menu.Children.Add(b);
        }
    }
    /// <summary>L et R de la manette passent d'un onglet à l'autre.</summary>
    void NextTab(int step) { int i = Array.FindIndex(Entries, e => e.Key == Shown?.Menu); if (i >= 0) Open(Entries[(i + step + Entries.Length) % Entries.Length].Key); }
    void FolderChanged(bool library) { if (_play != null) return; if (Shown is Library l && !library) l.Status(); else if (Shown is Library or WelcomePage || library && Shown is GamePage or SettingsPage || Shown is SettingsPage) Shown?.Refresh(); if (library) UpdateWho(); }
    public void Open(string key) { _back.Clear(); Go(key switch { "mondes" => new WorldsPage(), "presets" => new PresetsPage(), "coop" => new CoopPage(), "mix" => new RandomizerPage(null), "banque" => new BankPage(), "reglages" => new SettingsPage(), _ => new Library() }); }
    /// <summary>L'écran principal : la bibliothèque.</summary>
    public void Home() => Open("jeux");
    /// <summary>Relance le dernier monde.</summary>
    public async Task Continue() { if (Worlds.Last() is { } w) await Library.Play(w.Game, run: w.Run); else { Home(); Toast("Aucune partie à continuer. Choisis un jeu !"); } }
    public Page? Shown => _page.Content as Page;
    public bool HasDialog => _overlay.Children.Count > 0;
    /// <summary>Le jeu dont vient une version mélangée ; le jeu lui-même s'il est d'origine, ou null si l'original n'est plus là.</summary>
    public GameEntry? Original(GameEntry g) => g.BaseSha1 == null ? g : AppState.Library.FirstOrDefault(x => x.Sha1 == g.BaseSha1 && !x.Missing);
    public void Go(Page p) { if (_page.Content is Page old && p.GetType() != old.GetType()) _back.Push(old); Show(p); }
    void Show(Page p)
    {
        _page.Content = p; p.Refresh(); _help.Text = p.Hint; UpdateWho(); _backButton.IsEnabled = p is not WelcomePage && (_back.Count > 0 || p is not Library); _bar.IsEnabled = p is not WelcomePage;
        foreach (Button b in _menu.Children) b.Tag = b.Uid == p.Menu ? "on" : null;
        Dispatcher.BeginInvoke(() => { if (_overlay.Children.Count == 0 && _play == null && ReferenceEquals(Shown, p)) p.TakeFocus(); }, DispatcherPriority.Loaded);
    }
    public void GoBack() { if (Shown is WelcomePage || Shown?.Back() == true) return; if (_back.Count > 0) Show(_back.Pop()); else if (Shown is not Library) Home(); }
    public void UpdateWho()
    {
        var s = AppState.Settings; var name = Ui.T(s.PlayerName, 20); name.MaxWidth = 130;
        _who.Child = Ui.Btn(Ui.H(8, Gamepad.Connected ? Ui.Icon("manette", 1.7) : null, name, Ui.Avatar(s.Look, 1.7)), () => Go(new SettingsPage("Profil")), $"Ton nom et ton apparence.{(Gamepad.Connected ? " Manette prête." : "")}", "Tab").Name("Profil");
    }

    // ---- Jeu -------------------------------------------------------------------------------
    public void StartPlay(PlaySession s)
    {
        _play = new PlayView(s); _ui.Children.Clear(); _root.Children.Insert(3, _play); _play.Rescale(PlayScale); _play.Focus(); Title = $"{s.Game.Title} — PokeCoop";
    }
    public async Task StopPlay(string? why = null)
    {
        if (_play == null) return; var p = _play; _play = null; p.Close(); _root.Children.Remove(p); _ui.Children.Add(_shell); Title = "PokeCoop";
        // Retour à la fiche du jeu qu'on vient de quitter : sa partie, ses mondes et la suite sont là.
        await p.Session.DisposeAsync(); _back.Clear(); var g = Mixes.Original(p.Session.Game) ?? p.Session.Game; if (AppState.Library.Contains(g)) { _back.Push(new Library()); Show(new GamePage(g)); } else Show(new Library()); if (why != null) Toast(why, NoticeKind.Warn);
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
        if ((fire & (PadButtons.L | PadButtons.R)) != 0 && _play == null && _overlay.Children.Count == 0) { NextTab((fire & PadButtons.L) != 0 ? -1 : 1); return; }
        var dir = (fire & PadButtons.Up) != 0 ? FocusNavigationDirection.Up : (fire & PadButtons.Down) != 0 ? FocusNavigationDirection.Down : (fire & PadButtons.Left) != 0 ? FocusNavigationDirection.Left : (fire & PadButtons.Right) != 0 ? FocusNavigationDirection.Right : (FocusNavigationDirection?)null;
        if (dir is { } d) { if (Keyboard.FocusedElement is UIElement { IsVisible: true } f && f is not Window) f.MoveFocus(new(d)); else if (_overlay.Children.Count > 0) _overlay.MoveFocus(new(FocusNavigationDirection.First)); else if (Shown is { } p) p.TakeFocus(); }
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
