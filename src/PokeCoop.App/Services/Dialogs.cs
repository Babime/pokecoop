using Microsoft.Win32;
namespace PokeCoop.App.Services;

/// <summary>Fenêtres Windows « ouvrir » et « enregistrer sous », remplaçables pour les essais automatiques.</summary>
public static class Dialogs
{
    public const string PresetFilter = "Preset PokeCoop|*" + GamePreset.Extension, AnyPreset = "Presets et réglages|*" + GamePreset.Extension + ";*.rnqs|" + PresetFilter + "|Réglages Universal Pokémon Randomizer|*.rnqs";
    public static Func<string, string, string?> Open = (title, filter) => { var d = new OpenFileDialog { Title = title, Filter = filter }; return d.ShowDialog(Views.MainWindow.Current) == true ? d.FileName : null; };
    /// <summary>Choix d'un dossier : titre, dossier ouvert au départ.</summary>
    public static Func<string, string, string?> Folder = (title, at) => { var d = new OpenFolderDialog { Title = title }; if (System.IO.Directory.Exists(at)) d.InitialDirectory = at; return d.ShowDialog(Views.MainWindow.Current) == true ? d.FolderName : null; };
    public static Func<string, string, string, string?> Save = (title, name, filter) => { var d = new SaveFileDialog { Title = title, FileName = PlaySession.Safe(name), Filter = filter, AddExtension = true }; return d.ShowDialog(Views.MainWindow.Current) == true ? d.FileName : null; };
}
