using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PokeCoop.App.Services;
using PokeCoop.Core.Net;
namespace PokeCoop.App.Controls;

/// <summary>Affiche l'image du jeu en pixels nets, avec les dispositions d'écrans DS et les filtres.</summary>
public sealed class GameScreen : FrameworkElement
{
    WriteableBitmap? _a, _b; int _w, _h; bool _ds; string _sig = "";
    public Rect Top { get; private set; } public Rect Bottom { get; private set; }
    public int NativeWidth => _w;
    public GameScreen() { RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); SnapsToDevicePixels = true; ClipToBounds = true; Focusable = false; }

    public void Show(int[] px, int w, int h, bool ds)
    {
        if (_a == null || w != _w || h != _h || ds != _ds)
        {
            _w = w; _h = h; _ds = ds && h >= 384; int th = _ds ? 192 : h; _a = new(w, th, 96, 96, PixelFormats.Bgr32, null); _b = _ds ? new(w, h - th, 96, 96, PixelFormats.Bgr32, null) : null; InvalidateVisual();
        }
        _a.WritePixels(new(0, 0, w, _a.PixelHeight), px, w * 4, 0); _b?.WritePixels(new(0, 0, w, _b.PixelHeight), px, w * 4, _a.PixelHeight * w);
        var s = AppState.Settings; var sig = $"{s.IntegerScale}{s.DsLayout}{s.Filter}"; if (sig != _sig) { _sig = sig; InvalidateVisual(); }
    }

    void Arrange(double aw, double ah)
    {
        var s = AppState.Settings; double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX; double Snap(double v) => Math.Round(v * dpi) / dpi;
        double Fit(double w, double h) { var k = Math.Min(aw / w, ah / h); if (s.IntegerScale && k * dpi >= 1) { var n = Math.Floor(k * dpi + .001) / dpi; if (n > k * .8) k = n; } return k; }
        if (!_ds) { var k = Fit(_w, _h); Top = new(Snap((aw - _w * k) / 2), Snap((ah - _h * k) / 2), _w * k, _h * k); Bottom = Rect.Empty; return; }
        const double W = 256, H = 192; double x, y, z;
        switch (s.DsLayout)
        {
            case DsLayout.Horizontal: z = Fit(W * 2, H); x = Snap((aw - W * 2 * z) / 2); y = Snap((ah - H * z) / 2); Top = new(x, y, W * z, H * z); Bottom = new(x + W * z, y, W * z, H * z); break;
            case DsLayout.Vertical: z = Fit(W, H * 2); x = Snap((aw - W * z) / 2); y = Snap((ah - H * 2 * z) / 2); Top = new(x, y, W * z, H * z); Bottom = new(x, y + H * z, W * z, H * z); break;
            default:
                double small = Math.Clamp(aw * .24, 160, 380); z = Math.Min((aw - small) / W, ah / H); if (s.IntegerScale && z * dpi >= 1) z = Math.Floor(z * dpi) / dpi; small = Math.Min(small, aw - W * z);
                x = Snap((aw - W * z - small) / 2); y = Snap((ah - H * z) / 2); var big = new Rect(x, y, W * z, H * z); var mini = new Rect(x + W * z, y, small, small * H / W);
                if (s.DsLayout == DsLayout.BigTop) { Top = big; Bottom = mini; } else { Bottom = big; Top = mini; } break;
        }
    }
    public (byte X, byte Y)? Touch(Point p, bool clamp)
    {
        if (!_ds || Bottom.IsEmpty || !clamp && !Bottom.Contains(p)) return null;
        return ((byte)Math.Clamp((p.X - Bottom.X) / Bottom.Width * 256, 0, 255), (byte)Math.Clamp((p.Y - Bottom.Y) / Bottom.Height * 192, 0, 191));
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, null, new(0, 0, ActualWidth, ActualHeight)); if (_a == null || ActualWidth < 10) return;
        Arrange(ActualWidth, ActualHeight); dc.DrawImage(_a, Top); if (_b != null) dc.DrawImage(_b, Bottom);
        Filter(dc, Top); if (_b != null) Filter(dc, Bottom);
    }
    static SolidColorBrush Black(byte a) { var b = new SolidColorBrush(Color.FromArgb(a, 0, 0, 0)); b.Freeze(); return b; }
    void Filter(DrawingContext dc, Rect r)
    {
        var f = AppState.Settings.Filter; if (f == ScreenFilter.None) return; double p = r.Width / (_ds ? 256 : _w); if (p < 2) return;
        Brush Tile(double w, double h, params (Rect R, Brush B)[] parts)
        {
            var g = new DrawingGroup(); g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new(0, 0, w, h)))); foreach (var (q, b) in parts) g.Children.Add(new GeometryDrawing(b, null, new RectangleGeometry(q)));
            var t = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new(r.X, r.Y, w, h), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new(0, 0, w, h), ViewboxUnits = BrushMappingMode.Absolute }; t.Freeze(); return t;
        }
        double line = Math.Max(1, Math.Round(p / 3));
        if (f == ScreenFilter.Lcd) dc.DrawRectangle(Tile(p, p, (new(p - line * .7, 0, line * .7, p), Black(70)), (new(0, p - line * .7, p, line * .7), Black(70))), null, r);
        else dc.DrawRectangle(Tile(p, p, (new(0, p - line, p, line), Black((byte)(f == ScreenFilter.Crt ? 110 : 80)))), null, r);
        if (f != ScreenFilter.Crt) return;
        static SolidColorBrush C(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(22, r, g, b)); x.Freeze(); return x; }
        dc.DrawRectangle(Tile(3, 3, (new(0, 0, 1, 3), C(255, 0, 0)), (new(1, 0, 1, 3), C(0, 255, 0)), (new(2, 0, 1, 3), C(0, 0, 255))), null, r);
        var v = new RadialGradientBrush { RadiusX = .8, RadiusY = .8 }; v.GradientStops.Add(new(Color.FromArgb(0, 0, 0, 0), .55)); v.GradientStops.Add(new(Color.FromArgb(150, 0, 0, 0), 1)); v.Freeze(); dc.DrawRectangle(v, null, r);
    }
}

/// <summary>Noms, émotes et flèche de suivi, dessinés par-dessus le jeu à la taille de la fenêtre pour rester lisibles.</summary>
public sealed class TagLayer(GameScreen screen, PlaySession session) : FrameworkElement
{
    public int Tracked { get; set; } = -1; public double Scale { get; set; } = 1; bool _drawn;
    public bool FrameAllowsOverlay { get; set; }
    static readonly Typeface Face = new(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal); static readonly Brush TagBack = Ui.Hex("#D01B3F86"), DuoBack = Ui.Hex("#D02E8447"), Bubble = Ui.Hex("#F4F7FF"), Arrow = Ui.Hex("#FFD84A");
    public void Tick()
    {
        var now = Environment.TickCount64; bool any = FrameAllowsOverlay && (session.Coop.MyEmoteUntil > now || Tracked >= 0 || session.Coop.Peers.Any(p => p.Screen != null)); if (any || _drawn) { _drawn = any; InvalidateVisual(); }
    }
    FormattedText F(string t, double size, Brush b) => new(t, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size * Scale, b, null, TextFormattingMode.Display, 1);
    void Emote(DrawingContext dc, int i, double cx, double y)
    {
        var f = F(CoopSession.Emotes[i], 26, Ui.Outline); double w = Math.Max(f.Width, f.Height) + 14 * Scale, h = f.Height + 6 * Scale; var r = new Rect(cx - w / 2, y - h - 6 * Scale, w, h);
        dc.DrawRoundedRectangle(Ui.Outline, null, Rect.Inflate(r, 3, 3), 6, 6); dc.DrawRoundedRectangle(Bubble, null, r, 4, 4); dc.DrawRectangle(Bubble, null, new(cx - 4 * Scale, r.Bottom, 8 * Scale, 5 * Scale)); dc.DrawText(f, new(cx - f.Width / 2, r.Y + 3 * Scale));
    }
    protected override void OnRender(DrawingContext dc)
    {
        if (!FrameAllowsOverlay) return;
        var r = screen.Top; if (r.Width < 10 || screen.NativeWidth == 0) return; double k = r.Width / screen.NativeWidth; var now = Environment.TickCount64; dc.PushClip(new RectangleGeometry(r));
        foreach (var p in session.Coop.Peers)
        {
            if (p.Screen is not { } s) continue; double cx = r.X + (s.X + s.W / 2.0) * k, y = r.Y + s.Y * k;
            if (AppState.Settings.ShowNames) { var f = F(p.Member.Name, 16, Brushes.White); var b = new Rect(cx - f.Width / 2 - 6 * Scale, y - f.Height - 3 * Scale, f.Width + 12 * Scale, f.Height + 2 * Scale); dc.DrawRoundedRectangle(session.Coop.Duo?.Partner == p.Member.Id ? DuoBack : TagBack, null, b, 3, 3); dc.DrawText(f, new(cx - f.Width / 2, b.Y + Scale)); y = b.Y; }
            if (p.Emote >= 0 && p.EmoteUntil > now) Emote(dc, p.Emote, cx, y - 4 * Scale);
        }
        double mx = r.X + r.Width / 2, my = r.Y + r.Height / 2;
        if (session.Coop.MyEmoteUntil > now && session.Coop.MyEmote >= 0) Emote(dc, session.Coop.MyEmote, mx, my - 18 * k);
        if (Tracked >= 0 && session.Coop.Peers.FirstOrDefault(p => p.Member.Id == Tracked) is { } t)
        {
            if (session.Coop.DirectionTo(t) is { } d)
            {
                double dist = Math.Sqrt(d.Dx * d.Dx + d.Dy * d.Dy);
                if (dist > 2) { double a = Math.Atan2(d.Dy, d.Dx), rad = 34 * k; var g = new StreamGeometry(); using (var c = g.Open()) { Point P(double q, double l) => new(mx + Math.Cos(a) * rad + Math.Cos(a + q) * l * Scale, my + Math.Sin(a) * rad + Math.Sin(a + q) * l * Scale); c.BeginFigure(P(0, 20), true, true); c.LineTo(P(2.5, 15), true, false); c.LineTo(P(Math.PI, 5), true, false); c.LineTo(P(-2.5, 15), true, false); } dc.DrawGeometry(Arrow, new Pen(Ui.Outline, 3 * Scale), g); Label(dc, $"{t.Member.Name} : {dist:0} pas", r); }
            }
            else Label(dc, t.Presence is { CanTrack: false } ? $"{t.Member.Name} ne partage pas sa position" : t.Presence?.Pos is { ZoneName: { Length: > 0 } z } ? $"{t.Member.Name} est à : {PokeCoop.Pokemon.Names.Place(z)}" : $"{t.Member.Name} : lieu inconnu", r);
        }
        dc.Pop();
    }
    void Label(DrawingContext dc, string t, Rect r) { var f = F(t, 18, Arrow); var b = new Rect(r.X + (r.Width - f.Width) / 2 - 8 * Scale, r.Y + 8 * Scale, f.Width + 16 * Scale, f.Height + 4 * Scale); dc.DrawRoundedRectangle(TagBack, null, b, 3, 3); dc.DrawText(f, new(b.X + 8 * Scale, b.Y + 2 * Scale)); }
}
