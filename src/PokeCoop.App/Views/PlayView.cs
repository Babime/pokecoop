using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Pokemon;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Storage;
namespace PokeCoop.App.Views;

/// <summary>L'écran de jeu : image, panneau des joueurs, menu de pause.</summary>
public sealed class PlayView : Grid
{
    public PlaySession Session { get; } readonly GameScreen _screen = new(); readonly TagLayer _tags; readonly ScaleTransform _scale = new(1, 1);
    readonly Border _side = new() { Width = 344, Margin = new(0, 8, 8, 8) }; readonly Grid _menu = new() { Visibility = Visibility.Collapsed }; readonly StackPanel _feed = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(12), IsHitTestVisible = false, MaxWidth = 460 };
    readonly Border _status = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed }; readonly PixelText _statusText = Ui.T("", 24); readonly Border _hud = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(10), Visibility = Visibility.Collapsed, IsHitTestVisible = false }; readonly PixelText _hudText = Ui.T("", 20, Ui.Yellow);
    readonly Border _timer = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(10), Visibility = Visibility.Collapsed, IsHitTestVisible = false }; readonly PixelText _timerText = Ui.T("", 20);
    readonly Border _pace = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(10), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    readonly Border _watch = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(10), Visibility = Visibility.Collapsed }; readonly Image _watchImage = new() { Width = 340, Stretch = Stretch.Uniform }; WriteableBitmap? _watchBitmap;
    readonly Border _ask = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(12), Visibility = Visibility.Collapsed };
    readonly Border _effects = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false }; readonly MoveLayer _moves; (Matchup? M, bool Side, FoeSheet Show, bool English, bool Icons) _shown; int _moveButtons; bool _moveMenuSeen, _nativeDs, _nativeGba, _iconsAsked;
    readonly DispatcherTimer _second = new() { Interval = TimeSpan.FromSeconds(1) }, _dirtyTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly List<ChatLine> _chat = []; readonly StackPanel _chatLines = new(); readonly ScrollViewer _chatScroll; readonly TextBox _say; readonly ContentControl _tabBody = new() { Focusable = false, VerticalContentAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    string _tab; bool _dirty = true, _closed, _keyFast, _padFast; int _partyOf = -1; long _version; int[] _buffer = []; int _fh; double _speed = 1; long _hudUntil;
    readonly Dictionary<Key, int> _keys = []; volatile int _down; /* rafales dans les 16 bits du haut */ readonly RapidFire _rapid = new(); PadButtons _padKept; volatile int _touch = -1;
    int _heldButton;
    volatile int _heldAtDisconnectCount;
    static readonly double[] Speeds = [.5, 1, 1.5, 2, 3, 4, 5];
    public bool WantsPad => _menu.Visibility == Visibility.Visible;
    bool Shared => Session.Coop.Shared != null; bool Leads => Session.Room?.IsHost != false;
    /// <summary>La vitesse est l'affaire du salon, pas de chacun.</summary>
    TeamControl? Common => Session.Coop.Team is { Rule: not SpeedRule.Free } t ? t : null;

    public PlayView(PlaySession s)
    {
        Session = s; _tags = new(_screen, s) { IsHitTestVisible = false }; _moves = new(_screen) { IsHitTestVisible = false }; _moveMenuSeen = s.Support?.Moves != null || MoveMenu.Known(s.Game.GameCode); _moves.Own = s.Support?.Moves; Focusable = true; FocusVisualStyle = null; Background = Brushes.Black; _tab = s.Online ? "coop" : "equipe";
        ColumnDefinitions.Add(new()); ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        RenderOptions.SetBitmapScalingMode(_watchImage, BitmapScalingMode.NearestNeighbor); _watch.Child = Ui.Frame(_watchImage, Ui.Green); _status.Child = Ui.Frame(_statusText, pad: new(24, 12, 24, 12)); _hud.Child = new Border { Background = Ui.Hex("#B00B1226"), Padding = new(10, 4, 10, 4), Child = _hudText }; _timer.Child = new Border { Background = Ui.Hex("#B00B1226"), Padding = new(10, 4, 10, 4), Child = _timerText };
        foreach (var e in new FrameworkElement[] { _side, _menu, _feed, _status, _hud, _timer, _pace, _watch, _ask, _effects }) e.LayoutTransform = _scale;
        _chatScroll = Ui.Scroll(_chatLines); _say = Ui.Field("", null, "Écris un message, puis Entrée.", 300); _say.FontSize = 17; _say.Name("Message"); _say.PreviewKeyDown += (_, e) => { if (e.Key == Key.Return) { Session.Coop.Say(_say.Text); _say.Clear(); Focus(); e.Handled = true; } else if (e.Key is Key.Escape or Key.Tab) { Focus(); e.Handled = true; } };
        foreach (var e in new UIElement[] { _screen, _tags, _moves, _effects, _feed, _watch, _hud, _timer, _pace, _ask, _status }) Children.Add(e); Children.Add(_side.At(0, 1)); Children.Add(_menu.At(0, 0, 1, 2));
        _side.Visibility = s.Online && AppState.Settings.ShowPanel ? Visibility.Visible : Visibility.Collapsed;
        LoadKeys(); s.Host.Input = Input; s.Host.FrameDone += OnFrame; s.Host.Crashed += OnCrash; s.Coop.Chat += OnChat; s.Coop.Notice += OnNotice; s.Coop.Changed += Dirty; s.Coop.ChallengeChanged += Dirty; s.Coop.WatchUpdated += OnWatch;
        if (s.Coop.Duo != null) s.Coop.Duo.Changed += OnDuo; if (s.Coop.Team is { } team) { team.Changed += OnTeam; OnTeam(); }
        if (s.Room != null) { s.Room.Changed += Dirty; s.Room.Closed += OnRoomClosed; s.Room.ConnectionChanged += OnConnectionChanged; } if (s.Coop.Link != null) { s.Coop.Link.Invited += OnCable; s.Coop.Link.Changed += Dirty; } if (s.Coop.Shared != null) s.Coop.Shared.Changed += Dirty;
        CompositionTarget.Rendering += OnRender; _second.Tick += (_, _) => Second(); _second.Start(); _dirtyTimer.Tick += (_, _) => { if (_dirty) { _dirty = false; RefreshSide(); } }; _dirtyTimer.Start();
        LostKeyboardFocus += (_, _) => { _down = 0; SetTemporaryFast(false, _padFast); }; MouseDown += OnMouseDown; MouseMove += OnMouseMove; MouseUp += (_, _) => { _touch = -1; ReleaseMouseCapture(); };
        RefreshSide(); Second();
    }
    public void Rescale(double s) { _scale.ScaleX = _scale.ScaleY = s; _tags.Scale = s; }
    void Dirty() => _dirty = true;
    void OnUi(Action a) => Dispatcher.BeginInvoke(() => { if (!_closed) a(); });

    // ---- Image -----------------------------------------------------------------------------
    TimeSpan _lastRender;
    void OnRender(object? _, EventArgs e)
    {
        if (e is RenderingEventArgs r) { if (r.RenderingTime == _lastRender) return; _lastRender = r.RenderingTime; }
        if (Session.Host.TryCopyFrame(ref _version, ref _buffer, out var w, out var h, out var allowsOverlay))
        {
            _fh = h;
            _tags.FrameAllowsOverlay = allowsOverlay;
            _screen.Show(_buffer, w, h, Session.Game.System == GameSystem.NintendoDS);
            _nativeDs = Session.Game.System == GameSystem.NintendoDS && w == MoveMenu.Width && h == MoveMenu.Height;
            _nativeGba = Session.Game.System == GameSystem.GameBoyAdvance && w == MoveMenu.GbaWidth && h == MoveMenu.GbaHeight;
            var own = Session.Support?.Moves; var fight = own != null || MoveMenu.Searched(Session.Game.GameCode) ? Session.Coop.Snapshot?.Matchup : null; int gba = fight is { Mine: [{ } mine, ..] } ? (1 << mine.Moves.Count) - 1 : 0;
            _moveButtons = fight == null ? 0 : own != null ? own.Read(_buffer, w, h, fight is { Mine: [{ } me, ..] } ? me.Moves.Count : 0) : _nativeDs ? MoveMenu.Read(_buffer, w, h) : _nativeGba && MoveMenu.ReadGba(_buffer, w, h) ? gba : 0; _moveMenuSeen |= _moveButtons != 0;
        }
        ShowMatchup(); _tags.Tick(); if (_hudUntil != 0 && Environment.TickCount64 > _hudUntil) { _hudUntil = 0; _hud.Visibility = Visibility.Collapsed; }
    }
    void ShowMatchup()
    {
        var s = AppState.Settings; var m = Session.Coop.Snapshot?.Matchup; double left = Math.Min(_screen.Top.X, _screen.Bottom.IsEmpty ? double.MaxValue : _screen.Bottom.X);
        bool side = left >= (MatchupPanel.SideWidth + 16) * _scale.ScaleX;
        // Sur les boutons du jeu quand on sait les reconnaître. À plusieurs sur le terrain, rien ne dit lequel choisit : la fiche reste à côté.
        bool buttons = s.ShowMatchup && (_nativeDs || _nativeGba) && _moveMenuSeen && m is { Mine.Count: 1 }; _moves.Show(buttons ? m!.Mine[0].Moves : null, _moveButtons, _nativeGba);
        if (m != null && !_iconsAsked && NeedIcons) { _iconsAsked = true; _ = AskIcons(); }
        var now = (m, side, new FoeSheet(s.ShowMatchup && !buttons, s.FoeTypes, s.FoeWeaknesses, s.FoeStats, s.FoeEvolutions), s.EnglishNames, _readIcon != null);
        if (!ReferenceEquals(m, _shown.M) || now != _shown)
        {
            _shown = now; _effects.Child = m == null ? null : MatchupPanel.Build(m, side, now.Item3, dex => Portrait(dex, 64)) is { } panel ? new Viewbox { Child = panel, StretchDirection = StretchDirection.DownOnly } : null;
            _effects.HorizontalAlignment = side ? HorizontalAlignment.Left : HorizontalAlignment.Center; _effects.VerticalAlignment = side ? VerticalAlignment.Center : VerticalAlignment.Top;
        }
        var at = new Thickness(side ? left - (MatchupPanel.SideWidth + 12) * _scale.ScaleX : 0, 0, 0, 0); if (_effects.Margin != at) _effects.Margin = at;
        // Une question posée au salon prend la place du bandeau.
        _effects.Visibility = _effects.Child == null || !side && _ask.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }
    async Task AskIcons()
    {
        try { UseIcons(await Session.Host.Do(ReadIcons)); }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException) { }
    }
    void Hud(string t, int ms = 1400) { _hudText.Text = t; _hud.Visibility = Visibility.Visible; _hudUntil = Environment.TickCount64 + ms; }
    /// <summary>En accéléré : la vitesse demandée, celle que ce PC tient vraiment et, si le salon attend quelqu'un, qui.</summary>
    void ShowPace()
    {
        var limit = Session.Coop.Team?.Limit ?? default; var slowest = limit.Player == Session.Room?.Me ? "" : Session.Coop.Peers.FirstOrDefault(p => p.Member.Id == limit.Player)?.Member.Name;
        var text = PaceText(Session.Host.Reading, slowest); _pace.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible; if (text == null || Equals(_pace.Tag, text)) return;
        _pace.Tag = text; _pace.Child = new Border { Background = Ui.Hex("#B00B1226"), Padding = new(10, 4, 10, 4), Child = Ui.T(text, 20, Session.Host.Reading.Late ? Ui.Yellow : null) };
    }
    /// <param name="slowest">Le joueur qui donne le rythme ; vide : celui qui regarde l'écran.</param>
    /// <returns>Null à vitesse normale.</returns>
    internal static string? PaceText(SpeedReading r, string? slowest)
    {
        if (!r.Fast) return null; var text = r.Aimed <= 0 ? "Sans limite" : $"×{r.Aimed:0.##}";
        if (r.Late || r.Aimed <= 0 && r.Real > 0) text += $" · réel ×{r.Real:0.0}";
        return r.Aimed != r.Wanted ? text + (slowest == "" ? " · à ton rythme" : $" · au rythme de {slowest ?? "chacun"}") : text;
    }
    void Second()
    {
        Session.Tick(); _timer.Visibility = AppState.Settings.ShowTimer && _watch.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed; if (AppState.Settings.ShowTimer) { var pt = Session.PlayTime; _timerText.Text = $"{(int)pt.TotalHours}:{pt.Minutes:00}:{pt.Seconds:00}"; }
        ShowPace();
        var st = Session.Coop.Shared?.Status ?? (Session.Room is { Connected: false } ? "Connexion perdue, nouvelle tentative…" : null);
        _status.Visibility = st == null ? Visibility.Collapsed : Visibility.Visible; if (st != null) _statusText.Text = st;
        foreach (var f in _feed.Children.OfType<FrameworkElement>().Where(f => f.Tag is long t && t < Environment.TickCount64).ToList()) _feed.Children.Remove(f);
        if (AppState.Settings.PauseInBackground && !Session.Online && !WantsPad) Session.Host.Paused = MainWindow.Current.WindowState == WindowState.Minimized || !MainWindow.Current.IsActive;
        if (DateTime.Now.Second % 3 == 0 && _side.Visibility == Visibility.Visible) Dirty();
    }

    // ---- Commandes -----------------------------------------------------------------------------
    void LoadKeys()
    {
        _keys.Clear(); foreach (var (b, _) in SettingsPage.Pads) if (Enum.TryParse<Key>(AppState.Settings.KeyFor(b), out var k)) _keys[k] = (int)b;
        foreach (var (b, key) in AppState.Settings.RapidKeys) if (Enum.TryParse<Key>(key, out var k)) _keys[k] = (int)b << 16;
        // L2 et R2 choisis comme commandes du jeu ne déclenchent plus le panneau ni l'accéléré.
        _padKept = 0; foreach (var (b, _) in SettingsPage.Pads) _padKept |= AppState.Settings.PadFor(b); foreach (var p in AppState.Settings.RapidPad.Values) _padKept |= p; _padKept &= PadButtons.L2 | PadButtons.R2;
    }
    InputState Input()
    {
        if (_inputOn == 0) return default;
        int t = _touch;
        int down = _down;
        var b = (PadButtons)(down & 0xFFFF); var rapid = (PadButtons)(down >> 16 & 0xFFFF);
        if (MainWindow.Accepts)
        {
            var raw = Gamepad.Raw(); var turbo = AppState.Settings.RapidPad;
            rapid |= RapidFire.Pressed(raw, turbo, out var used); b |= Gamepad.Remap(raw & ~used, AppState.Settings.Pad);
            if (!MainWindow.TypingInGame && _heldAtDisconnectCount == Gamepad.DisconnectCount && Session.Room is not { Connected: false })
                b |= (PadButtons)Volatile.Read(ref _heldButton);
        }
        b = (b | _rapid.Next(rapid)) & GameButtons;
        return t < 0 ? new(b) : new(b, true, (byte)t, (byte)(t >> 8));
    }
    void OnFrame(LibretroCore _, int[] __) => _rapid.Tick();
    volatile int _inputOn = 1;
    /// <summary>L2, R2, L3 et R3 servent à PokeCoop : certains moteurs y mettent des actions gênantes (fermer la DS, par exemple).</summary>
    const PadButtons GameButtons = (PadButtons)0x0FFF;
    PadButtons _hot;
    /// <summary>Raccourcis manette pendant le jeu : L3 ou R3 menu, R2 accéléré, L2 panneau.</summary>
    public void PadHotkeys(PadButtons raw, bool active)
    {
        if (_heldAtDisconnectCount != Gamepad.DisconnectCount) ReleaseHeldButton();
        raw &= ~_padKept;
        var fresh = raw & ~_hot;
        _hot = raw;
        if (!active) { SetTemporaryFast(false, false); return; }
        if ((raw & PadButtons.R2) == 0) SetTemporaryFast(_keyFast, false);
        if ((fresh & (PadButtons.L3 | PadButtons.R3)) != 0) { ToggleMenu(); return; }
        if ((fresh & PadButtons.L2) != 0 && !Reply(false)) TogglePanel();
        if (Asked) { if ((fresh & PadButtons.R2) != 0) Reply(true); return; }
        if ((fresh & PadButtons.R2) == 0) return;
        if (Common != null) StartFast(); else SetTemporaryFast(_keyFast, true);
    }

    public void DeactivateInput()
    {
        _down = 0;
        _touch = -1;
        SetTemporaryFast(false, false);
        ReleaseHeldButton();
    }

    async Task PickHeldButton()
    {
        var choices = SettingsPage.Pads.Where(p => p.B switch
        {
            PadButtons.X or PadButtons.Y => Session.Game.System == GameSystem.NintendoDS,
            PadButtons.L or PadButtons.R => Session.Game.System is GameSystem.GameBoyAdvance or GameSystem.NintendoDS,
            _ => true
        }).ToArray();
        var held = (PadButtons)Volatile.Read(ref _heldButton);
        int current = Array.FindIndex(choices, p => p.B == held) + 1;
        int choice = await MainWindow.Current.Pick("Commande maintenue", ["Relâcher (F3)", .. choices.Select(p => p.Name)], current,
            "Choisis un bouton à garder enfoncé en jeu. Le maintien est suspendu dans les menus.");
        if (choice == 0) ReleaseHeldButton();
        if (choice <= 0 || _closed || !MainWindow.Current.IsActive || Session.Room is { Connected: false }) return;
        var (button, name) = choices[choice - 1];
        _heldAtDisconnectCount = Gamepad.DisconnectCount;
        Volatile.Write(ref _heldButton, (int)button);
        Hud($"{name} maintenu · F3 pour relâcher", 2400);
    }

    void ReleaseHeldButton()
    {
        if (Interlocked.Exchange(ref _heldButton, 0) != 0) Hud("Commande relâchée");
    }

    void OnConnectionChanged(bool connected)
    {
        if (connected) return;
        if (Interlocked.Exchange(ref _heldButton, 0) != 0) OnUi(() => Hud("Commande relâchée"));
        OnUi(() => SetTemporaryFast(false, false));
    }
    void TogglePanel() { _side.Visibility = _side.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; AppState.Settings.ShowPanel = _side.Visibility == Visibility.Visible; AppState.SaveSettings(); RefreshSide(); }
    void OnMouseDown(object s, MouseButtonEventArgs e) { if (e.OriginalSource != this && e.OriginalSource != _screen) return; Focus(); if (e.ChangedButton == MouseButton.Left && _screen.Touch(e.GetPosition(_screen), false) is { } p) { _touch = p.X | p.Y << 8; CaptureMouse(); } }
    void OnMouseMove(object s, MouseEventArgs e) { if (_touch >= 0 && _screen.Touch(e.GetPosition(_screen), true) is { } p) _touch = p.X | p.Y << 8; }
    protected override void OnPreviewKeyUp(KeyEventArgs e) { var k = e.Key == Key.System ? e.SystemKey : e.Key; if (_keys.TryGetValue(k, out var b)) _down &= ~b; if (k == Key.Space) SetTemporaryFast(false, _padFast); base.OnPreviewKeyUp(e); }
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e); if (Keyboard.FocusedElement is TextBox) return; var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k == Key.Escape) { ToggleMenu(); e.Handled = true; return; }
        if (WantsPad) return;
        if (_keys.TryGetValue(k, out var b)) { _down |= b; e.Handled = true; return; }
        e.Handled = true; if (e.IsRepeat && k is not (Key.OemComma or Key.OemPeriod)) return;
        switch (k)
        {
            case >= Key.D1 and <= Key.D9: Session.Coop.Emote(k - Key.D1); break; case Key.D0: Session.Coop.Emote(9); break;
            case Key.OemComma: Step(-1); break; case Key.OemPeriod: Step(1); break;
            case Key.F2: _ = PickHeldButton(); break; case Key.F3: ReleaseHeldButton(); break;
            case Key.F4: Rally(); break;
            case Key.F6: Reply(true); break; case Key.F7: Reply(false); break;
            case Key.F9: StartFast(); break;
            case Key.F10: StopFast(); break;
            case Key.Space when Common != null: StartFast(); break;
            case Key.Space: SetTemporaryFast(true, _padFast); break;
            case Key.T: if (Session.Online) { _side.Visibility = Visibility.Visible; _tab = "coop"; RefreshSide(); Dispatcher.BeginInvoke(() => _say.Focus(), DispatcherPriority.Loaded); } break;
            case Key.Tab: TogglePanel(); break;
            case Key.M: Session.Host.Muted = !Session.Host.Muted; Hud(Session.Host.Muted ? "Son coupé" : "Son rétabli"); break;
            case Key.F5: _ = Slot(0, true); break; case Key.F8: _ = Slot(0, false); break; case Key.F12: Shot(); break; default: e.Handled = false; break;
        }
    }
    void StartFast()
    {
        if (Common is { } c) { AskSpeed(c, c.Top); return; }
        double target = Math.Max(AppState.Settings.FastSpeed, _speed);
        if (target != _speed) SetSpeed(target, true);
    }

    void StopFast()
    {
        if (Common is { } c) { AskSpeed(c, 1); return; }
        bool changed = _keyFast || _padFast || _speed != 1;
        _keyFast = _padFast = false;
        if (changed) SetSpeed(1, true);
    }

    void SetTemporaryFast(bool key, bool pad)
    {
        bool wasFast = _keyFast || _padFast;
        _keyFast = key;
        _padFast = pad;
        bool fast = key || pad;
        if (fast != wasFast && Common == null) SetSpeed(_speed, false);
    }

    void AskSpeed(TeamControl c, double v)
    {
        if (c.Rule == SpeedRule.Off) { if (v > 1) Hud("L'accéléré est coupé dans ce salon"); return; }
        c.AskSpeed(v);
    }
    void Rally() { if (Session.Coop.Team is not { Current: null } t) return; t.AskRally(Session.Coop.Snapshot?.Position?.ZoneName ?? ""); }
    /// <summary>Retour au dernier Centre Pokémon. La réponse du jeu (parti, occupé, en combat) arrive par les messages habituels.</summary>
    async Task Unstuck()
    {
        if (Session.Coop.Snapshot?.Battle is { Result: BattleResult.None }) { await MainWindow.Current.Ask("Unstuck", "Impossible pendant un combat. Termine-le d'abord.", "Fermer"); return; }
        if (await MainWindow.Current.Ask("Revenir au dernier Centre Pokémon ?", "Tu seras ramené au dernier Centre Pokémon, sans soin et sans perdre d'argent. Une copie de secours de ta sauvegarde est faite avant.", "Rester ici", "Revenir") != 1 || _closed) return;
        if (_menu.Visibility == Visibility.Visible) ToggleMenu(); Session.Coop.Travel.Unstuck();
    }
    bool Asked => Session.Coop.Team is { Asked: true } || Session.Coop.Duo is { Question.Kind: not PartnerQuestion.None };
    /// <summary>Répond à la question affichée : celle du salon d'abord, puis celle du partenaire.</summary>
    bool Reply(bool yes)
    {
        var t = Session.Coop.Team; if (t?.Current != null) { bool asked = t.Asked; t.Answer(yes); return asked; }
        if (Session.Coop.Duo is not { Question.Kind: not PartnerQuestion.None } d) return false; d.Answer(yes); return true;
    }
    void OnDuo() { Dirty(); OnTeam(); }
    (PartnerQuestion, int)? _duoShown;
    /// <summary>Un nom, une icône, oui, non.</summary>
    void ShowDuo()
    {
        var d = Session.Coop.Duo; if (d?.Question is not { Kind: not PartnerQuestion.None } q || Session.Coop.Peers.FirstOrDefault(p => p.Member.Id == q.From) is not { } from) { _duoShown = null; _ask.Tag = null; _ask.Visibility = Visibility.Collapsed; _ask.Child = null; return; }
        if (_duoShown == q && _ask.Child != null) return; Button Say(string text, bool yes, string style) { var x = Ui.Btn(text, () => { Reply(yes); }, null, style, size: 18); x.Focusable = false; x.Margin = new(4, 0, 4, 0); return x; }
        _ask.Child = Ui.Frame(Ui.H(12, Ui.Avatar(from.Presence?.Look ?? 0, 1.6), Ui.T(from.Member.Name, 21), Ui.Icon(q.Kind == PartnerQuestion.Battle ? "defi" : "duo", 2.2), Say("Oui (F6)", true, "Main"), Say("Non (F7)", false, "Card")), Ui.Yellow, pad: new(14, 7, 10, 7));
        _ask.Tag = null; _ask.Visibility = Visibility.Visible; _duoShown = q; Sounds.Alert();
    }
    async Task DuoMenu()
    {
        var d = Session.Coop.Duo!; await MainWindow.Current.Sheet("Partenaire", end =>
        {
            var o = Ui.V(6, Ui.Choice("Distance", [(PartnerReach.Screen, "Écran"), (PartnerReach.Zone, "Zone"), (PartnerReach.Anywhere, "Partout")], () => d.Rules.Reach, v => d.SetRules(d.Rules with { Reach = v })),
                Ui.Choice("Dresseurs", [(true, "Oui"), (false, "Non")], () => d.Rules.Trainers, v => d.SetRules(d.Rules with { Trainers = v })),
                Ui.Choice("Champions", [(true, "Oui"), (false, "Non")], () => d.Rules.Leaders, v => d.SetRules(d.Rules with { Leaders = v })),
                Ui.Choice("Rejoindre", [(false, "Auto"), (true, "Demander")], () => d.Rules.Ask, v => d.SetRules(d.Rules with { Ask = v })),
                Ui.Btn("Séparer", () => { d.Split(); end(); }).Name("Séparer").M(0, 10));
            return o;
        }, 420); if (WantsPad) FillMenu();
    }
    double _shownSpeed = 1;
    bool _usesCommonSpeed;
    void OnTeam() => OnUi(() =>
    {
        var t = Session.Coop.Team!;
        bool common = Common != null;
        if (common != _usesCommonSpeed)
        {
            _usesCommonSpeed = common;
            _keyFast = _padFast = false;
            _speed = 1;
            _shownSpeed = 1;
            if (!common && (!Shared || Leads)) SetSpeed(1, true);
        }
        if (common && t.Speed != _shownSpeed) { _shownSpeed = t.Speed; Hud($"Vitesse ×{t.Speed:0.#}"); }
        var old = _ask.Tag as int?; if (t.Current is not { } b) { ShowDuo(); return; } _duoShown = null;
        int me = Session.Room!.Me; string Name(int id) => id == me ? "Moi" : Session.Room.Members.FirstOrDefault(m => m.Id == id)?.Name ?? "?"; bool rally = b.Kind == BallotKind.Rally, mine = b.From == me;
        var who = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var v in b.Voters) { bool yes = b.Yes.Contains(v), no = b.No.Contains(v); who.Children.Add(Ui.T($"{(yes ? "✓" : no ? "…" : "?")} {Name(v)}", 17, yes ? Ui.Good : no ? Ui.Yellow : Ui.Muted).M(8, 0, 8)); }
        Button Say(string text, Action a, string style) { var x = Ui.Btn(text, a, null, style, size: 18); x.Focusable = false; x.Margin = new(4, 0, 4, 0); return x; }
        var acts = Ui.H(0); acts.HorizontalAlignment = HorizontalAlignment.Center;
        if (b.Voters.Contains(me) && !b.Yes.Contains(me)) acts.Children.Add(Say(rally ? "Je suis prêt (F6)" : "Oui (F6)", () => t.Answer(true), "Main"));
        if (t.Asked) acts.Children.Add(Say(rally ? "Pas encore (F7)" : "Non (F7)", () => t.Answer(false), "Card")); if (mine) acts.Children.Add(Say("Annuler", t.Cancel, "Card"));
        var title = rally ? $"{(mine ? "Tu proposes" : Name(b.From) + " propose")} de se retrouver{(b.Place != "" ? " : " + Names.Place(b.Place) : "")}" : $"{(mine ? "Tu proposes" : Name(b.From) + " propose")} la vitesse ×{b.Speed:0.#}";
        _ask.Child = Ui.Frame(Ui.V(7, Ui.T(title, 21, align: TextAlignment.Center), Ui.T(rally ? Session.Coop.Travel.Supported ? mine ? "Quand tout le monde est prêt, les autres arrivent sur ta case." : $"Quand tout le monde est prêt, tu arrives à côté de {Name(b.From)}, où que ce soit." : "On part quand tout le monde est prêt." : "Il faut l'accord de tout le monde.", 16, Ui.Muted, align: TextAlignment.Center), who, acts), t.Asked ? Ui.Yellow : Ui.Blue, pad: new(16, 8, 16, 10));
        _ask.Tag = b.Id; _ask.Visibility = Visibility.Visible; if (old != b.Id && t.Asked) Sounds.Alert();
    });
    void Step(int d)
    {
        if (Common is { } c) { double[] l = [.. Speeds.Where(v => v <= c.Top)]; int k = Array.FindIndex(l, v => Math.Abs(v - c.Speed) < .01); AskSpeed(c, l[Math.Clamp((k < 0 ? 1 : k) + d, 0, l.Length - 1)]); return; }
        int i = Array.FindIndex(Speeds, v => Math.Abs(v - _speed) < .01); SetSpeed(Speeds[Math.Clamp((i < 0 ? 1 : i) + d, 0, Speeds.Length - 1)], true);
    }
    void SetSpeed(double v, bool keep)
    {
        if (Shared && !Leads) { Hud("L'hôte règle la vitesse"); return; }
        if (keep) _speed = v;
        if (_keyFast || _padFast) v = Math.Max(AppState.Settings.FastSpeed, v);
        if (Shared) Session.Coop.Shared!.RequestedSpeed = v; else Session.Host.Speed = v;
        Hud($"Vitesse ×{v:0.#}");
    }
    async Task Slot(int slot, bool save)
    {
        if (Session.Host.Held) return;
        if (!save && Shared) { Hud("Indisponible en partie partagée"); return; }
        var ok = save ? await Session.Host.SaveSlot(slot) : await Session.Host.LoadSlot(slot); Hud(save ? ok ? "État enregistré" : "Ce moteur ne sait pas enregistrer l'état" : ok ? "État rechargé" : "Aucun état enregistré");
    }
    void Shot()
    {
        if (_screen.NativeWidth == 0) return; Directory.CreateDirectory(AppState.ShotsDir); int w = _screen.NativeWidth, h = _fh; var f = Path.Combine(AppState.ShotsDir, $"{PlaySession.Safe(Session.Game.Title)} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
        AtomicFile.Write(f, Png.Encode(_buffer, w, h)); Hud("Capture enregistrée", 2200);
    }

    // ---- Événements du salon -----------------------------------------------------------------------
    void OnCrash(string m) => Dispatcher.BeginInvoke(async () => { if (!_closed) await MainWindow.Current.StopPlay("Le moteur s'est arrêté : " + m); });
    void OnRoomClosed(string m) => Dispatcher.BeginInvoke(async () =>
    {
        if (_closed) return; var solo = !Shared; int c = await MainWindow.Current.Ask("Salon fermé", m + (solo ? "\n\nTa partie est enregistrée. Tu peux la continuer seul." : "\n\nLa partie est enregistrée."), solo ? ["Continuer seul", "Menu principal"] : ["Menu principal"]);
        var g = Session.Game; var run = Session.Run; await MainWindow.Current.StopPlay(); if (solo && c == 0) try { await Library.Play(g, run: run); } catch (Exception e) { MainWindow.Current.Toast(e.Message, NoticeKind.Bad); }
    });
    void OnChat(ChatLine l) => OnUi(() =>
    {
        _chat.Add(l); if (_chatLines.Children.Count > 150) _chatLines.Children.RemoveAt(0); _chatLines.Children.Add(Ui.T(l.System ? l.Text : $"{l.Name} : {l.Text}", 17, l.System ? Ui.Muted : l.From == Session.Room?.Me ? Ui.Hex("#9CCBFF") : null, true).M(2, 3)); _chatScroll.ScrollToEnd();
        if (_side.Visibility != Visibility.Visible || _tab != "coop") Feed(l.System ? l.Text : $"{l.Name} : {l.Text}", Ui.Blue);
    });
    void OnNotice(ChallengeNotice n) => OnUi(() => { Feed(n.Text, n.Level switch { NoticeLevel.Good => Ui.Green, NoticeLevel.Danger => Ui.Hex("#E8364A"), NoticeLevel.Warning => Ui.Hex("#D79A21"), _ => Ui.Blue }); if (n.Level >= NoticeLevel.Good) Sounds.Alert(); Dirty(); });
    void Feed(string t, Brush c) { var b = Ui.Frame(Ui.T(t, 18, wrap: true, maxLines: 4), c, pad: new(12, 5, 12, 5)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new(0, 5, 0, 0); b.Tag = Environment.TickCount64 + 7000; while (_feed.Children.Count > 4) _feed.Children.RemoveAt(0); _feed.Children.Add(b); }
    void OnCable(int from) => Dispatcher.BeginInvoke(async () =>
    {
        if (_closed) return; var n = Session.Coop.Peers.FirstOrDefault(p => p.Member.Id == from)?.Member.Name ?? "Un joueur"; Sounds.Alert();
        if (await MainWindow.Current.Ask("Câble link", $"{n} veut brancher le câble avec toi. Ensuite, utilisez les écrans du jeu : Centre Pokémon, étage, salle d'échange ou de combat.", "Brancher", "Pas maintenant") == 0) Session.Coop.Link?.Accept(from); else Session.Coop.Link?.Decline(from);
    });
    void OnWatch()
    {
        var c = Session.Coop; if (c.Watching < 0) { OnUi(() => _watch.Visibility = Visibility.Collapsed); return; }
        var f = c.WatchFrame; if (f.Width == 0) return; int w = f.Width, h = f.Height; var px = f.Pixels.AsSpan(0, w * h).ToArray();
        OnUi(() => { if (Session.Coop.Watching < 0) return; if (_watchBitmap == null || _watchBitmap.PixelWidth != w || _watchBitmap.PixelHeight != h) { _watchBitmap = new(w, h, 96, 96, PixelFormats.Bgr32, null); _watchImage.Source = _watchBitmap; } _watchBitmap.WritePixels(new(0, 0, w, h), px, w * 4, 0); _watch.Visibility = Visibility.Visible; });
    }

    // ---- Panneau de droite ------------------------------------------------------------------------
    async void RefreshSide()
    {
        if (_side.Visibility != Visibility.Visible || _closed) return;
        try
        {
            var tab = _tab; FrameworkElement body = tab switch { "equipe" => PartyTab(), "defi" => await BoardTab(), _ => PlayersTab() }; if (_closed || _tab != tab) return;   // l'onglet a changé pendant la lecture du tableau
            var tabs = new UniformGrid { Rows = 1 }; foreach (var (k, i, n) in new[] { ("coop", "coop", "Joueurs"), ("equipe", "coeur", "Équipe"), ("defi", "defi", "Défi") }) { if (k == "coop" && !Session.Online || k == "defi" && Session.Coop.Challenge == null) continue; var b = Ui.Btn(Ui.Icon(i, 2), () => { _tab = k; _partyOf = -1; RefreshSide(); Focus(); }).Name(n); b.Focusable = false; b.ToolTip = n; b.Margin = new(3); b.Padding = new(4); b.HorizontalContentAlignment = HorizontalAlignment.Center; if (k == _tab) b.Tag = "on"; tabs.Children.Add(b); }
            if (_say.IsKeyboardFocused && _tab == "coop" && _playersHost != null) return;   // le contenu a déjà été mis à jour sur place
            var offset = _shownTab == _tab + _partyOf && _tabBody.Content is ScrollViewer was ? was.VerticalOffset : 0; _shownTab = _tab + _partyOf; _tabBody.Content = null; _tabBody.Content = body; if (offset > 0 && body is ScrollViewer sv) sv.ScrollToVerticalOffset(offset); _side.Child = Ui.Frame(Ui.G("Auto,*", "", tabs.At(0), Detach(_tabBody).At(1)), pad: new(6));
        }
        catch (TaskCanceledException) { }
    }
    string _shownTab = "";
    static T Detach<T>(T e) where T : FrameworkElement { if (e.Parent is Panel p) p.Children.Remove(e); else if (e.Parent is ContentControl c) c.Content = null; else if (e.Parent is Decorator d) d.Child = null; return e; }

    StackPanel? _playersHost;
    FrameworkElement PlayersTab()
    {
        var list = _playersHost ?? new StackPanel(); list.Children.Clear(); var room = Session.Room!; var c = Session.Coop; var sh = c.Shared;
        static string At(string place, double speed) => speed <= 0 ? place : place == "" ? $"×{speed:0.0}" : $"×{speed:0.0} · {place}";
        list.Children.Add(PlayerCard(room.Me, AppState.Settings.PlayerName + " (moi)", AppState.Settings.Look, At(Names.Place(c.Snapshot?.Position?.ZoneName), Session.Host.Reading.Fast ? Session.Host.Reading.Real : 0), null));
        foreach (var p in c.Peers) list.Children.Add(PlayerCard(p.Member.Id, p.Member.Name, p.Presence?.Look ?? 0, p.Presence is not { } pr ? "Se prépare…" : c.Shared != null ? "Joue avec toi" : At(pr.InBattle ? "En combat" : pr.Pos?.ZoneName is { Length: > 0 } z ? Names.Place(z) : pr.Game, pr.Speed), p));
        if (Session.CableNote is { } n) list.Children.Add(Ui.H(8, Ui.Icon("cable", 1.6), Ui.T(n, 16, Ui.Muted)).M(6, 6, 0, 2));
        if (sh != null) list.Children.Add(Ui.T($"Partie partagée · {(sh.Hand < 0 ? "tout le monde joue" : (room.Members.FirstOrDefault(m => m.Id == sh.Hand)?.Name ?? "?") + " a la manette")} · délai {sh.Delay * 16.7:0} ms", 15, Ui.Muted, true).M(6, 6, 0, 2));
        if (_playersHost != null && _tab == "coop" && _tabBody.Content is Grid old && old.Children.Contains(list)) return old;
        _playersHost = list; return Ui.G("Auto,*,Auto", "", Detach(list).At(0), new Border { Background = Ui.NavyDark, Margin = new(3, 6, 3, 6), Padding = new(6, 2, 2, 4), Child = Detach(_chatScroll) }.At(1), Detach(_say).M(3, 0, 3, 3).At(2));
    }
    FrameworkElement PlayerCard(int id, string name, int look, string place, Peer? p)
    {
        var c = Session.Coop; var room = Session.Room!; bool host = id == room.Host; var acts = Ui.H(0);
        void Act(string icon, string tip, Action a, bool on = false) { var b = Ui.Btn(Ui.Icon(icon, 1.6), () => { a(); Dirty(); Focus(); }).Name(tip); b.ToolTip = tip; b.Focusable = false; b.Margin = new(1); b.Padding = new(3); if (on) b.Tag = "on"; acts.Children.Add(b); }
        if (p != null)
        {
            if (c.Duo is { } d && (d.Partner == id || d.Partner < 0 && d.Suits(id))) { bool on = d.Partner == id || d.Invited == id; Act("duo", "Partenaire", () => { if (on) d.Split(); else d.Invite(id); }, on); }
            if (p.Presence?.CanWatch == true) Act("oeil", "Regarder son écran", () => c.Watch(c.Watching == id ? -1 : id), c.Watching == id);
            if (c.Shared == null && p.Presence?.CanTrack == true) Act("etoile", "Suivre avec la flèche", () => _tags.Tracked = _tags.Tracked == id ? -1 : id, _tags.Tracked == id);
            if (p.Party.Count > 0) Act("coeur", "Voir son équipe", () => { _tab = "equipe"; _partyOf = id; });
            if (c.Link is { Supported: true } l && p.Presence?.HasLink == true) { bool on = l.Active && l.Group.Contains(id); Act("cable", on ? "Débrancher le câble" : "Brancher le câble", () => { if (on) l.Disconnect(); else { l.Invite(id); Hud("Demande envoyée"); } }, on); }
        }
        if (c.Shared is { } s && Leads) Act("manette", s.RequestedHand == id ? "Rendre la manette à tous" : "Donner la manette à lui seul", () => s.RequestedHand = s.RequestedHand == id ? -1 : id, s.RequestedHand == id);
        if (p != null && room.IsHost) Act("quitter", "Retirer du salon", async () => { if (await MainWindow.Current.Ask("Retirer ce joueur ?", $"{name} devra revenir avec le code.", "Retirer", "Annuler") == 0) room.Kick(id); });
        var emote = p is { Emote: >= 0 } && p.EmoteUntil > Environment.TickCount64 ? CoopSession.Emotes[p.Emote] + " " : "";
        return new Border { Background = Ui.NavyDark, BorderBrush = Ui.BlueDeep, BorderThickness = new(2), Margin = new(3, 2, 3, 2), Padding = new(7, 3, 4, 3), Child = Ui.G("", "Auto,*,Auto", Ui.Avatar(look, 1.6).At(0, 0), Ui.V(0, Ui.H(6, Ui.T(emote + name + (host ? " ♛" : ""), 18), p != null && c.Duo?.Partner == id ? Ui.Icon("duo", 1.2) : null), Ui.T(place, 14, Ui.Muted)).M(8, 0, 4).At(0, 1), acts.At(0, 2)) };
    }
    FrameworkElement PartyTab()
    {
        var o = new StackPanel(); var p = _partyOf >= 0 ? Session.Coop.Peers.FirstOrDefault(x => x.Member.Id == _partyOf) : null; var s = Session.Coop.Snapshot; var l = p?.Party ?? s?.Party ?? [];
        o.Children.Add(Ui.T(p != null ? "Équipe de " + p.Member.Name : "Mon équipe", 21).M(4, 4, 0, 6)); foreach (var m in l) o.Children.Add(GamePage.MonLine(m));
        if (l.Count == 0) o.Children.Add(Ui.T(s == null || s.Support == TrackerSupport.None ? "Ce jeu n'est pas reconnu : l'équipe ne peut pas être lue. Tout le reste fonctionne." : "Charge ta partie pour voir ton équipe.", 18, Ui.Muted, true).M(4));
        if (p == null && s is { SaveLoaded: true }) o.Children.Add(Ui.T($"{s.TrainerName} · {s.Badges} badge{(s.Badges > 1 ? "s" : "")} · {s.Money} ₽", 17, Ui.Muted).M(4, 8)); return Ui.Scroll(o);
    }
    async Task<FrameworkElement> BoardTab()
    {
        var e = Session.Coop.Challenge!; var o = new StackPanel(); var me = AppState.Settings.PlayerId; var here = Session.Coop.Peers.Select(p => p.Member.PlayerId).ToArray();
        bool needIcons = NeedIcons;
        var (rules, all, names, state, icons) = await Session.Host.Do(core =>
        {
            var l = e.Entries.ToArray(); var ids = l.Select(a => a.PlayerId).Concat(here).Append(me).Distinct().ToArray();
            return (e.Rules, l.Where(a => a.SlotKey != EncounterEntry.Run).ToArray(), ids.ToDictionary(i => i, e.NameOf), ids.OrderBy(i => i != me).Select(i => (Id: i, S: e.Status(i))).ToArray(),
                needIcons ? ReadIcons(core) : null);
        });
        UseIcons(icons);
        string Who(string id) => id == me ? "Moi" : Session.Coop.Peers.FirstOrDefault(p => p.Member.PlayerId == id)?.Member.Name ?? names.GetValueOrDefault(id) ?? "Absent"; int Count(EncounterOutcome x) => all.Count(a => a.PlayerId == me && a.Outcome == x); bool soul = rules.Mode == ChallengeMode.SoulLink;
        o.Children.Add(Ui.T(ChallengeEditor.Describe(rules), 22).M(4, 4)); o.Children.Add(Ui.T($"Vivants {Count(EncounterOutcome.Caught) + (soul ? 0 : Count(EncounterOutcome.Boxed))} · Tombés {Count(EncounterOutcome.Dead)}{(soul && Count(EncounterOutcome.Boxed) is > 0 and var stuck ? $" · Bloqués {stuck}" : "")}{(state.Length > 1 ? "" : $" · Ratés {state[0].S.Misses}")}", 17, Ui.Yellow).M(4, 0, 0, 6));
        var mineState = state[0].S; if (mineState.LevelCap > 0) o.Children.Add(Ui.T($"Limite actuelle : niveau {mineState.LevelCap}", 17).M(4, 0, 0, 4));
        if (Session.LevelCapNotice is { } notice) o.Children.Add(Ui.T(notice, 17, Ui.Muted, true));
        if (rules.Lives > 0 && rules.LivesFor == LivesScope.WholeTeam) o.Children.Add(Ui.T($"Vies de l'équipe : {mineState.LivesLeft} sur {rules.Lives}", 18, mineState.LivesLeft == 0 ? Ui.Red : Ui.Good).M(4, 0, 0, 4));
        if (state.Length > 1 || rules.Lives > 0 && rules.LivesFor == LivesScope.EachPlayer || mineState.Out) foreach (var (id, s) in state)
            o.Children.Add(Ui.G("", "*,Auto", Ui.T(Who(id), 17).At(0, 0), Ui.T(s.Out ? "Éliminé" : rules.Lives > 0 && rules.LivesFor == LivesScope.EachPlayer ? $"{s.LivesLeft} vie{(s.LivesLeft > 1 ? "s" : "")} · {Tally(s)}" : Tally(s), 17, s.Out ? Ui.Red : s.LivesLeft == 1 ? Ui.Yellow : Ui.Muted).At(0, 1)).M(6, 1, 8, 1));
        if (mineState.Over) o.Children.Add(Ui.T("Le défi est terminé.", 19, Ui.Red).M(4, 4, 0, 4)); if (rules.NoBattleItems) o.Children.Add(Ui.T("Rappel : pas d'objet en combat.", 15, Ui.Muted).M(4, 2, 0, 4));
        // Chaque joueur garde sa colonne, avec ou sans Pokémon sur cette ligne.
        var players = Session.InOrder(all.Select(a => a.PlayerId).Concat(state.Select(x => x.Id)));
        bool Linked(string key) => soul && !key.StartsWith(EncounterEntry.Extra) && (key != "starter" || rules.StartersLinked);
        var groups = all.GroupBy(a => a.SlotKey).OrderByDescending(g => g.Max(a => a.UpdatedUtcMs)).ToArray(); int broken = groups.Count(g => Broken(Linked(g.Key), g)); bool hide = AppState.Settings.HideBrokenLinks;
        if (broken > 0)
        {
            var b = Ui.Btn(Ui.T(hide ? $"Montrer les liens non actifs ({broken})" : $"Cacher les liens non actifs ({broken})", 16), () => { AppState.Settings.HideBrokenLinks = !hide; AppState.SaveSettings(); RefreshSide(); Focus(); }).Name(hide ? "Montrer les liens non actifs" : "Cacher les liens non actifs");
            b.ToolTip = "Tombés, ratés et bloqués."; b.Focusable = false; b.Padding = new(8, 1, 8, 2); b.Margin = new(2, 4, 2, 4); o.Children.Add(b);
        }
        foreach (var g in groups)
        {
            bool linked = Linked(g.Key); if (hide && Broken(linked, g)) continue; var slot = g.ToDictionary(a => a.PlayerId);
            var rows = new StackPanel(); // Seul celui par qui le lien s'est brisé est nommé.
            var origin = linked ? g.Where(a => a.Cause == null && a.Outcome is EncounterOutcome.Dead or EncounterOutcome.Missed).ToArray() : []; bool lost = origin.Any(a => a.Outcome == EncounterOutcome.Dead);
            rows.Children.Add(Ui.G("", "*,Auto", ZoneName(g.First(), slot.GetValueOrDefault(me)).At(0, 0), origin.Length == 0 ? null : Ui.T($"{(lost ? "Tombé" : "Raté")} : {string.Join(", ", origin.Where(a => a.Outcome == EncounterOutcome.Dead == lost).Select(a => Who(a.PlayerId)).Distinct())}", 14, lost ? Ui.Red : Ui.Yellow).M(4, 0, 6).At(0, 1)));
            foreach (var line in players.Chunk(4)) if (line.Any(slot.ContainsKey)) rows.Children.Add(LinkRow([.. line.Select(p => slot.GetValueOrDefault(p))], linked, players.Length));
            o.Children.Add(new Border { Background = Ui.NavyDark, Margin = new(2, 1, 2, 2), Padding = new(2, 1, 2, 2), Child = rows });
        }
        if (hide && broken > 0 && broken == groups.Length) o.Children.Add(Ui.T("Aucun lien actif pour l'instant.", 18, Ui.Muted, true).M(4));
        if (all.Length == 0) o.Children.Add(Ui.T("Le tableau se remplit tout seul à la première rencontre.", 18, Ui.Muted, true).M(4)); return Ui.Scroll(o);
    }

    static string Tally(ChallengeStatus s) => $"{s.Falls} perte{(s.Falls > 1 ? "s" : "")} · {s.Misses} raté{(s.Misses > 1 ? "s" : "")}";
    /// <summary>Une fois ma rencontre passée, le nom de la zone ouvre la liste de ce qu'on pouvait y trouver. Avant, elle gâcherait la surprise.</summary>
    FrameworkElement ZoneName(EncounterEntry any, EncounterEntry? mine)
    {
        var name = Ui.T(Names.Place(any.SlotName), 14, Ui.Muted); if (mine is null or { Outcome: EncounterOutcome.Pending } || !any.SlotKey.StartsWith("route:") && !any.SlotKey.StartsWith("order:")) return name.M(4);
        var b = Ui.Btn(Ui.H(5, name, Ui.T("Voir les Pokémon", 13, Ui.Hex("#9CCBFF"))), () => ShowZone(mine), "Montre tous les Pokémon sauvages de cette zone.", "Cell"); b.HorizontalAlignment = HorizontalAlignment.Left; b.Focusable = false; b.Name($"Pokémon de {Names.Place(any.SlotName)}"); return b.M(4);
    }
    async Task ShowZone(EncounterEntry mine)
    {
        var w = MainWindow.Current; var g = Session.Game; var place = Names.Place(mine.SlotName);
        var zone = await Task.Run(() => { try { return WildZones.Read(g.RomPath, g.GameCode, mine.SlotName, g.Randomized, mine.SlotKey); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[zone] " + e.Message); return null; } });
        if (_closed) return; if (zone == null) { w.Toast($"{place} : aucun Pokémon sauvage connu dans ce jeu.", NoticeKind.Info); return; }
        var o = new StackPanel(); if (!zone.Exact) o.Children.Add(Ui.T("Données du jeu d'origine : un hack peut les avoir changées.", 16, Ui.Muted, true).M(4, 0, 0, 4));
        foreach (var method in zone.Groups)
        {
            var cells = new WrapPanel(); o.Children.Add(Ui.T(method.Method, 19, Ui.Yellow).M(4, 6, 0, 2)); o.Children.Add(cells);
            foreach (var m in method.Mons)
            {
                var level = m.MinLevel == m.MaxLevel ? $"N.{m.MinLevel}" : $"N.{m.MinLevel} à {m.MaxLevel}"; var chance = m.Rate == 0 ? null : Ui.T($"{(m.UpTo ? "jusqu'à " : "")}{m.Rate} %", 14, Ui.Muted); bool met = m.Dex == mine.Species;
                var text = Ui.V(0, Ui.T(Names.Species(m.Species), 17, met ? Ui.Good : null), Ui.H(8, Ui.T(level, 14, Ui.Muted), chance), m.Seasons == "" ? null : Ui.T(m.Seasons, 13, Ui.Muted)); text.VerticalAlignment = VerticalAlignment.Center;
                cells.Children.Add(new Border { Width = 236, MinHeight = 58, Margin = new(3), Padding = new(6, 3, 6, 4), Background = Ui.NavyDark, BorderBrush = met ? Ui.Green : Ui.BlueDeep, BorderThickness = new(2), Child = Ui.G("", "Auto,*", BoardIcon(m.Dex, 48).At(0, 0), text.M(8).At(0, 1)) });
            }
        }
        await w.Sheet(place, _ => new Border { MaxHeight = 520, Child = Ui.Scroll(o) }, 800); Focus();
    }
    /// <summary>Ligne qui ne sert plus : un seul Pokémon tombé, raté ou bloqué suffit à briser un lien ; sans lien, il faut que tous le soient.</summary>
    static bool Broken(bool linked, IEnumerable<EncounterEntry> line) => linked ? line.Any(a => a.Outcome is EncounterOutcome.Dead or EncounterOutcome.Missed or EncounterOutcome.Boxed) : line.All(a => a.Outcome is EncounterOutcome.Dead or EncounterOutcome.Missed);

    /// <summary>Une ligne du tableau : icône – icône – icône, et le nom de l'espèce sous chacune.</summary>
    FrameworkElement LinkRow(EncounterEntry?[] line, bool linked, int players)
    {
        var row = new Grid(); int icon = players > 3 ? 32 : 40;
        for (int i = 0; i < line.Length; i++)
        {
            if (i > 0) { row.ColumnDefinitions.Add(new() { Width = new(12) }); var dash = Ui.T(linked ? "–" : "", 20, Ui.Muted); dash.HorizontalAlignment = HorizontalAlignment.Center; dash.VerticalAlignment = VerticalAlignment.Top; dash.Margin = new(0, icon / 2 - 12, 0, 0); row.Children.Add(dash.At(0, i * 2 - 1)); }
            row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); if (LinkCell(line[i], linked, icon) is { } cell) row.Children.Add(cell.At(0, i * 2));
        }
        return row;
    }
    FrameworkElement? LinkCell(EncounterEntry? a, bool linked, int icon)
    {
        if (a == null)
        {
            if (!linked) return null;
            var none = Ui.T("?", 20, Ui.Grey); none.HorizontalAlignment = HorizontalAlignment.Center; none.VerticalAlignment = VerticalAlignment.Top; none.Margin = new(0, icon / 2 - 12, 0, 0); return none;
        }
        var (state, color) = a.Outcome switch { EncounterOutcome.Caught => (a.InTeam == false ? "Au PC" : "Capturé", Brushes.White), EncounterOutcome.Boxed => a.Cause != null ? ("Bloqué par un raté, non jouable", Ui.Grey) : ("En boîte", Brushes.White), EncounterOutcome.Dead => (a.Cause != null ? "Tombé avec son partenaire" : "Tombé", Ui.Red), EncounterOutcome.Missed => (a.Cause != null ? "Zone déjà ratée par un partenaire" : "Raté", Ui.Grey), _ => ("En cours", Ui.Yellow) };
        var picture = BoardIcon(a.Species, icon); if (a.Outcome is EncounterOutcome.Dead or EncounterOutcome.Missed || a is { Outcome: EncounterOutcome.Boxed, Cause: not null }) picture.Opacity = .4;
        var edit = Ui.Btn(new Border { Height = icon, Child = picture }, () => EditEntry(a), $"{state}. Clique pour corriger.", "Cell"); edit.Focusable = false; edit.Name($"{Names.Species(a.SpeciesName)} : {state}");
        var species = a.SpeciesName is { Length: > 0 } n ? Names.Species(n) : a.Species > 0 ? $"#{a.Species:000}" : "—"; var name = Ui.T(species.Replace("♀", "♀\uFE0E").Replace("♂", "♂\uFE0E"), 15, color); name.HorizontalAlignment = HorizontalAlignment.Center;
        // Un nom long rétrécit plutôt que de se couper.
        FrameworkElement label = new Viewbox { Child = name, StretchDirection = StretchDirection.DownOnly, Height = 17 };
        if (PokeCoop.Pokemon.Pokepedia.Url(a.SpeciesName) is { } url)
        {
            var link = Ui.Btn(label, () => Browse(url), "Ouvrir sa page Poképédia.", "Cell"); link.Focusable = false; link.Name("Poképédia : " + species); label = link;
        }
        return Ui.V(0, edit, label);
    }
    static void Browse(string url)
    {
        try { AppState.OpenPage(url); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { MainWindow.Current.Toast("Impossible d'ouvrir le navigateur.", NoticeKind.Warn); }
    }

    readonly Dictionary<ushort, BitmapSource?> _boardIcons = [];
    Func<ushort, SpriteImage?>? _readIcon;

    bool NeedIcons => _readIcon == null && (Session.Support != null || Session.Game is { System: GameSystem.NintendoDS, GameCode: "IREO", Revision: 0 });
    /// <summary>Sur le fil d'émulation : les couleurs des icônes DS se lisent dans la mémoire du jeu, une fois qu'il a démarré.</summary>
    Func<ushort, SpriteImage?>? ReadIcons(LibretroCore core)
    {
        try
        {
            return Session.Support is { } own ? own.Icons(core, Session.Game.RomPath) : PokeCoop.Pokemon.SpeciesIcon.ReadGen5(core, Session.Game.RomPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
    void UseIcons(Func<ushort, SpriteImage?>? read) { if (read == null) return; _readIcon = read; _boardIcons.Clear(); }
    FrameworkElement BoardIcon(ushort species, int size) => species == 0 ? new Border() : Portrait(species, size) ?? Dim(species);
    static FrameworkElement Dim(ushort species) { var t = Ui.T($"#{species:000}", 15, Ui.Muted); t.VerticalAlignment = VerticalAlignment.Center; return t; }
    FrameworkElement? Portrait(ushort species, int size)
    {
        if (species == 0) return null;
        if (!_boardIcons.TryGetValue(species, out var bitmap))
        {
            try
            {
                var icon = _readIcon != null ? _readIcon(species) : Session.Game.System == GameSystem.GameBoyAdvance ? PokeCoop.Pokemon.SpeciesIcon.ReadGba(Session.Game.RomPath, species) : null;
                if (icon != null) bitmap = PixelArt.ToBitmap(icon);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            _boardIcons[species] = bitmap;
        }
        if (bitmap == null) return null; var element = new Image { Source = bitmap, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(element, BitmapScalingMode.NearestNeighbor);
        element.VerticalAlignment = VerticalAlignment.Center;
        return element;
    }
    async Task EditEntry(EncounterEntry a)
    {
        var v = new[] { EncounterOutcome.Caught, EncounterOutcome.Boxed, EncounterOutcome.Dead, EncounterOutcome.Missed, EncounterOutcome.Pending }; var i = await MainWindow.Current.Pick(Names.Place(a.SlotName), ["Capturé", "En boîte", "Tombé", "Raté", "Zone encore libre"], Array.IndexOf(v, a.Outcome), "La correction est envoyée à tout le salon.");
        if (i >= 0) Session.Coop.EditChallenge(a with { Outcome = v[i], UpdatedUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }, AppState.Settings.PlayerName);
    }

    // ---- Menu de pause ---------------------------------------------------------------------------
    public void ToggleMenu()
    {
        if (WantsPad) { _menu.Visibility = Visibility.Collapsed; _menu.Children.Clear(); _inputOn = 1; LoadKeys(); Session.ApplySharing(); if (!Session.Online) Session.Host.Paused = false; Focus(); return; }
        _down = 0; _touch = -1; _inputOn = 0; SetTemporaryFast(false, false); if (!Session.Online) Session.Host.Paused = true; _menu.Visibility = Visibility.Visible; FillMenu();
    }

    async Task ExperienceMenu()
    {
        var window = MainWindow.Current;
        if (!Session.ExperienceSupported)
        {
            string text = Session.ExperienceUnavailable;
            if (Session.LevelCapNotice is { } notice)
                text += "\n\n" + notice;
            await window.Ask("MultiXP et limite de niveau", text, "Fermer");
            return;
        }

        const string rule = "Les combattants gardent leur gain habituel. Les Pokémon valides restés en réserve reçoivent la part choisie.";
        var room = Session.Room; var team = Session.Coop.Team; int? common = Session.CommonMultiXp;
        bool forAll = room is { IsHost: true } && team != null;
        if (common is { } fixedShare && !forAll)
        {
            var who = Session.Online ? "L'hôte a réglé le MultiXP pour tout le salon" : "Le MultiXP est réglé pour ce monde";
            var how = Session.Online ? "Seul l'hôte peut le changer." : "L'hôte peut le changer quand le salon est ouvert.";
            await window.Ask("MultiXP", $"{who} : {(fixedShare == 0 ? "désactivé" : $"{fixedShare} %")}. {how}\n\n{rule}", "Fermer");
            return;
        }
        if (forAll && common == null)
        {
            int target = await window.Pick("MultiXP", ["Pour tout le salon", "Seulement pour moi"], -1, "Pour l'instant, chacun règle le sien.");
            if (target < 0) return;
            forAll = target == 0;
        }
        if (await MultiXpSheet.Edit(forAll ? "MultiXP du salon" : "MultiXP", forAll ? rule + " Le réglage vaut pour tous les joueurs." : rule, Session.MultiXp, forAll) is { } share)
        {
            if (forAll) { team!.SetMultiXp(share); await Task.Delay(250); }   // le relais renvoie les règles à tous, hôte compris
            else Session.SetMultiXp(share);
        }
        if (!_closed && WantsPad)
            FillMenu();
    }

    async Task SplitMenu()
    {
        var w = MainWindow.Current; bool on = Session.MoveSplit; var team = Session.Coop.Team; bool host = Session.Room is { IsHost: true } && team != null;
        if (Session.CommonSplit != null && !host)
        {
            await w.Ask(GameFeatures.SplitName, $"{(Session.Online ? "L'hôte a choisi pour tout le salon" : "C'est réglé pour ce monde")} : {(on ? "activées" : "règle d'origine")}. {(Session.Online ? "Seul l'hôte peut le changer." : "L'hôte peut le changer quand le salon est ouvert.")}\n\n{GameFeatures.SplitText}", "Fermer"); return;
        }
        if (await w.Ask(GameFeatures.SplitName, GameFeatures.SplitText + (host ? "\n\nLe réglage vaut pour tous les joueurs." : ""), on ? "Garder" : "Activer", on ? "Revenir à la règle d'origine" : "Annuler") != (on ? 1 : 0)) return;
        if (host) { team!.SetMoveSplit(!on); await Task.Delay(250); } else Session.SetMoveSplit(!on);
        if (!_closed && WantsPad) FillMenu();
    }

    void FillMenu()
    {
        var o = new StackPanel { Width = 330 }; var w = MainWindow.Current; var help = Ui.T(Session.Online ? "La partie continue pendant ce menu." : "Partie en pause.", 18, Ui.Muted, true); var host = Session.Host;
        void Item(string icon, string text, Func<Task> a, string h) { var b = Ui.Btn(Ui.H(14, Ui.Icon(icon, 2.2), Ui.T(text, 23)), a, null, "Menu").Name(text); b.Height = 45; b.MouseEnter += (_, _) => help.Text = h; b.GotKeyboardFocus += (_, _) => help.Text = h; o.Children.Add(b); }
        Task Now(Action a) { a(); return Task.CompletedTask; }
        Item("jouer", "CONTINUER", () => Now(ToggleMenu), "Retourne au jeu (Échap).");
        Item("manette", "COMMANDE MAINTENUE", PickHeldButton, "Choisit un bouton à garder enfoncé (F2), ou le relâche (F3).");
        if (Common is { Rule: not SpeedRule.Off } || Common == null && Leads)
            Item("jouer", "ACCÉLÉRÉ", async () =>
            {
                var action = await w.Pick("Accéléré", ["Accélérer (F9)", "Revenir à ×1 (F10)"], -1);
                if (action == 0) StartFast();
                if (action == 1) StopFast();
            }, "Accélère jusqu'à la vitesse prévue ou reviens à ×1.");
        if (Session.Online) { Item("bulle", "INVITER", () => Now(ShowInvite), "Affiche et copie le code du salon."); if (Session.Room!.IsHost) Item("cadenas", Session.Room.Locked ? "ROUVRIR LE SALON" : "FERMER L'ENTRÉE", async () => { Session.Room.SetLocked(!Session.Room.Locked); await Task.Delay(250); FillMenu(); }, "Entrée fermée : plus personne ne peut arriver, mais un joueur déconnecté peut revenir."); }
        if (Session.Coop.Duo is { Partner: >= 0 }) Item("duo", "PARTENAIRE", DuoMenu, "");
        if (Session.Coop.Team is { } tc)
        {
            Item("etoile", "RASSEMBLEMENT", () => Now(() => { ToggleMenu(); Rally(); }), Session.Coop.Travel.Supported ? "Propose de se retrouver ici : quand tout le monde est prêt, les autres arrivent sur ta case (F4)." : "Propose de se retrouver ici avant une étape importante : on part quand tout le monde est prêt (F4). Ici, le jeu ne déplace personne.");
            if (Session.Room!.IsHost) Item("jouer", "VITESSE DU SALON", async () =>
            {
                var k = await w.Pick("Accéléré du salon", CoopPage.Speeds.Select(x => x.Item2).ToList(), Array.FindIndex(CoopPage.Speeds, x => x.Item1 == tc.Rule)); if (k < 0) return; var rule = CoopPage.Speeds[k].Item1; int top = tc.Top; bool same = tc.Same;
                if (rule is SpeedRule.Vote or SpeedRule.Direct) { var n = await w.Pick("Vitesse la plus haute", ["×2", "×3", "×4"], top - 2); if (n < 0) return; top = n + 2; }
                if (rule is SpeedRule.Vote or SpeedRule.Direct && !Shared) { var m = await w.Pick("Même vitesse pour tous ?", ["Non : chacun va aussi vite que son PC le permet", "Oui : au rythme du PC le plus lent"], same ? 1 : 0, CoopPage.SameSpeedHelp); if (m < 0) return; same = m == 1; }
                tc.SetRule(rule, top, same); if (rule is SpeedRule.Free or SpeedRule.Off) { _speed = 1; Session.Host.Speed = 1; }
            }, "Au vote, libre, décidée par chacun ou coupée. Change pour tout le monde.");
        }
        if (Session.TravelReason is { } fixedHere) { Item("retour", "UNSTUCK : INDISPONIBLE", () => Now(() => help.Text = fixedHere), fixedHere); ((Button)o.Children[^1]).Opacity = 0.65; }
        else Item("retour", "UNSTUCK", Unstuck, "Bloqué ? Ramène au dernier Centre Pokémon, comme après un K.O., mais sans soin ni argent perdu.");
        Item("coeur", "ÉQUIPE", () => Now(() => { _side.Visibility = Visibility.Visible; _tab = "equipe"; _partyOf = -1; ToggleMenu(); RefreshSide(); }), "Montre ton équipe dans le panneau de droite.");
        var xpLabel = !Session.ExperienceSupported ? "INDISPONIBLE" : Session.MultiXp == 0 ? "OFF" : $"{Session.MultiXp} %";
        Item("etoile", $"MULTIXP · {xpLabel}", ExperienceMenu, Session.LevelCapNotice ?? "Règle la part d'expérience des équipiers en réserve.");
        if (Session.SplitSupported) Item("etoile", Session.MoveSplit ? "CATÉGORIES : MODERNES" : "CATÉGORIES : D'ORIGINE", SplitMenu, "Physique ou spéciale : selon l'attaque, comme dans les jeux récents, ou selon son type, comme à l'origine.");
        if (Session.Repel is { } repel)
            Item("etoile", repel.Enabled ? "REPOUSSE : OUI" : "REPOUSSE : NON",
                () => Now(() => { repel.Enabled = !repel.Enabled; FillMenu(); }),
                "Écarte les Pokémon sauvages plus faibles que le premier de l'équipe, sans toucher à la sauvegarde.");
        else
        {
            var reason = Session.RepelReason ?? "Indisponible pour cette partie.";
            Item("etoile", "REPOUSSE : INDISPONIBLE", () => Now(() => help.Text = reason), reason);
            ((Button)o.Children[^1]).Opacity = 0.65;
        }
        if (Session.Coop.Challenge != null) Item("defi", "TABLEAU DU DÉFI", () => Now(() => { _side.Visibility = Visibility.Visible; _tab = "defi"; ToggleMenu(); RefreshSide(); }), "Zones, captures et Pokémon tombés.");
        Item("note", "ÉTATS", () => States(true), "Enregistre la partie à cet instant précis. F5 et F8 utilisent l'état rapide."); if (!Shared) Item("retour", "RECHARGER UN ÉTAT", () => States(false), "Revient à un état enregistré.");
        if (!Session.Online) Item("retour", "DERNIÈRE SAUVEGARDE", BackToSave, "Repart de ta dernière sauvegarde faite dans le jeu.");
        Item("globe", "CE MONDE", () => WorldsPage.Rules(new(Session.Game, Session.Run)), "Le défi, le mélange et la graine de ce monde.");
        Item("ecran", "CAPTURE D'ÉCRAN", () => Now(() => { Shot(); ToggleMenu(); }), "Enregistre l'image du jeu (F12).");
        Item("reglages", "RÉGLAGES", async () => { var p = new SettingsPage("Jeu"); await w.Sheet("Réglages", _ => { p.Height = 480; p.Refresh(); return p; }, 960); LoadKeys(); Session.ApplySharing(); }, "Commandes, image, son et partage.");
        Item("quitter", "RETOUR À MES JEUX", async () => { if (!Session.Online || await w.Ask("Quitter le salon ?", Session.Room!.IsHost && Session.Room.Members.Count > 1 ? "Tu es l'hôte. Si le salon est hébergé sur ton PC, il se ferme pour tout le monde. Chacun garde sa progression." : "Ta progression est enregistrée.", "Quitter", "Rester") == 0) await w.StopPlay(); }, "Quitte ce monde. Ta progression est enregistrée automatiquement.");
        if (o.Children.Count > 11) foreach (Button b in o.Children) b.Height = Math.Min(38, 612.0 / o.Children.Count);
        var foot = Ui.T($"{host.CoreVersion} · {host.MeasuredFps:0} images/s · {host.FrameMs:0.0} ms par image{(Session.Room is { } r ? $" · {r.LatencyMs} ms" : "")}", 14, Ui.Muted, true);
        _menu.Children.Clear(); _menu.Children.Add(new Border { Background = Ui.Hex("#A0080C1A") }); var p2 = Ui.Panel(Session.Run?.Name ?? new World(Session.Game, null).Name, "globe", Ui.V(8, o, new Border { Background = Ui.NavyDark, Padding = new(12, 8, 12, 8), MinHeight = 62, Child = help }, foot.M(6, 0, 6, 4)), pad: new(0, 8, 0, 4)); p2.Width = 350; p2.HorizontalAlignment = HorizontalAlignment.Left; p2.VerticalAlignment = VerticalAlignment.Center; p2.Margin = new(40, 0, 0, 0); _menu.Children.Add(p2);
        Dispatcher.BeginInvoke(() => o.Children[0].Focus(), DispatcherPriority.Loaded);
    }
    async Task BackToSave()
    {
        var w = MainWindow.Current; var g = Session.Game; var run = Session.Run; var sav = Session.Host.Options.Saves.SavPath;
        if (!File.Exists(sav)) { w.Toast("Ce monde n'a pas encore de sauvegarde faite dans le jeu."); return; }
        if (await w.Ask("Revenir à la dernière sauvegarde ?", $"Sauvegarde du {File.GetLastWriteTime(sav):d MMMM 'à' HH:mm}. Tout ce que tu as fait depuis sera perdu.", "Rester ici", "Revenir") != 1) return;
        await w.StopPlay(); await Library.Play(g, false, run);
    }
    async Task States(bool save)
    {
        var st = Session.Host.Options; string Label(int i) { var f = st.Saves.StatePath(st.Core.Id, i); return (i == 0 ? "État rapide" : $"Emplacement {i}") + " — " + (File.Exists(f) ? File.GetLastWriteTime(f).ToString("d MMM, HH:mm") : "vide"); }
        var k = await MainWindow.Current.Pick(save ? "Enregistrer un état" : "Recharger un état", Enumerable.Range(0, 9).Select(Label).ToList(), -1, save ? null : "Tout ce qui a été fait depuis sera perdu."); if (k < 0) return;
        if (WantsPad) ToggleMenu(); await Slot(k, save);
    }
    public async void ShowInvite()
    {
        if (Session.Invite is not { Length: > 0 } code) return;
        var w = MainWindow.Current;
        bool copied = await AppState.TryCopy(code);
        if (_closed) return;
        var f = Ui.Field(code); f.IsReadOnly = true; f.FontSize = 22; f.TextAlignment = TextAlignment.Center;
        var status = Ui.T(copied ? "Le code est copié." : "Tu peux sélectionner le code pour le copier manuellement.", 17, Ui.Muted, true);
        var button = Ui.Btn("Copier le code", async () =>
        {
            bool ok = await AppState.TryCopy(code);
            status.Text = ok ? "Le code est copié." : "Le presse-papiers est indisponible. Réessaie ou sélectionne le code pour le copier.";
            if (!ok) { f.Focus(); f.SelectAll(); }
        }, null, "Main");
        await w.Sheet("Code du salon", _ => Ui.V(12, Ui.T("Envoie ce code à tes amis. Dans PokeCoop, ils le collent dans « Rejoindre un ami », sur le premier écran.", 20, wrap: true), f, button, status, Ui.T($"Jeu : {Session.Room?.Info.GameTitle}. Chacun a besoin de sa propre ROM.", 17, Ui.Muted, true)), 700);
    }

    public void Close()
    {
        if (_closed) return; _closed = true; CompositionTarget.Rendering -= OnRender; _second.Stop(); _dirtyTimer.Stop(); Session.Host.Input = () => default; Session.Host.FrameDone -= OnFrame;
        Interlocked.Exchange(ref _heldButton, 0);
        Session.Host.Crashed -= OnCrash; Session.Coop.Chat -= OnChat; Session.Coop.Notice -= OnNotice; if (Session.Coop.Team != null) Session.Coop.Team.Changed -= OnTeam; if (Session.Coop.Duo != null) Session.Coop.Duo.Changed -= OnDuo;
        if (Session.Room != null) { Session.Room.Closed -= OnRoomClosed; Session.Room.ConnectionChanged -= OnConnectionChanged; }
        try { if (_screen.NativeWidth is > 0 and var w && !Blank()) { int h = Session.Game.System == GameSystem.NintendoDS ? 192 : _fh; AtomicFile.Write(new World(Session.Game, Session.Run).Cover, Png.Encode(_buffer, w, h)); } } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[image] " + e.Message); }
    }
    bool Blank() { int c = _buffer.Length > 0 ? _buffer[0] : 0; int same = 0; for (int i = 0; i < _buffer.Length; i += 37) if (_buffer[i] == c) same++; return same > _buffer.Length / 37 * .97; }
}
