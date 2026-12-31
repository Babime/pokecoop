using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PokeCoop.App.Services;
namespace PokeCoop.App.Controls;

/// <summary>Texte pixel avec une ombre dure. Une seule passe de dessin, sans effet graphique : léger pour les petits PC.</summary>
public sealed class PixelText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(PixelText), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((PixelText)d)._ft = null));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(PixelText), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((PixelText)d)._ft = null));
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value ?? ""); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double Size { get; init; } = 19;
    public bool Wrap { get; init; }
    public bool Shadow { get; init; } = true;
    public TextAlignment Align { get; init; } = TextAlignment.Left;
    public int MaxLines { get; init; }
    FormattedText? _ft; double _w = -1;
    static readonly Typeface Face = new(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    static readonly Brush Dark = Ui.Hex("#0B1226");

    FormattedText Make(double width)
    {
        if (_ft != null && _w == width) return _ft;
        var f = new FormattedText(Text.Length == 0 ? " " : Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, Math.Round(Size * 1.16), Foreground, null, TextFormattingMode.Display, 1);
        f.MaxLineCount = Wrap ? (MaxLines > 0 ? MaxLines : 400) : 1; f.Trimming = TextTrimming.CharacterEllipsis;
        if (!double.IsInfinity(width) && width > 1) f.MaxTextWidth = Math.Min(width, 30000);
        f.TextAlignment = double.IsInfinity(width) ? TextAlignment.Left : Align; _w = width; return _ft = f;
    }
    double Off => Shadow ? Math.Max(1, Math.Round(Size / 12)) : 0;
    protected override Size MeasureOverride(Size a) { var f = Make(a.Width - Off); return new(Math.Min(a.Width, Math.Ceiling(f.WidthIncludingTrailingWhitespace) + Off + 1), Math.Ceiling(f.Height) + Off); }
    protected override Size ArrangeOverride(Size a) { InvalidateVisual(); return a; }
    protected override void OnRender(DrawingContext dc)
    {
        var f = Make(Math.Max(2, ActualWidth - Off)); double y = Wrap ? 0 : Math.Max(0, Math.Floor((ActualHeight - f.Height - Off) / 2));
        if (Shadow) { f.SetForegroundBrush(Dark); dc.DrawText(f, new(Off, y + Off)); f.SetForegroundBrush(Foreground); }
        dc.DrawText(f, new(0, y));
    }
}

/// <summary>Les quatre crochets rouges autour de l'élément choisi.</summary>
public sealed class Brackets : FrameworkElement
{
    static readonly Brush Red = Ui.Hex("#E8364A");
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, l = 13, t = 4; if (w < 2 * l) return;
        void R(double x, double y, double a, double b) => dc.DrawRectangle(Red, null, new(x, y, a, b));
        R(0, 0, l, t); R(0, 0, t, l); R(w - l, 0, l, t); R(w - t, 0, t, l); R(0, h - t, l, t); R(0, h - l, t, l); R(w - l, h - t, l, t); R(w - t, h - l, t, l);
    }
}

/// <summary>Barre de vie façon jeu : verte, jaune, rouge.</summary>
public sealed class HpBar(int hp, int max) : FrameworkElement
{
    static readonly Brush Back = Ui.Hex("#0B1226"), Green = Ui.Hex("#3DDC55"), Yellow = Ui.Hex("#F5C542"), Red = Ui.Hex("#E8364A");
    protected override Size MeasureOverride(Size a) => new(double.IsInfinity(a.Width) ? 60 : a.Width, 10);
    protected override void OnRender(DrawingContext dc)
    {
        double k = max > 0 ? Math.Clamp((double)hp / max, 0, 1) : 0;
        dc.DrawRectangle(Back, null, new(0, 0, ActualWidth, 10)); dc.DrawRectangle(k > .5 ? Green : k > .2 ? Yellow : Red, null, new(2, 2, Math.Round((ActualWidth - 4) * k), 6));
    }
}

/// <summary>Fabrique des éléments d'interface : tout le programme passe par ici pour garder le même style.</summary>
public static class Ui
{
    public static readonly FontFamily Font = new(new Uri("pack://application:,,,/PokeCoop;component/"), "./Assets/#Jersey 15");
    public static SolidColorBrush Hex(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
    public static readonly Brush Navy = Hex("#17223B"), NavyDark = Hex("#101930"), NavyLight = Hex("#22335A"), Blue = Hex("#3F7FDB"), BlueDeep = Hex("#2A4A7F"), Muted = Hex("#AFC0DC"), Yellow = Hex("#FFE98A"),
        Outline = Hex("#0B1226"), Green = Hex("#4FAF6A"), GreenDeep = Hex("#1F4E3A"), Red = Hex("#FF7383"), Good = Hex("#7BE58E"), Grey = Hex("#6E7488"), GreyDeep = Hex("#1E202C");

    /// <summary>Appelé quand un élément qui a une aide est survolé ou sélectionné.</summary>
    public static Action<string>? HelpChanged;
    public static T Help<T>(this T e, string? text) where T : FrameworkElement
    {
        if (string.IsNullOrEmpty(text)) return e;
        System.Windows.Automation.AutomationProperties.SetHelpText(e, text);
        e.MouseEnter += (_, _) => HelpChanged?.Invoke(text); e.GotKeyboardFocus += (_, _) => HelpChanged?.Invoke(text); return e;
    }

    public static PixelText T(string text, double size = 19, Brush? color = null, bool wrap = false, TextAlignment align = TextAlignment.Left, int maxLines = 0, bool shadow = true)
    {
        var t = new PixelText { Size = size, Wrap = wrap, Align = align, MaxLines = maxLines, Shadow = shadow, Text = text, VerticalAlignment = wrap ? VerticalAlignment.Top : VerticalAlignment.Center };
        if (color != null) t.Foreground = color; return t;
    }
    public static T At<T>(this T e, int row, int col = 0, int rowSpan = 1, int colSpan = 1) where T : UIElement { Grid.SetRow(e, row); Grid.SetColumn(e, col); Grid.SetRowSpan(e, rowSpan); Grid.SetColumnSpan(e, colSpan); return e; }
    public static T M<T>(this T e, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new(l, t, r, b); return e; }
    public static T Name<T>(this T e, string n) where T : FrameworkElement { System.Windows.Automation.AutomationProperties.SetName(e, n); return e; }

    public static StackPanel V(double gap, params UIElement?[] c) => Stack(Orientation.Vertical, gap, c);
    public static StackPanel H(double gap, params UIElement?[] c) => Stack(Orientation.Horizontal, gap, c);
    static StackPanel Stack(Orientation o, double gap, UIElement?[] c)
    {
        var s = new StackPanel { Orientation = o }; bool first = true;
        foreach (var e in c) { if (e == null) continue; if (!first && gap > 0 && e is FrameworkElement f) f.Margin = o == Orientation.Vertical ? new(f.Margin.Left, f.Margin.Top + gap, f.Margin.Right, f.Margin.Bottom) : new(f.Margin.Left + gap, f.Margin.Top, f.Margin.Right, f.Margin.Bottom); s.Children.Add(e); first = false; }
        return s;
    }
    /// <summary>Grille : "Auto,*,120" pour lignes et colonnes.</summary>
    public static Grid G(string rows, string cols, params UIElement?[] c)
    {
        var g = new Grid(); var k = new GridLengthConverter();
        if (rows != "") foreach (var r in rows.Split(',')) g.RowDefinitions.Add(new() { Height = (GridLength)k.ConvertFromInvariantString(r)! });
        if (cols != "") foreach (var r in cols.Split(',')) g.ColumnDefinitions.Add(new() { Width = (GridLength)k.ConvertFromInvariantString(r)! });
        foreach (var e in c) if (e != null) g.Children.Add(e); return g;
    }
    public static ScrollViewer Scroll(UIElement c) => new() { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, PanningMode = PanningMode.VerticalOnly };

    public static Border Frame(UIElement? child, Brush? border = null, Brush? back = null, Thickness? pad = null) => new()
    {
        Background = Outline, CornerRadius = new(6), Padding = new(3), SnapsToDevicePixels = true,
        Child = new Border { BorderBrush = border ?? Blue, BorderThickness = new(3), CornerRadius = new(4), Background = back ?? Navy, Padding = pad ?? new(0), Child = child },
    };
    /// <summary>Panneau avec bandeau de titre.</summary>
    public static Border Panel(string title, string? icon, UIElement? body, UIElement? right = null, bool green = false, Thickness? pad = null)
    {
        var head = new Border { Background = green ? GreenDeep : BlueDeep, Height = 38, Padding = new(10, 0, 10, 0), Child = G("", "Auto,*,Auto", icon == null ? null : Icon(icon, 2).At(0, 0), T(title.ToUpper(), 23).M(icon == null ? 0 : 9).At(0, 1), right?.At(0, 2)) };
        return Frame(G("Auto,*", "", head, body == null ? null : new Border { Padding = pad ?? new(8), Child = body }.At(1)), green ? Green : Blue);
    }

    public static Button Btn(object content, Action click, string? help = null, string style = "Card", string? icon = null, double size = 20)
    {
        var name = content as string; UIElement body = name != null ? T(name, size) : (UIElement)content;
        if (icon != null) body = H(10, Icon(icon, 2), body);
        var b = new Button { Style = (Style)Application.Current.FindResource(style), Content = body }; if (name != null) b.Name(name); if (style is "Card" or "Main" or "Danger" && name != null) b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.Click += (_, _) => { Sounds.Click(); click(); }; return b.Help(help);
    }
    public static Button Btn(object content, Func<Task> click, string? help = null, string style = "Card", string? icon = null, double size = 20)
    {
        bool busy = false; Button b = null!;
        b = Btn(content, (Action)(async () => { if (busy) return; busy = true; try { await click(); } catch (OperationCanceledException) { } catch (Exception e) { AppState.Log("[action] " + e); Views.MainWindow.Current.Toast(e.Message, Views.NoticeKind.Bad); } finally { busy = false; } }), help, style, icon, size); return b;
    }

    /// <summary>Ligne de réglage : libellé à gauche, valeur à droite ; un clic la change.</summary>
    public static Button Row(string label, Func<string> value, Func<Task> click, string? help = null)
    {
        var v = T(value(), 19, Yellow); Button b = null!;
        b = Btn(G("", "*,Auto", T(label, 19).At(0, 0), v.M(16).At(0, 1)), async () => { await click(); v.Text = value(); }, help, "Line"); b.Name(label); return b;
    }
    public static Button Toggle(string label, Func<bool> get, Action<bool> set, string? help = null)
    {
        var box = new Switch { On = get() }; var b = Btn(G("", "*,Auto", T(label, 19).At(0, 0), box.M(16).At(0, 1)), () => { set(!get()); box.On = get(); }, help, "Line"); b.Name(label); return b;
    }
    public static Button Choice<TV>(string label, IReadOnlyList<(TV Value, string Label)> items, Func<TV> get, Action<TV> set, string? help = null)
    {
        int Index() { for (int i = 0; i < items.Count; i++) if (Equals(items[i].Value, get())) return i; return 0; }
        return Row(label, () => "◄ " + items[Index()].Label + " ►", async () =>
        {
            if (items.Count <= 3) { set(items[(Index() + 1) % items.Count].Value); return; }
            var k = await Views.MainWindow.Current.Pick(label, items.Select(i => i.Label).ToList(), Index(), help); if (k >= 0) set(items[k].Value);
        }, help);
    }
    public static TextBox Field(string text, Action<string>? changed = null, string? help = null, int max = 200)
    {
        var t = new TextBox { Text = text, MaxLength = max }; if (changed != null) t.TextChanged += (_, _) => changed(t.Text); return t.Help(help);
    }

    /// <summary>Petite étiquette pleine : console, langue, hack.</summary>
    public static Border Tag(string text, Brush back, Brush? color = null) => new() { Background = back, BorderBrush = Outline, BorderThickness = new(2), CornerRadius = new(3), Padding = new(6, 0, 5, 1), VerticalAlignment = VerticalAlignment.Top, Child = T(text, 15, color, shadow: false) };

    /// <summary>Un champ et l'indication qui s'efface dès qu'on écrit.</summary>
    public static Grid Hinted(TextBox field, string text)
    {
        var hint = T(text, 18, Grey, shadow: false); hint.IsHitTestVisible = false; hint.Margin = new(14, 0, 8, 0); void Look() => hint.Visibility = field.Text == "" ? Visibility.Visible : Visibility.Collapsed; field.TextChanged += (_, _) => Look(); Look(); return G("", "", field, hint);
    }

    public static Image Pic(BitmapSource? src, double scale) { var i = new Image { Source = src, Stretch = Stretch.Fill, SnapsToDevicePixels = true }; if (src != null) { i.Width = src.PixelWidth * scale; i.Height = src.PixelHeight * scale; } RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.NearestNeighbor); return i; }
    public static Image Avatar(int look, double scale, int pose = 0) => Pic(PixelArt.ToBitmap(PixelArt.Avatar(look)[pose]), scale);
    public static Image Icon(string name, double scale = 2) => Pic(Icons.Get(name), scale);

    /// <summary>Image d'un fichier, chargée réduite et sans verrouiller le fichier.</summary>
    public static BitmapSource? Load(string path, int width = 0)
    {
        try { if (!System.IO.File.Exists(path)) return null; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; if (width > 0) b.DecodePixelWidth = width; b.UriSource = new(path); b.EndInit(); b.Freeze(); return b; }
        catch (Exception e) when (e is System.IO.IOException or NotSupportedException or System.IO.FileFormatException) { return null; }
    }
}

/// <summary>Grille de cartes : le nombre de colonnes suit la place, et une carte seule ne s'étire pas sur toute la largeur.</summary>
public sealed class CardGrid(double target, double max, double gap = 6) : Panel
{
    int _columns = 1; double _w; double[] _rows = [];
    /// <summary>Hauteur visible. Si tout peut y tenir avec des cartes un peu plus petites, elles rétrécissent plutôt que d'obliger à faire défiler.</summary>
    public double Room { get => _room; set { if (_room == value) return; _room = value; InvalidateMeasure(); } } double _room;
    double Fit(double all, int columns) => Math.Min(max, Math.Floor((all - gap * (columns - 1)) / columns));
    protected override Size MeasureOverride(Size a)
    {
        double all = double.IsInfinity(a.Width) ? target * 3 : a.Width; int n = InternalChildren.Count; _columns = Math.Max(1, (int)((all + gap) / (target + gap)));
        if (_room > 0 && n > 0)
        {
            InternalChildren[0].Measure(new(_w = Fit(all, _columns), double.PositiveInfinity)); double under = InternalChildren[0].DesiredSize.Height - _w / 2;   // sous l'image, deux fois plus large que haute
            for (int k = _columns; k <= n && Fit(all, k) >= target * .82; k++) { int rows = (n + k - 1) / k; if (rows * (Fit(all, k) / 2 + under + gap) - gap + Margin.Top + Margin.Bottom <= _room) { _columns = k; break; } }
        }
        _w = Fit(all, _columns); _rows = new double[(InternalChildren.Count + _columns - 1) / _columns];
        for (int i = 0; i < InternalChildren.Count; i++) { InternalChildren[i].Measure(new(_w, double.PositiveInfinity)); _rows[i / _columns] = Math.Max(_rows[i / _columns], InternalChildren[i].DesiredSize.Height); }
        return new(all, _rows.Sum() + gap * Math.Max(0, _rows.Length - 1));
    }
    protected override Size ArrangeOverride(Size a) { double y = 0; for (int i = 0; i < InternalChildren.Count; i++) { InternalChildren[i].Arrange(new(i % _columns * (_w + gap), y, _w, _rows[i / _columns])); if (i % _columns == _columns - 1) y += _rows[i / _columns] + gap; } return a; }
}

/// <summary>Interrupteur oui / non.</summary>
public sealed class Switch : FrameworkElement
{
    bool _on; public bool On { get => _on; set { _on = value; InvalidateVisual(); } }
    protected override Size MeasureOverride(Size a) => new(52, 26);
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Ui.Outline, null, new(0, 0, 52, 26)); dc.DrawRectangle(_on ? Ui.Green : Ui.Grey, null, new(3, 3, 46, 20));
        dc.DrawRectangle(Ui.Outline, null, new(_on ? 27 : 1, 1, 24, 24)); dc.DrawRectangle(Brushes.White, null, new(_on ? 29 : 3, 3, 20, 20));
    }
}
