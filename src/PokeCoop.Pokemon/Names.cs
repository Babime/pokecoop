using PKHeX.Core;
namespace PokeCoop.Pokemon;

/// <summary>
/// Langue des noms affichés. Les données échangées et enregistrées restent en français, pour que deux joueurs qui ont choisi une langue
/// différente aient le même tableau : la traduction se fait au moment d'afficher. Un nom inconnu, celui d'un hack par exemple, ne change pas.
/// </summary>
public static class Names
{
    static volatile bool _english;
    public static bool English { get => _english; set => _english = value; }

    static readonly GameStrings Fr = GameInfo.GetStrings("fr"), En = GameInfo.GetStrings("en");
    static Lazy<Dictionary<string, string>> Map(Func<GameStrings, IEnumerable<string>> list) => new(() =>
    {
        var d = new Dictionary<string, string>(); foreach (var (fr, en) in list(Fr).Zip(list(En))) if (fr.Length > 0 && en.Length > 0) d.TryAdd(fr, en); return d;
    });
    static readonly Lazy<Dictionary<string, string>> SpeciesMap = Map(s => s.specieslist), TypeMap = Map(s => s.types), MoveMap = Map(s => s.movelist), AbilityMap = Map(s => s.abilitylist), NatureMap = Map(s => s.natures), ItemMap = Map(s => s.itemlist),
        PlaceMap = Map(s => from gen in new[] { 2, 3, 4, 5 } from b2w2 in gen == 5 ? new[] { true, false } : [true] from id in Enumerable.Range(0, 400) select GameData.Location(s, gen, id, b2w2));
    static string Of(Lazy<Dictionary<string, string>> map, string? fr) => fr is not { Length: > 0 } ? "" : English && map.Value.TryGetValue(fr, out var en) ? en : fr;

    public static string Species(string? fr) => Of(SpeciesMap, fr);
    public static string Type(string? fr) => Of(TypeMap, fr);
    public static string Types(IEnumerable<string> fr, string separator = " / ") => string.Join(separator, fr.Select(Type));
    public static string Place(string? fr) => Of(PlaceMap, fr);
    public static string Move(string? fr) => Of(MoveMap, fr);
    public static string Ability(string? fr) => Of(AbilityMap, fr);
    public static string Nature(string? fr) => Of(NatureMap, fr);
    public static string Item(string? fr) => Of(ItemMap, fr);
    /// <summary>Surnom, sauf si c'est juste le nom de l'espèce dans la langue du jeu.</summary>
    public static string Mon(string? nickname, string? species, ushort dex) =>
        nickname is not { Length: > 0 } || species is { Length: > 0 } && dex != 0 && GameData.DexFromName(nickname) == dex ? Species(species) : nickname;
}
