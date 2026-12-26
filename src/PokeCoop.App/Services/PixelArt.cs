using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.App.Services;

/// <summary>Dessins originaux de PokeCoop, faits à la main ou calculés : aucune image des jeux n'est embarquée.</summary>
public static class PixelArt
{
    // K contour, C casquette, c casquette ombrée, S peau, s peau ombrée, E oeil, V veste, v veste ombrée, P pantalon, B chaussures, W blanc, H cheveux
    static readonly string[] Down = [
        "................", ".....KKKKKK.....", "....KCCCCCCK....", "...KCCCWWCCCK...", "...KCCCWWCCCK...", "..KcCCCCCCCCcK..", "..KKccccccccKK..", "..KHKSSSSSSKHK..",
        "..KHSSESSESSHK..", "..KHSSESSESSHK..", "...KSSSSSSSSK...", "....KKssssKK....", "...KVVWWWWVVK...", "..KVVVVWWVVVVK..", "..KSVVVVVVVVSK..", "..KSKVVVVVVKSK..", "...KKvvvvvvKK...", "....KPPPPPPK....", "....KPPKKPPK....", "....KBBK.KBBK...", "....KKKK.KKKK...", "................"];
    static readonly string[] Down2 = [
        "................", ".....KKKKKK.....", "....KCCCCCCK....", "...KCCCWWCCCK...", "...KCCCWWCCCK...", "..KcCCCCCCCCcK..", "..KKccccccccKK..", "..KHKSSSSSSKHK..",
        "..KHSSESSESSHK..", "..KHSSESSESSHK..", "...KSSSSSSSSK...", "....KKssssKK....", "...KVVWWWWVVK...", "..KVVVVWWVVVSK..", "..KVVVVVVVVVSK..", "..KSKVVVVVVKK...", "...KKvvvvvvK....", "....KPPPPPPK....", "....KPPKKBBK....", "....KBBK.KKK....", "....KKKK........", "................"];
    static readonly string[] Up = [
        "................", ".....KKKKKK.....", "....KCCCCCCK....", "...KCCCCCCCCK...", "...KCCCCCCCCK...", "..KcCCCCCCCCcK..", "..KccccccccccK..", "..KHHHHHHHHHHK..",
        "..KHHHHHHHHHHK..", "..KHHHHHHHHHHK..", "...KHHHHHHHHK...", "....KKHHHHKK....", "...KVVVVVVVVK...", "..KVVcccccVVVK..", "..KSVcCCCcVVSK..", "..KSKcCCCcVKSK..", "...KKcccccvKK...", "....KPPPPPPK....", "....KPPKKPPK....", "....KBBK.KBBK...", "....KKKK.KKKK...", "................"];
    static readonly string[] Up2 = [
        "................", ".....KKKKKK.....", "....KCCCCCCK....", "...KCCCCCCCCK...", "...KCCCCCCCCK...", "..KcCCCCCCCCcK..", "..KccccccccccK..", "..KHHHHHHHHHHK..",
        "..KHHHHHHHHHHK..", "..KHHHHHHHHHHK..", "...KHHHHHHHHK...", "....KKHHHHKK....", "...KVVVVVVVVK...", "..KSVcccccVVVK..", "..KSVcCCCcVVVK..", "...KKcCCCcVKSK..", "....KcccccvKK...", "....KPPPPPPK....", "....KBBKKPPK....", "....KKK.KBBK....", "........KKKK....", "................"];
    static readonly string[] Side = [
        "................", ".....KKKKKK.....", "....KCCCCCCK....", "...KWCCCCCCCK...", "..KKWCCCCCCCK...", ".KccccCCCCCCcK..", ".KKKKKKccccccK..", "...KSSSSHHHHHK..",
        "...KESSSSHHHHK..", "...KESSSSHHHHK..", "...KSSSSSSHHK...", "....KKssssKK....", "....KVVVVVVK....", "...KVVVVVVVcK...", "...KVVSVVVccK...", "...KVVSVVVccK...", "....KvvvvvKK....", "....KPPPPPK.....", "....KPPPPPK.....", "....KBBBBK......", "....KKKKKK......", "................"];
    static readonly string[] Side2 = [
        "................", ".....KKKKKK.....", "....KCCCCCCK....", "...KWCCCCCCCK...", "..KKWCCCCCCCK...", ".KccccCCCCCCcK..", ".KKKKKKccccccK..", "...KSSSSHHHHHK..",
        "...KESSSSHHHHK..", "...KESSSSHHHHK..", "...KSSSSSSHHK...", "....KKssssKK....", "....KVVVVVVK....", "...KVVVVVVVcK...", "...KSSVVVVccK...", "...KSVVVVVccK...", "....KvvvvvKK....", "....KPPPPPPK....", "...KPPPKKPPK....", "...KBBK..KBBK...", "...KKKK..KKKK...", "................"];

    static readonly (int C, int V, int P, int H)[] Looks =
    [
        (0xE5484D, 0x2F6FDE, 0x3A4A6B, 0x5B3A29), (0x3B82F6, 0xF2B632, 0x40516E, 0x2B2B33), (0x2FB565, 0xF4F4F4, 0x6B4A3A, 0xC98B3C), (0xF2B632, 0x7C4DDB, 0x2E3850, 0x8A4B2D),
        (0x9B5DE5, 0x2EC4B6, 0x3A3F5C, 0xE0C068), (0xF277A6, 0xF4F4F4, 0xB0406F, 0x6B3E2E), (0x30343F, 0xE5484D, 0x23262F, 0xD9D9E0), (0x2EC4B6, 0xFF8A3D, 0x2F4858, 0x3D2B1F),
    ];
    public static int LookCount => Looks.Length;
    static readonly Dictionary<int, SpriteImage[]> Cache = [];

    /// <summary>[direction * 2 + pas] : bas, haut, gauche, droite.</summary>
    public static SpriteImage[] Avatar(int look)
    {
        look = ((look % Looks.Length) + Looks.Length) % Looks.Length;
        lock (Cache)
        {
            if (Cache.TryGetValue(look, out var a)) return a;
            var (c, v, p, h) = Looks[look]; SpriteImage D(string[] m, bool flip) => Draw(m, flip, c, v, p, h);
            return Cache[look] = [D(Down, false), D(Down2, false), D(Up, false), D(Up2, false), D(Side, false), D(Side2, false), D(Side, true), D(Side2, true)];
        }
    }
    static int Dark(int c, double k = .72) => (int)((c >> 16 & 255) * k) << 16 | (int)((c >> 8 & 255) * k) << 8 | (int)((c & 255) * k);
    static SpriteImage Draw(string[] m, bool flip, int cap, int vest, int pants, int hair)
    {
        const int w = 16; var px = new int[w * m.Length];
        for (int y = 0; y < m.Length; y++) for (int x = 0; x < w; x++)
            {
                var ch = m[y][flip ? w - 1 - x : x]; if (ch == '.') continue;
                int c = ch switch { 'K' => 0x1E2230, 'C' => cap, 'c' => Dark(cap), 'S' => 0xF6CDA4, 's' => 0xD9A578, 'E' => 0x23283A, 'V' => vest, 'v' => Dark(vest), 'P' => pants, 'B' => 0x2A2D3A, 'W' => 0xFFFFFF, 'H' => hair, _ => 0xFF00FF };
                px[y * w + x] = unchecked((int)0xFF000000) | c;
            }
        return new(w, m.Length, px);
    }
    public static BitmapSource ToBitmap(SpriteImage s) { var b = BitmapSource.Create(s.Width, s.Height, 96, 96, PixelFormats.Bgra32, null, s.Pixels, s.Width * 4); b.Freeze(); return b; }

    /// <summary>Paysage de fond calculé : ciel, nuages, montagnes, forêt, prairie, selon l'heure réelle.</summary>
    public static BitmapSource Landscape(int w, int h, int seed, double hour)
    {
        var px = new int[w * h]; var r = new Random(seed); double night = hour is < 6 or > 21 ? 1 : hour < 8 ? (8 - hour) / 2 : hour > 19 ? (hour - 19) / 2 : 0; double dusk = Math.Max(0, 1 - Math.Abs(hour - 19) / 1.5) + Math.Max(0, 1 - Math.Abs(hour - 7) / 1.2); dusk = Math.Min(1, dusk);
        int Mix(int a, int b, double k) { k = Math.Clamp(k, 0, 1); int f(int s) => (int)((a >> s & 255) * (1 - k) + (b >> s & 255) * k) << s; return f(16) | f(8) | f(0); }
        int Tone(int c) => Mix(Mix(c, 0xE8804A, dusk * .28), 0x121A3E, night * .62);
        void Set(int x, int y, int c) { if ((uint)x < (uint)w && (uint)y < (uint)h) px[y * w + x] = unchecked((int)0xFF000000) | c; }
        int horizon = (int)(h * .62);
        for (int y = 0; y < h; y++) { int band = y * 14 / horizon; int c = Mix(Mix(Mix(0x3F8FEA, 0xBFE6FF, band / 14.0), 0xF7A65A, dusk * .5 * band / 14.0), 0x0E1538, night * .8); for (int x = 0; x < w; x++) Set(x, y, c); }
        if (night > .4) for (int i = 0; i < w * h / 700; i++) Set(r.Next(w), r.Next(horizon * 3 / 4), 0xDDE6FF);
        int sx = (int)(w * .82), sy = (int)(h * .17), sr = h / 13; for (int y = -sr; y <= sr; y++) for (int x = -sr; x <= sr; x++) if (x * x + y * y <= sr * sr) Set(sx + x, sy + y, night > .4 ? 0xF1F0DA : 0xFFF2B0);
        for (int i = 0; i < 6; i++) { int cx = r.Next(w), cy = (int)(h * (.08 + r.NextDouble() * .25)), len = 14 + r.Next(26); for (int k = 0; k < 3; k++) for (int x = 0; x < len - k * 7; x++) { Set(cx + k * 4 + x, cy - k * 2, Tone(0xFFFFFF)); Set(cx + k * 4 + x, cy - k * 2 + 1, Tone(k == 0 ? 0xD5E8F7 : 0xF4FAFF)); } }
        double[] Ridge(double rough, int step) { var p = new double[w + step + 1]; double v = 0; for (int x = 0; x < p.Length; x += step) p[x] = v = Math.Clamp(v + (r.NextDouble() - .5) * rough, -1, 1); for (int x = 0; x < w; x++) { int a = x / step * step; p[x] = x % step == 0 ? p[x] : p[a] + (p[Math.Min(a + step, p.Length - 1)] - p[a]) * (x - a) / step; } return p; }
        void Layer(double at, double amp, double rough, int step, int col, int cap, int capH) { var g = Ridge(rough, step); for (int x = 0; x < w; x++) { int top = (int)(h * at - g[x] * h * amp); for (int y = top; y < h; y++) Set(x, y, Tone(y - top < capH + (x * 7 % 5) ? cap : col)); } }
        Layer(.46, .13, 1.1, 22, 0x7D93B8, 0xF3F8FF, h / 22); Layer(.55, .07, .9, 16, 0x5C7DA0, 0x6B8DAF, 3);
        var trees = Ridge(.6, 9); for (int x = 0; x < w; x++) { int tooth = Math.Abs(x % 8 - 4); int top = (int)(h * .6 - trees[x] * h * .02) + tooth * 2; for (int y = top; y < h; y++) Set(x, y, Tone(tooth < 2 && y < top + 4 ? 0x3F8E5B : 0x2C6E49)); }
        Layer(.70, .025, .5, 30, 0x5CBB5A, 0x8ADB6C, 2); Layer(.84, .02, .5, 26, 0x46A24C, 0x72C95D, 2);
        for (int i = 0; i < w / 3; i++) { int x = r.Next(w), y = (int)(h * (.74 + r.NextDouble() * .25)); int c = Tone(r.Next(8) == 0 ? (r.Next(2) == 0 ? 0xF7D94C : 0xF28AB2) : 0x357F42); Set(x, y, c); Set(x + 1, y, c); if (c != 0) Set(x, y - 1, c); }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4); b.Freeze(); return b;
    }
}
