namespace PokeCoop.Pokemon;

/// <summary>Pages de Poképédia. Un nom reçu par le réseau ne donne une adresse que s'il est exactement celui d'une espèce.</summary>
public static class Pokepedia
{
    static readonly Lazy<HashSet<string>> Names = new(() => { var l = new HashSet<string>(); for (int d = 1; GameData.Species(d) is { Length: > 0 } n; d++) l.Add(n); return l; });
    public static string? Url(string? species) => species != null && Names.Value.Contains(species) ? "https://www.pokepedia.fr/" + Uri.EscapeDataString(species.Replace(' ', '_')) : null;
}
