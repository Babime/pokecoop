namespace PokeCoop.Core.Net;

/// <summary>
/// Choisit la vitesse que tout le salon peut tenir. Elle baisse vite, remonte lentement et avance par quarts :
/// un à-coup sur un PC ne fait pas varier la vitesse, et le son, chez tout le monde. Une remontée qui échoue fait attendre plus longtemps la suivante.
/// </summary>
sealed class SpeedBalance
{
    const double Step = 0.25, Margin = 0.95; const int Down = 2, Up = 6, Soon = 30, Longest = 120;
    int _low, _high, _wait = Up, _sinceUp = Soon; double _lowTo, _highTo;
    /// <summary>Plafond commun ; 0 : aucun.</summary>
    public double Limit { get; private set; }
    /// <summary>Le joueur dont le PC impose ce plafond.</summary>
    public int Slowest { get; private set; }

    public void Reset() { Set(0, 0); _wait = Up; _sinceUp = Soon; }
    /// <summary>Valeur reçue de l'hôte : si l'hôte part, le suivant continue à partir d'elle.</summary>
    public void Set(double limit, int slowest) { Limit = limit <= 0 ? 0 : Math.Clamp(limit, 1, 5); Slowest = Limit == 0 ? 0 : slowest; _low = _high = 0; }

    /// <returns>Vrai si le plafond a changé.</returns>
    public bool Next(double wanted, IEnumerable<(int Player, double Speed)> capacities)
    {
        double before = Limit;
        var known = capacities.Where(c => double.IsFinite(c.Speed) && c.Speed > 0).ToArray();
        if (wanted <= 1) { Reset(); return before != 0; }
        if (known.Length == 0) return false; _sinceUp++;
        var (player, speed) = known.MinBy(c => c.Speed);
        double now = Limit == 0 ? wanted : Math.Min(Limit, wanted), can = Math.Clamp(Math.Floor(speed * Margin / Step) * Step, 1, wanted);
        if (can < now) { _high = 0; _lowTo = _low++ == 0 ? can : Math.Max(_lowTo, can); if (_low >= Down) { now = _lowTo; _low = 0; Slowest = player; if (_sinceUp < Soon) _wait = Math.Min(_wait * 2, Longest); } }
        else if (can > now) { _low = 0; _highTo = _high++ == 0 ? can : Math.Min(_highTo, can); if (_high >= _wait) { now = Math.Min(_highTo, now + 2 * Step); _high = 0; _sinceUp = 0; } }
        else _low = _high = 0;
        Limit = now < wanted ? now : 0; if (Limit == 0) Slowest = 0;
        return Limit != before;
    }
}
