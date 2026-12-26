using Microsoft.Win32;
namespace PokeCoop.App.Services;

/// <summary>Fenêtres Windows « ouvrir » et « enregistrer sous », remplaçables pour les essais automatiques.</summary>
public static class Dialogs
{
    public const string PresetFilter = "Preset PokeCoop|*" + GamePreset.Extension, AnyPreset = "Presets et réglages|*" + GamePreset.Extension + ";*.rnqs|" + PresetFilter + "|Réglages Universal Pokémon Randomizer|*.rnqs";
    public static Func<string, string, string?> Open = (title, filter) => { var d = new OpenFileDialog { Title = title, Filter = filter }; return d.ShowDialog(Views.MainWindow.Current) == true ? d.FileName : null; };
    public static Func<string, string, string, string?> Save = (title, name, filter) => { var d = new SaveFileDialog { Title = title, FileName = PlaySession.Safe(name), Filter = filter, AddExtension = true }; return d.ShowDialog(Views.MainWindow.Current) == true ? d.FileName : null; };
}
