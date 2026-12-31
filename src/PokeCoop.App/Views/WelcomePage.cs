using System.Windows;
using System.Windows.Controls;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Core.Net;
namespace PokeCoop.App.Views;

/// <summary>Premier lancement : où sont les ROM, qui joue, et c'est parti.</summary>
public sealed class WelcomePage : Page
{
    public override string Menu => "";
    public override string Hint => "Tout se change plus tard dans Réglages.";
    public override UIElement? Start => _start; Button? _start, _next; TextBox? _name; string _typed = AppState.Settings.PlayerName;

    public override void Refresh()
    {
        var s = AppState.Settings; int games = AppState.Games.Count(); var state = RomFolder.State; bool folder = s.RomFolder != "";
        var choose = Ui.Btn(folder ? "Changer de dossier" : "Choisir mon dossier de ROM", () => Library.ChooseFolder(), "PokeCoop lit ce dossier et ses sous-dossiers. Il n'y change rien.", folder ? "Card" : "Main", "dossier", 23); choose.Margin = new(0, 4, 0, 0);
        var said = state switch
        {
            FolderState.Reading => Ui.T(games == 0 ? "Lecture du dossier… " + RomFolder.Progress : $"{games} jeux trouvés, lecture en cours…", 19, Ui.Yellow),
            FolderState.Absent => Ui.T("Ce dossier est introuvable. Rebranche son disque, ou choisis-en un autre.", 19, Ui.Yellow, true),
            FolderState.Ready => Ui.T(games switch { 0 => "Aucun jeu dans ce dossier pour l'instant. Ceux que tu y mettras apparaîtront tout seuls.", 1 => "1 jeu trouvé !", _ => $"{games} jeux trouvés !" }, games == 0 ? 19 : 25, games == 0 ? Ui.Yellow : Ui.Good, true), _ => null,
        };
        var covers = new CardGrid(150, 190, 8); foreach (var g in AppState.Games.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).Take(9)) { var art = CoverArt.Show(g); art.Height = 82; covers.Children.Add(new Border { BorderBrush = Ui.Outline, BorderThickness = new(2), Child = art }.Name(g.Title)); }
        var left = Ui.Panel("1. Tes jeux", "jeux", Ui.G("Auto,*", "", Ui.V(10, Ui.T("Montre à PokeCoop le dossier où tu ranges tes ROM. Chaque jeu y aura sa carte, et ceux que tu ajouteras plus tard apparaîtront tout seuls.", 20, wrap: true), Ui.T("Game Boy, Game Boy Color, GBA et DS. PokeCoop ne fournit aucun jeu, et ne modifie jamais tes fichiers.", 17, Ui.Muted, true), choose, said).At(0), Ui.Scroll(covers).M(0, 10).At(1)), pad: new(16, 12, 16, 10));

        _name ??= Ui.Field(_typed, t => _typed = t, "16 caractères au plus.", 16); if (_name.Parent is Panel p) p.Children.Remove(_name); _name.Margin = new(0);
        var looks = new WrapPanel(); for (int k = 0; k < PixelArt.LookCount; k++) { int i = k; var b = Ui.Btn(Ui.Avatar(i, 3), () => { s.Look = i; Refresh(); }).Name($"Apparence {i + 1}"); b.Margin = new(4); if (s.Look == i) b.Tag = "on"; looks.Children.Add(b); }
        var right = Ui.Panel("2. Toi", "coeur", Ui.V(8, Ui.T("Ton nom, visible par les autres joueurs", 18, Ui.Muted), _name, Ui.T("Ton apparence", 18, Ui.Muted).M(0, 6), looks), pad: new(16, 12, 16, 10));
        _next = Ui.Btn(folder ? "Ouvrir ma bibliothèque" : "Continuer sans dossier", Done, folder ? "Tes jeux t'attendent." : "Tu pourras choisir ton dossier plus tard, ou ajouter tes ROM une par une.", folder ? "Main" : "Card", folder ? "jouer" : null, 25); _next.MinWidth = 330; _next.HorizontalAlignment = HorizontalAlignment.Center; _next.Margin = new(0, 10, 0, 0);
        _start = folder ? _next : choose;
        Content = Ui.G("Auto,*,Auto", "3*,2*", Ui.V(2, Ui.T("Bienvenue dans PokeCoop", 38), Ui.T("Tes jeux Pokémon, seul ou avec tes amis, où qu'ils soient.", 21, Ui.Yellow)).M(6, 0, 0, 10).At(0, 0, 1, 2), left.At(1, 0), right.M(12).At(1, 1), _next.At(2, 0, 1, 2));
    }
    void Done()
    {
        var s = AppState.Settings; s.PlayerName = Wire.CleanName(_typed, 16, s.PlayerName); s.Welcomed = true; AppState.SaveSettings(); MainWindow.Current.Home();
    }
}
