namespace PokeCoop.Core.Net;

/// <summary>Place de chaque joueur dans le tableau des liens : l'hôte, puis les autres dans l'ordre de leur première arrivée. Elle ne change plus de toute la course.</summary>
public static class Seats
{
    public const int Max = 32;
    public static string[] Clean(IEnumerable<string>? seats) => [.. (seats ?? []).Where(Valid).Distinct().Take(Max)];
    /// <summary>Un salon qui ouvre garde l'ordre déjà connu de la course ; une course neuve commence par son hôte.</summary>
    public static string[] Open(string host, IEnumerable<string>? known) => Add(Clean(known), [host]);
    /// <summary>Les arrivants se placent à la suite.</summary>
    public static string[] Add(string[] seats, IEnumerable<string> arrivals) => Clean(seats.Concat(arrivals));
    /// <summary>Ordre d'affichage. Un joueur sans place (salon d'une version plus ancienne) vient après : l'hôte d'abord, puis l'ordre d'arrivée, puis les absents.</summary>
    public static string[] Order(IEnumerable<string>? seats, IEnumerable<string> players, IReadOnlyList<Member> members, int host)
    {
        var known = Clean(seats); int Rank(string p) => Array.IndexOf(known, p) is >= 0 and var i ? i : Max;
        int Arrival(string p) => members.FirstOrDefault(m => m.PlayerId == p) is { } m ? m.Id == host ? -1 : m.Id : int.MaxValue;
        return [.. players.Distinct().OrderBy(Rank).ThenBy(Arrival).ThenBy(p => p, StringComparer.Ordinal)];
    }
    static bool Valid(string? id) => id is { Length: > 0 and <= 64 };
}
