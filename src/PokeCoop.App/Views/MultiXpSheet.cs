using System.Windows.Controls;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
namespace PokeCoop.App.Views;

/// <summary>Réglage de la part d'XP des équipiers en réserve, pour soi ou pour tout un salon.</summary>
static class MultiXpSheet
{
    /// <summary>Part choisie par l'hôte, telle qu'elle s'affiche. Une part inconnue vaut « chacun le sien ».</summary>
    public static string Describe(int share) => PlaySession.CommonShare(share) switch { null => "Chacun le sien", 0 => "Désactivé pour tous", { } s => $"{s} % pour tous" };

    /// <summary>Renvoie la part choisie, <see cref="PlaySession.OwnShare"/> pour « chacun le sien », ou null si rien n'est choisi.</summary>
    public static async Task<int?> Edit(string title, string text, int current, bool everyone)
    {
        int? chosen = null;
        var slider = new Slider { Minimum = 50, Maximum = 100, Value = Math.Max(50, current), IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 5 };
        var value = Ui.T($"{slider.Value:0} %", 22);
        slider.ValueChanged += (_, e) => value.Text = $"{e.NewValue:0} %";
        await MainWindow.Current.Sheet(title, close =>
        {
            Button Choice(string label, Func<int> share, string? style = null) => Ui.Btn(label, () => { chosen = share(); close(); }, null, style ?? "Card");
            var buttons = Ui.H(8, Choice("Appliquer", () => (int)slider.Value, "Main"), Choice("Désactiver", () => 0), everyone ? Choice("Chacun le sien", () => PlaySession.OwnShare) : null);
            return Ui.V(12, Ui.T(text, 19, wrap: true), value, slider, buttons);
        }, 600);
        return chosen;
    }
}
