using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.App.Controls;

/// <summary>Effet de mes attaques sur l'adversaire : une fiche à côté du jeu s'il y a la place, sinon un bandeau en haut.</summary>
public static class MatchupPanel
{
    public const double SideWidth = 226;
    public static string Label(double x) => "×" + x.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
    static Brush Color(double x) => x switch { 0 => Ui.Red, < 1 => Ui.Yellow, 1 => Brushes.White, _ => Ui.Good };

    public static FrameworkElement Build(Matchup m, bool side)
    {
        var foes = m.Foes.Select(f => (UIElement)Ui.H(8, Ui.T(f.SpeciesName, 19), Center(Ui.T(string.Join(" · ", f.Types), 15, Ui.Muted)))).ToArray(); bool named = m.Mine.Count > 1;
        var o = side ? Ui.V(1, foes) : Ui.H(22, foes); o.HorizontalAlignment = side ? HorizontalAlignment.Stretch : HorizontalAlignment.Center; var all = Ui.V(side ? 6 : 1, o);
        foreach (var mine in m.Mine)
        {
            var moves = mine.Moves.Select(x => side ? Ui.G("", "*,Auto", Ui.T(x.Name, 17).At(0, 0), Effects(x).At(0, 1)) : (FrameworkElement)Ui.H(7, Ui.T(x.Name, 17), Effects(x)));
            var name = named ? Ui.T(mine.SpeciesName, 15, Ui.Muted) : null; UIElement?[] l = [side ? name : name == null ? null : Center(name), .. moves];
            var row = side ? Ui.V(2, l) : Ui.H(18, l); if (!side) row.HorizontalAlignment = HorizontalAlignment.Center; all.Children.Add(row);
        }
        return new Border { Background = Ui.Hex("#D00B1226"), Padding = side ? new(12, 9, 12, 10) : new(14, 3, 14, 5), Width = side ? SideWidth : double.NaN, Child = all };
    }
    static FrameworkElement Center(FrameworkElement e) { e.VerticalAlignment = VerticalAlignment.Center; return e; }
    /// <summary>Un multiplicateur par adversaire, dans le même ordre que leurs noms.</summary>
    static FrameworkElement Effects(MatchupMove m) => m.Against == null ? Ui.T("–", 17, Ui.Muted) : Ui.H(6, [.. m.Against.Select(x => Ui.T(Label(x), 17, Color(x)))]);
}
