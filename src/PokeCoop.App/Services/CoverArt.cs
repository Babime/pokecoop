using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PokeCoop.App.Controls;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon.Jeux;
namespace PokeCoop.App.Services;

/// <summary>
/// L'affiche d'un jeu : un décor calculé par PokeCoop et, au premier plan, un Pokémon lu dans la ROM du joueur (ou l'icône de sa cartouche DS).
/// Sans rien à lire, une cartouche dessinée porte les initiales du jeu. Même ROM, même affiche ; deux ROM, deux affiches.
/// </summary>
public static class CoverArt
{
    public const int Width = 160, Height = 80;
    /// <summary>À augmenter quand le dessin change : les affiches gardées sur le disque se refont.</summary>
    const int Version = 1;
    public enum Motif { Embers, Leaves, Clouds, Void, Dusk, Storm, Snow, Waves, Hills }
    /// <param name="Dex">Le Pokémon de l'affiche, par numéro dans la ROM ; 0 : aucun.</param>
    public sealed record Theme(int Dex, bool Shiny, int Top, int Low, int Ground, int Spark, Motif Motif);

    /// <summary>Un décor par jeu connu. Un hack garde la famille de Pokémon de son jeu de départ, dans d'autres couleurs.</summary>
    static readonly Dictionary<string, Theme> Known = new()
    {
        ["BPR"] = new(6, false, 0x7A1F1C, 0xF0903A, 0x5A1A1E, 0xFFD24A, Motif.Embers), ["BPG"] = new(3, false, 0x1F6B4A, 0xBFE070, 0x1C5236, 0xE8F79A, Motif.Leaves),
        ["BPE"] = new(384, false, 0x0F4F5E, 0x6FDCB0, 0x0E4A46, 0xE9FFE0, Motif.Clouds), ["AXV"] = new(0, false, 0x6A1020, 0xF0705A, 0x4A0E1C, 0xFFC04A, Motif.Embers), ["AXP"] = new(0, false, 0x142C7A, 0x62B4F0, 0x10245E, 0xD8F2FF, Motif.Waves),
        ["ADA"] = new(0, false, 0x243A7E, 0xA8D4F4, 0x1E2E62, 0xFFFFFF, Motif.Snow), ["APA"] = new(0, false, 0x6E3A7E, 0xF6BCD8, 0x4E2A62, 0xFFFFFF, Motif.Waves), ["CPU"] = new(487, false, 0x1B1430, 0x7A4C8E, 0x120E22, 0xF2C14A, Motif.Void),
        ["IPK"] = new(250, false, 0xA8481C, 0xFFDB7A, 0x7A2E18, 0xFFF3C0, Motif.Dusk), ["IPG"] = new(249, false, 0x1C2A5E, 0xA9BCE6, 0x16204A, 0xF2F6FF, Motif.Waves),
        ["IRB"] = new(643, false, 0x14161F, 0x6B7185, 0x0C0D14, 0xFF7A3A, Motif.Embers), ["IRA"] = new(644, false, 0x9AA7BC, 0xF4F7FB, 0x78849A, 0x3F8FF0, Motif.Storm),
        ["IRE"] = new(744, false, 0x0E2A44, 0x58A9CF, 0x0A1C30, 0xE6FBFF, Motif.Snow), ["IRD"] = new(743, false, 0x7FA9C4, 0xF2FAFF, 0x5E87A2, 0xFFFFFF, Motif.Snow),
        ["Pokémon Rouge"] = new(0, false, 0x8E1B22, 0xFF9A6A, 0x5A1018, 0xFFE08A, Motif.Embers), ["Pokémon Bleu"] = new(0, false, 0x173A8C, 0x79C4F5, 0x122A66, 0xE4F6FF, Motif.Waves), ["Pokémon Jaune"] = new(0, false, 0xB8801A, 0xFFE98A, 0x7A5210, 0xFFFFFF, Motif.Hills),
        ["Pokémon Or"] = new(0, false, 0x8A6A1C, 0xF4D67A, 0x5C4412, 0xFFF6CC, Motif.Dusk), ["Pokémon Argent"] = new(0, false, 0x4A5A78, 0xD3DDEE, 0x34415A, 0xFFFFFF, Motif.Clouds), ["Pokémon Cristal"] = new(0, false, 0x1C5C7E, 0xA6F0F2, 0x14435E, 0xFFFFFF, Motif.Snow),
        ["Pokémon Radical Red"] = new(6, true, 0x17070B, 0xB3122C, 0x0E0408, 0xFF5A4A, Motif.Storm), ["Pokémon Emerald Imperium"] = new(384, true, 0x14160E, 0x8F7A1E, 0x0C0E08, 0xFFE27A, Motif.Dusk),
    };
    /// <summary>Pour les hacks sans décor à eux : l'empreinte en choisit un.</summary>
    static readonly int[] Guests = [9, 25, 38, 59, 65, 68, 76, 94, 121, 130, 131, 134, 135, 136, 143, 144, 145, 146, 149, 150, 151, 157, 160, 181, 196, 197, 212, 214, 229, 230, 243, 244, 245, 248, 249, 250];

    public static Theme ThemeOf(GameEntry g)
    {
        var family = g.GameCode.Length == 4 ? g.GameCode[..3] : ""; uint h = Hash(g.Sha1 != "" ? g.Sha1 : g.Title);
        if (GameSupports.All.FirstOrDefault(s => s.Name == GameNames.Support(g)) is { } own && Known.TryGetValue(own.Name, out var special)) return special;
        if (!GameNames.IsHack(g) && Known.TryGetValue(family != "" ? family : GameNames.Official(g) ?? "", out var t)) return t;
        double hue = h % 360; int C(double s, double v, double turn = 0) => Hsv((hue + turn) % 360, s, v);
        return new(family is "BPE" or "BPR" or "BPG" ? Guests[(h >> 9) % Guests.Length] : 0, (h >> 20 & 1) == 1, C(.75, .34), C(.55, .86, 24), C(.7, .24), C(.3, 1, 40), (Motif)((h >> 5) % 9));
    }

    // ---- Fabrication ---------------------------------------------------------------------------
    /// <summary>Dessine l'affiche. Peut lire la ROM : à appeler hors du fil d'interface.</summary>
    public static SpriteImage Draw(GameEntry g)
    {
        var t = ThemeOf(g); var path = g.RomPath; bool ds = g.System == GameSystem.NintendoDS; var c = new Canvas(Width, Height); uint seed = Hash(g.Sha1 + g.Title); Scene(c, t, new Random((int)(seed & 0x7FFFFFFF)));
        var mon = t.Dex > 0 ? RomSprites.Front(path, g.GameCode, t.Dex, t.Shiny) : null;
        if (mon != null) { var box = Box(mon); int x = Width / 2 - (box.L + box.R + 1) / 2, y = Math.Max(3 - box.T, Height - 5 - box.B); Echo(c, mon, box, Blend(t.Top, t.Low, .32)); c.Shadow(x + (box.L + box.R) / 2, y + box.B - 1, (box.R - box.L) * 2 / 5, 4); c.Sprite(mon, x, y, 1); return c.Image; }
        if (ds && RomSprites.DsIcon(path) is { } icon) { c.Box(46, 6, 114, 74, 0x0B1226); c.Box(47, 7, 113, 73, t.Spark); c.Sprite(icon, 48, 8, 2, false); return c.Image; }
        Cartridge(c, g, t); return c.Image;
    }

    sealed class Canvas(int w, int h)
    {
        readonly int[] _p = new int[w * h]; public SpriteImage Image => new(w, h, _p);
        public void Set(int x, int y, int c) { if ((uint)x < (uint)w && (uint)y < (uint)h) _p[y * w + x] = unchecked((int)0xFF000000) | c; }
        public int Get(int x, int y) => (uint)x < (uint)w && (uint)y < (uint)h ? _p[y * w + x] & 0xFFFFFF : 0;
        public void Box(int l, int t, int r, int b, int c) { for (int y = t; y < b; y++) for (int x = l; x < r; x++) Set(x, y, c); }
        public void Shadow(int cx, int cy, int rx, int ry) { for (int y = -ry; y <= ry; y++) for (int x = -rx; x <= rx; x++) if (x * x * ry * ry + y * y * rx * rx <= rx * rx * ry * ry) Set(cx + x, cy + y, Blend(Get(cx + x, cy + y), 0x05060C, .5)); }
        /// <summary>Pose un dessin, avec un contour sombre pour qu'il se détache de n'importe quel décor.</summary>
        public void Sprite(SpriteImage s, int x0, int y0, int k, bool outline = true)
        {
            bool On(int x, int y) => (uint)x < (uint)s.Width && (uint)y < (uint)s.Height && s.Pixels[y * s.Width + x] != 0;
            if (outline) for (int y = -1; y <= s.Height; y++) for (int x = -1; x <= s.Width; x++) if (!On(x, y) && (On(x - 1, y) || On(x + 1, y) || On(x, y - 1) || On(x, y + 1))) Box(x0 + x * k, y0 + y * k, x0 + x * k + k, y0 + y * k + k, 0x0B0E1A);
            for (int y = 0; y < s.Height; y++) for (int x = 0; x < s.Width; x++) if (On(x, y)) Box(x0 + x * k, y0 + y * k, x0 + x * k + k, y0 + y * k + k, s.Pixels[y * s.Width + x] & 0xFFFFFF);
        }
    }
    static (int L, int T, int R, int B) Box(SpriteImage s)
    {
        int l = s.Width, t = s.Height, r = 0, b = 0; for (int y = 0; y < s.Height; y++) for (int x = 0; x < s.Width; x++) if (s.Pixels[y * s.Width + x] != 0) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); }
        return r < l ? (0, 0, s.Width - 1, s.Height - 1) : (l, t, r, b);
    }
    /// <summary>La silhouette du Pokémon, trois fois plus grande, fondue dans le ciel.</summary>
    static void Echo(Canvas c, SpriteImage s, (int L, int T, int R, int B) b, int color)
    {
        const int k = 3; int x0 = Width / 2 - (b.L + b.R + 1) * k / 2, y0 = -b.T * k - 18;
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) { int sx = (int)Math.Floor((x - x0) / (double)k), sy = (int)Math.Floor((y - y0) / (double)k); if ((uint)sx < (uint)s.Width && (uint)sy < (uint)s.Height && s.Pixels[sy * s.Width + sx] != 0) c.Set(x, y, Blend(c.Get(x, y), color, .55)); }
    }

    static readonly int[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
    static void Scene(Canvas c, Theme t, Random r)
    {
        const int bands = 7; int horizon = Height - 18;
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) { double v = Math.Min(1, y / (double)horizon) * bands; int b = (int)v; if ((v - b) * 16 > Bayer[(y & 3) * 4 + (x & 3)] + .5) b++; c.Set(x, y, Blend(t.Top, t.Low, b / (double)bands)); }
        int light = Blend(t.Low, 0xFFFFFF, .35), dark = Blend(t.Top, t.Ground, .5);
        void Dots(int n, Action<int, int> put, int bottom = Height - 14) { for (int i = 0; i < n; i++) put(r.Next(Width), r.Next(bottom)); }
        void Cloud(int cx, int cy, int len, int color) { for (int k = 0; k < 3; k++) for (int x = 0; x < len - k * 8; x++) { c.Set(cx + k * 4 + x, cy - k * 2, color); c.Set(cx + k * 4 + x, cy - k * 2 + 1, color); } }
        void Peaks(int step, int high, int color) { int a = horizon - r.Next(high); for (int x = 0; x < Width; x += step) { int b = horizon - r.Next(high); for (int i = 0; i < step; i++) { int top = a + (b - a) * i / step; for (int y = top; y < Height; y++) c.Set(x + i, y, color); } a = b; } }
        void Sun(int cx, int cy, int s, int color) { for (int y = -s; y <= s; y++) for (int x = -s; x <= s; x++) if (x * x + y * y <= s * s) c.Set(cx + x, cy + y, color); }
        switch (t.Motif)
        {
            case Motif.Embers: Peaks(13, 26, dark); Dots(46, (x, y) => { c.Set(x, y, t.Spark); if (r.Next(3) == 0) { c.Set(x + 1, y, t.Spark); c.Set(x, y + 1, t.Spark); c.Set(x + 1, y + 1, t.Spark); } }); break;
            case Motif.Leaves: for (int x = 0; x < Width; x++) { int tooth = Math.Abs(x % 12 - 6); for (int y = horizon - 16 + tooth * 2 + x / 12 * 7 % 9; y < Height; y++) c.Set(x, y, dark); } Dots(34, (x, y) => { c.Set(x, y, t.Spark); c.Set(x + 1, y + 1, t.Spark); c.Set(x + 1, y, light); c.Set(x + 2, y + 1, light); }); break;
            case Motif.Clouds: for (int i = 0; i < 11; i++) Cloud(r.Next(-20, Width), 10 + i * 5, 22 + r.Next(40), i < 6 ? light : Blend(light, 0xFFFFFF, .5)); break;
            case Motif.Void: Dots(40, (x, y) => c.Set(x, y, Blend(t.Low, t.Spark, .6))); for (int i = 0; i < 6; i++) { int x0 = r.Next(-6, Width - 10), y0 = 8 + r.Next(46), n = 10 + r.Next(16); for (int k = 0; k < n / 2; k++) for (int x = k; x < n - k; x++) c.Set(x0 + x, y0 + k, k == 0 ? Blend(t.Low, t.Spark, .3) : dark); } break;
            case Motif.Dusk: Sun(Width / 2, horizon - 14, 27, Blend(t.Low, t.Spark, .6)); for (int i = 0; i < 6; i++) Cloud(r.Next(-20, Width), 14 + i * 8, 26 + r.Next(40), Blend(t.Top, t.Low, .3 + i * .06)); Peaks(17, 12, dark); break;
            case Motif.Storm: for (int i = 0; i < 5; i++) { int x = 8 + i * 34 + r.Next(14), y = 0; while (y < horizon) { int n = 4 + r.Next(7), s = r.Next(2) * 2 - 1; for (int k = 0; k < n; k++, y++) { x += k % 2 == 0 ? s : 0; c.Set(x, y, t.Spark); c.Set(x + 1, y, Blend(t.Low, t.Spark, .4)); } } } Peaks(11, 16, dark); break;
            case Motif.Snow: for (int i = 0; i < Width / 9 + 1; i++) { int n = 8 + r.Next(26); for (int k = 0; k < n; k++) for (int x = -(k * 5 / n); x <= k * 5 / n; x++) c.Set(i * 9 + x, horizon - n + k + 6, x < 0 ? Blend(t.Low, 0xFFFFFF, .45) : Blend(t.Top, t.Low, .6)); } Dots(60, (x, y) => c.Set(x, y, t.Spark)); break;
            case Motif.Waves: for (int k = 0; k < 6; k++) for (int x = 0; x < Width; x++) { int y = 26 + k * 8 + (int)Math.Round(3 * Math.Sin((x + k * 23) / (7.0 + k))); int col = Blend(t.Top, t.Low, k % 2 == 0 ? .75 : .45); for (int j = 0; j < 8; j++) c.Set(x, y + j, j == 0 ? light : col); } break;
            default: Sun(28 + r.Next(100), 18, 9, t.Spark); Peaks(21, 34, Blend(t.Top, t.Low, .45)); Peaks(29, 18, dark); break;
        }
        for (int y = Height - 11; y < Height; y++) for (int x = 0; x < Width; x++) c.Set(x, y, y == Height - 11 ? Blend(t.Ground, t.Low, .45) : (x * 5 + y * 11) % 23 == 0 ? Blend(t.Ground, t.Low, .25) : t.Ground);
    }

    /// <summary>Une cartouche de la bonne console, avec les initiales du jeu sur l'étiquette.</summary>
    static void Cartridge(Canvas c, GameEntry g, Theme t)
    {
        int shell = g.System switch { GameSystem.GameBoy => 0x9AA0AE, GameSystem.GameBoyColor => t.Low, GameSystem.GameBoyAdvance => 0x4B5068, _ => 0x2E313C }, edge = Blend(shell, 0xFFFFFF, .35), dark = Blend(shell, 0, .4); bool wide = g.System == GameSystem.GameBoyAdvance;
        int w = wide ? 78 : 58, h = wide ? 54 : 64, l = (Width - w) / 2, top = Height - 7 - h; c.Shadow(Width / 2, Height - 7, w / 2 + 3, 4);
        c.Box(l - 1, top - 1, l + w + 1, top + h + 1, 0x0B0E1A); c.Box(l, top, l + w, top + h, shell); c.Box(l, top, l + w, top + 2, edge); c.Box(l, top, l + 2, top + h, edge); c.Box(l + w - 2, top + 2, l + w, top + h, dark); c.Box(l + 2, top + h - 3, l + w, top + h, dark);
        for (int i = 0; i < 5; i++) c.Box(l + 8, top + 4 + i, l + w - 8, top + 5 + i, i % 2 == 0 ? dark : shell);
        int ll = l + 7, lt = top + 13, lr = l + w - 7, lb = top + h - 7; c.Box(ll - 1, lt - 1, lr + 1, lb + 1, 0x0B0E1A);
        for (int y = lt; y < lb; y++) for (int x = ll; x < lr; x++) c.Set(x, y, (x + y) / 6 % 2 == 0 ? t.Low : Blend(t.Low, t.Top, .22));
        var text = Initials(g.Title); int k = text.Length * 18 - 3 <= lr - ll - 6 ? 3 : 2, tw = text.Length * 6 * k - k, x0 = (ll + lr) / 2 - tw / 2, y0 = (lt + lb) / 2 - 7 * k / 2;
        foreach (var (dx, dy, col) in new[] { (1, 0, 0x0B0E1A), (0, 1, 0x0B0E1A), (-1, 0, 0x0B0E1A), (0, -1, 0x0B0E1A), (1, 2, 0x0B0E1A), (0, 0, 0xFFFFFF) })
            for (int i = 0; i < text.Length; i++) { var rows = Letters[text[i]]; for (int y = 0; y < 7; y++) for (int x = 0; x < 5; x++) if ((rows[y] >> 4 - x & 1) == 1) c.Box(x0 + i * 6 * k + x * k + dx, y0 + y * k + dy, x0 + i * 6 * k + x * k + k + dx, y0 + y * k + k + dy, col); }
    }
    internal static string Initials(string title)
    {
        var plain = new string([.. GameNames.Short(title).Normalize(System.Text.NormalizationForm.FormD).ToUpperInvariant().Select(c => Letters.ContainsKey(c) ? c : char.IsWhiteSpace(c) || char.IsPunctuation(c) ? ' ' : '\0').Where(c => c != '\0')]);
        var words = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries); return words.Length == 0 ? "?" : words.Length == 1 ? words[0][..Math.Min(3, words[0].Length)] : string.Concat(words.Take(3).Select(w => char.IsDigit(w[0]) ? w[..Math.Min(2, w.Length)] : w[..1]))[..Math.Min(3, words.Take(3).Sum(w => char.IsDigit(w[0]) ? Math.Min(2, w.Length) : 1))];
    }
    /// <summary>Lettres de 5 × 7, une ligne par nombre.</summary>
    static readonly Dictionary<char, int[]> Letters = new()
    {
        ['A'] = [14, 17, 17, 31, 17, 17, 17], ['B'] = [30, 17, 17, 30, 17, 17, 30], ['C'] = [14, 17, 16, 16, 16, 17, 14], ['D'] = [30, 17, 17, 17, 17, 17, 30], ['E'] = [31, 16, 16, 30, 16, 16, 31], ['F'] = [31, 16, 16, 30, 16, 16, 16],
        ['G'] = [14, 17, 16, 23, 17, 17, 15], ['H'] = [17, 17, 17, 31, 17, 17, 17], ['I'] = [14, 4, 4, 4, 4, 4, 14], ['J'] = [1, 1, 1, 1, 17, 17, 14], ['K'] = [17, 18, 20, 24, 20, 18, 17], ['L'] = [16, 16, 16, 16, 16, 16, 31],
        ['M'] = [17, 27, 21, 21, 17, 17, 17], ['N'] = [17, 25, 21, 19, 17, 17, 17], ['O'] = [14, 17, 17, 17, 17, 17, 14], ['P'] = [30, 17, 17, 30, 16, 16, 16], ['Q'] = [14, 17, 17, 17, 21, 18, 13], ['R'] = [30, 17, 17, 30, 20, 18, 17],
        ['S'] = [15, 16, 16, 14, 1, 1, 30], ['T'] = [31, 4, 4, 4, 4, 4, 4], ['U'] = [17, 17, 17, 17, 17, 17, 14], ['V'] = [17, 17, 17, 17, 17, 10, 4], ['W'] = [17, 17, 17, 21, 21, 27, 17], ['X'] = [17, 17, 10, 4, 10, 17, 17],
        ['Y'] = [17, 17, 10, 4, 4, 4, 4], ['Z'] = [31, 1, 2, 4, 8, 16, 31], ['0'] = [14, 17, 19, 21, 25, 17, 14], ['1'] = [4, 12, 4, 4, 4, 4, 14], ['2'] = [14, 17, 1, 6, 8, 16, 31], ['3'] = [30, 1, 1, 14, 1, 1, 30],
        ['4'] = [2, 6, 10, 18, 31, 2, 2], ['5'] = [31, 16, 30, 1, 1, 17, 14], ['6'] = [14, 16, 16, 30, 17, 17, 14], ['7'] = [31, 1, 2, 4, 8, 8, 8], ['8'] = [14, 17, 17, 14, 17, 17, 14], ['9'] = [14, 17, 17, 15, 1, 1, 14], ['?'] = [14, 17, 1, 2, 4, 0, 4],
    };

    static uint Hash(string s) { uint h = 2166136261; foreach (var c in s) h = (h ^ c) * 16777619; return h; }
    static int Blend(int a, int b, double k) { int F(int s) => (int)((a >> s & 255) * (1 - k) + (b >> s & 255) * k) << s; return F(16) | F(8) | F(0); }
    static int Hsv(double h, double s, double v) { int F(double n) { double k = (n + h / 60) % 6; return (int)(255 * (v - v * s * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1))))); } return F(5) << 16 | F(3) << 8 | F(1); }

    // ---- Affichage -----------------------------------------------------------------------------
    static readonly Dictionary<string, Task<BitmapSource?>> Ready = [];
    static readonly SemaphoreSlim Turn = new(2);
    static string FileOf(GameEntry g) => Path.Combine(AppState.DataDir, "Affiches", $"{g.Id}-{Version}.png");

    /// <summary>Une copie mélangée porte l'affiche du jeu dont elle vient.</summary>
    static GameEntry Face(GameEntry g) => g.BaseSha1 != null && AppState.Library.FirstOrDefault(x => x.Sha1 == g.BaseSha1) is { } o ? o : g;
    static Task<BitmapSource?> Load(GameEntry g)
    {
        lock (Ready) return Ready.TryGetValue(g.Id, out var t) && !(t.IsCompletedSuccessfully && t.Result == null) ? t : Ready[g.Id] = Task.Run(() => Make(g));
    }
    static async Task<BitmapSource?> Make(GameEntry g)
    {
        await Turn.WaitAsync().ConfigureAwait(false);
        try
        {
            var file = FileOf(g); if (Read(file) is { } kept) return Sharp(kept);
            // Fichier absent : l'affiche provisoire n'est pas retenue, la vraie viendra avec lui.
            bool there = File.Exists(g.RomPath); var art = Draw(g); if (!there) lock (Ready) Ready.Remove(g.Id); else try { AtomicWrite(file, art); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[affiche] " + e.Message); }
            return Sharp(art);
        }
        catch (Exception e) { AppState.Log("[affiche] " + e.Message); return null; }
        finally { Turn.Release(); }
    }
    static void AtomicWrite(string file, SpriteImage art) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); Core.Storage.AtomicFile.Write(file, Png.Encode(art.Pixels, art.Width, art.Height)); }
    static SpriteImage? Read(string file)
    {
        if (Ui.Load(file) is not { } b || b.PixelWidth != Width || b.PixelHeight != Height) return null;
        var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); var px = new int[Width * Height]; c.CopyPixels(px, Width * 4, 0); return new(Width, Height, px);
    }
    /// <summary>Agrandi trois fois en pixels nets : à l'écran, une taille qui ne tombe pas juste reste régulière.</summary>
    static BitmapSource Sharp(SpriteImage s)
    {
        const int k = 3; var px = new int[s.Width * k * s.Height * k]; for (int y = 0; y < s.Height * k; y++) for (int x = 0; x < s.Width * k; x++) px[y * s.Width * k + x] = s.Pixels[y / k * s.Width + x / k];
        var b = BitmapSource.Create(s.Width * k, s.Height * k, 96, 96, PixelFormats.Bgra32, null, px, s.Width * k * 4); b.Freeze(); return b;
    }
    /// <summary>L'affiche d'un jeu, à la taille de sa place. Elle arrive dès qu'elle est prête ; la page n'attend pas.</summary>
    public static FrameworkElement Show(GameEntry g)
    {
        g = Face(g); var t = ThemeOf(g); SolidColorBrush Tint(int c) { var b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }
        var image = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var host = new Grid { Background = Tint(t.Top), ClipToBounds = true }; host.Children.Add(image); var task = Load(g);
        if (task.IsCompletedSuccessfully) image.Source = task.Result; else _ = Fill(); return host;
        async Task Fill() { var b = await task; image.Source = b; }
    }
}
