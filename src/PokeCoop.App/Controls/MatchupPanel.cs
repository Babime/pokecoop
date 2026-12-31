using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon;
namespace PokeCoop.App.Controls;

/// <summary>Étiquette colorée d'un type de Pokémon.</summary>
public static class TypeTag
{
    static readonly Dictionary<string, Brush> Colors = new()
    {
        ["Normal"] = Ui.Hex("#8A8A78"), ["Feu"] = Ui.Hex("#D8632E"), ["Eau"] = Ui.Hex("#3F7FDB"), ["Plante"] = Ui.Hex("#4FA046"), ["Électrik"] = Ui.Hex("#C9A21A"), ["Glace"] = Ui.Hex("#55AFAF"),
        ["Combat"] = Ui.Hex("#A53A2C"), ["Poison"] = Ui.Hex("#8A3F96"), ["Sol"] = Ui.Hex("#A98540"), ["Vol"] = Ui.Hex("#7A7FD0"), ["Psy"] = Ui.Hex("#CC4A78"), ["Insecte"] = Ui.Hex("#7F9220"),
        ["Roche"] = Ui.Hex("#8F7F35"), ["Spectre"] = Ui.Hex("#5E4A84"), ["Dragon"] = Ui.Hex("#5A34C4"), ["Ténèbres"] = Ui.Hex("#4F4038"), ["Acier"] = Ui.Hex("#7D7D98"), ["Fée"] = Ui.Hex("#C9709F"),
    };
    static readonly Brush Other = Ui.Hex("#4A5878");
    /// <param name="type">Nom français du type.</param>
    public static Brush Color(string? type) => type != null && Colors.TryGetValue(type, out var b) ? b : Other;
    public static FrameworkElement Build(string type) => new Border { Background = Color(type), BorderBrush = Ui.Outline, BorderThickness = new(1), CornerRadius = new(3), Padding = new(5, 0, 5, 1), Margin = new(0, 0, 3, 3), Child = Ui.T(Names.Type(type), 14) };
}

/// <summary>Ce que le joueur veut voir en combat. Moves : ses attaques, quand elles ne sont pas déjà notées sur les boutons du jeu.</summary>
public readonly record struct FoeSheet(bool Moves, bool Types, bool Taken, bool Stats, bool Evolutions)
{
    public bool Foe => Types || Taken || Stats || Evolutions;
}

/// <summary>Fiche de l'adversaire et effet de mes attaques : à côté du jeu s'il y a la place, sinon un bandeau en haut.</summary>
public static class MatchupPanel
{
    public const double SideWidth = 226;
    static readonly string[] StatNames = ["PV", "Attaque", "Défense", "Att. Spé.", "Déf. Spé.", "Vitesse"], ShortStats = ["PV", "Att", "Déf", "AttS", "DéfS", "Vit"];
    public static string Label(double x) => "×" + x.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
    public static Brush Color(double x) => x switch { 0 => Ui.Red, < 1 => Ui.Yellow, 1 => Brushes.White, _ => Ui.Good };

    /// <param name="icon">Portrait d'une espèce, ou null.</param>
    public static FrameworkElement? Build(Matchup m, bool side, FoeSheet show, Func<ushort, FrameworkElement?> icon)
    {
        if (!show.Foe && !show.Moves) return null;
        var foes = m.Foes.Select(f => side ? Card(f, show, icon(f.Dex)) : Line(f, show)).ToArray(); var all = Ui.V(side ? 9 : 2, foes); if (!side) all.HorizontalAlignment = HorizontalAlignment.Center;
        if (show.Moves) foreach (var mine in m.Mine)
        {
            var moves = mine.Moves.Select(x => side ? Ui.G("", "*,Auto", Ui.T(x.Name, 17).At(0, 0), Effects(x).At(0, 1)) : (FrameworkElement)Ui.H(7, Ui.T(x.Name, 17), Effects(x)));
            var name = m.Mine.Count > 1 ? Ui.T(Names.Species(mine.SpeciesName), 15, Ui.Muted) : null; UIElement?[] l = [side ? name : name == null ? null : Center(name), .. moves];
            var row = side ? Ui.V(2, l) : Ui.H(18, l); if (!side) row.HorizontalAlignment = HorizontalAlignment.Center; all.Children.Add(row);
        }
        return new Border { Background = Ui.Hex("#D00B1226"), Padding = side ? new(12, 9, 12, 10) : new(14, 3, 14, 5), Width = side ? SideWidth : double.NaN, Child = all };
    }

    static FrameworkElement Card(MatchupFoe f, FoeSheet show, FrameworkElement? picture)
    {
        var name = new Viewbox { Child = Ui.T(Names.Species(f.SpeciesName), 20), StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, MaxHeight = 24 };
        var title = Ui.V(2, name, show.Types ? Tags(f.Types) : null); title.VerticalAlignment = VerticalAlignment.Center;
        var o = Ui.V(4, picture == null ? title : Ui.G("", "Auto,*", picture.At(0, 0), title.M(8).At(0, 1)));
        if (show.Taken) foreach (var g in f.Taken.GroupBy(t => t.Times)) o.Children.Add(Ui.G("", "42,*", Ui.T(Label(g.Key), 16, Harm(g.Key)).At(0, 0), Tags(g.Select(t => t.Type)).At(0, 1)));
        if (show.Stats && f.BaseStats is { Length: 6 } stats)
        {
            var grid = Ui.V(0); for (int i = 0; i < 6; i++) grid.Children.Add(Ui.G("", "64,32,*", Ui.T(StatNames[i], 15, Ui.Muted).At(0, 0), Ui.T(stats[i].ToString(), 15).At(0, 1), Bar(stats[i]).At(0, 2)));
            o.Children.Add(Ui.T("STATS DE BASE", 13, Ui.Muted).M(0, 4)); o.Children.Add(grid);
        }
        if (show.Evolutions && f.Evolutions is { } evolutions)
        {
            if (evolutions.Count == 0) o.Children.Add(Ui.T("N'évolue pas.", 15, Ui.Muted)); else { o.Children.Add(Ui.T("ÉVOLUE EN", 13, Ui.Muted).M(0, 4)); foreach (var e in evolutions) o.Children.Add(Ui.T($"{Names.Species(e.SpeciesName)} : {e.How}", 15, wrap: true)); }
        }
        return o;
    }
    static FrameworkElement Line(MatchupFoe f, FoeSheet show)
    {
        var parts = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 620 }; void Add(FrameworkElement e) => parts.Children.Add(Center(e));
        Add(Ui.T(Names.Species(f.SpeciesName), 19).M(0, 0, 8)); if (show.Types) foreach (var t in f.Types) Add(TypeTag.Build(t));
        if (show.Taken) foreach (var g in f.Taken.GroupBy(t => t.Times)) Add(Ui.H(4, [Center(Ui.T(Label(g.Key), 16, Harm(g.Key))), .. g.Select(t => Center(TypeTag.Build(t.Type)))]).M(10));
        var more = new List<string>(); if (show.Stats && f.BaseStats is { Length: 6 } s) more.Add(string.Join("  ", s.Select((x, i) => $"{ShortStats[i]} {x}")));
        if (show.Evolutions && f.Evolutions is { } l) more.Add(l.Count == 0 ? "N'évolue pas" : "Évolue en " + string.Join(", ", l.Select(e => $"{Names.Species(e.SpeciesName)} ({e.How})")));
        var text = more.Count == 0 ? null : Ui.T(string.Join("  ·  ", more), 15, Ui.Muted, true); if (text != null) { text.HorizontalAlignment = HorizontalAlignment.Center; text.MaxWidth = 620; }
        return Ui.V(0, parts, text);
    }
    /// <summary>Vert quand l'adversaire craint ce type, rouge quand il n'en souffre pas.</summary>
    static Brush Harm(double times) => Color(times);
    static WrapPanel Tags(IEnumerable<string> types) { var w = new WrapPanel(); foreach (var t in types) w.Children.Add(TypeTag.Build(t)); return w; }
    static FrameworkElement Bar(int stat) => new Border { Height = 7, Width = Math.Max(3, Math.Min(stat, 180) / 180.0 * 100), Background = stat < 60 ? Ui.Red : stat < 90 ? Ui.Yellow : Ui.Good, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    static FrameworkElement Center(FrameworkElement e) { e.VerticalAlignment = VerticalAlignment.Center; return e; }
    /// <summary>Un multiplicateur par adversaire, dans le même ordre que leurs noms.</summary>
    static FrameworkElement Effects(MatchupMove m) => Ui.H(6, [m.Physical is { } p ? Center(Ui.T(Category(p), 14, CategoryColor(p))) : null, .. m.Against == null ? [Ui.T("–", 17, Ui.Muted)] : m.Against.Select(x => Ui.T(Label(x), 17, Color(x)))]);
    /// <summary>Catégories modernes : physique ou spéciale, en trois lettres.</summary>
    public static string Category(bool physical) => physical ? "PHY" : "SPÉ";
    public static Brush CategoryColor(bool physical) => physical ? Orange : Blue;
    static readonly Brush Orange = Ui.Hex("#FFB070"), Blue = Ui.Hex("#8FC4FF");
}

/// <summary>Multiplicateur posé sur chaque bouton d'attaque du jeu, à la taille de la fenêtre pour rester lisible.</summary>
public sealed class MoveLayer(GameScreen screen) : FrameworkElement
{
    IReadOnlyList<MatchupMove>? _moves; Rect _at; bool _gba;
    /// <summary>Menu propre à ce jeu ; null : celui de sa console.</summary>
    public PokeCoop.Pokemon.Jeux.IMoveMenu? Own { get; set; }
    static readonly Typeface Face = new(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal); static readonly Brush Back = Ui.Hex("#F00B1226");
    /// <param name="moves">Attaques dans l'ordre des boutons ; null pour ne rien montrer.</param>
    /// <param name="buttons">Boutons vus à l'écran : il en faut un par attaque, sinon ce n'est pas encore le bon menu.</param>
    /// <param name="gba">Le menu est en bas de l'écran unique, et non sur l'écran tactile.</param>
    public void Show(IReadOnlyList<MatchupMove>? moves, int buttons, bool gba)
    {
        if (moves != null && (moves.Count == 0 || buttons != (1 << moves.Count) - 1)) moves = null; var at = moves == null ? default : gba ? screen.Top : screen.Bottom;
        if (ReferenceEquals(moves, _moves) && at == _at) return; _moves = moves; _at = at; _gba = gba; InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if (_moves == null || _at.IsEmpty || _at.Width < 80) return; double k = _at.Width / (_gba ? MoveMenu.GbaWidth : MoveMenu.Width);
        for (int i = 0; i < _moves.Count; i++)
        {
            var against = _moves[i].Against ?? []; var physical = _moves[i].Physical; if (against.Length == 0 && physical == null) continue; var (right, middle, text) = Own?.Tag(i) ?? MoveMenu.Tag(_gba, i); double size = Math.Max(13, text * k);
            FormattedText Write(string t, Brush color, double size) => new(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, color, null, TextFormattingMode.Display, 1);
            var texts = against.Select(a => Write(MatchupPanel.Label(a), MatchupPanel.Color(a), size)).ToList(); if (physical is { } kind) texts.Insert(0, Write(MatchupPanel.Category(kind), MatchupPanel.CategoryColor(kind), Math.Max(11, size * 0.7)));
            double gap = (_gba ? 2 : 4) * k, pad = (_gba ? 1.5 : 4) * k, width = texts.Sum(t => t.Width) + gap * (texts.Count - 1) + pad * 2, height = texts.Max(t => t.Height); var r = new Rect(_at.X + right * k - width, _at.Y + middle * k - height / 2, width, height);
            dc.DrawRoundedRectangle(Back, new Pen(against.Length > 0 ? MatchupPanel.Color(against.Max()) : Ui.Muted, Math.Max(1, _gba ? k / 2 : k)), r, 2 * k, 2 * k); double left = r.X + pad; foreach (var t in texts) { dc.DrawText(t, new(left, r.Y + (height - t.Height) / 2)); left += t.Width + gap; }
        }
    }
}
