namespace PokeCoop.Core.Emulation;

/// <summary>
/// Combien d'images calculer sans les dessiner en accéléré. Une sur deux d'ordinaire ; davantage quand le PC ne tient pas la vitesse demandée,
/// pour perdre un peu de fluidité plutôt que de la vitesse. Toujours un nombre impair : ces jeux montrent une nouvelle image toutes les deux images.
/// </summary>
sealed class DrawBudget
{
    public const int Usual = 1, Most = 5; const double Short = 1.15, Ample = 1.6; const int FirstWait = 5, LongestWait = 120;
    int _calm, _wait = FirstWait, _sinceDrop = int.MaxValue;
    public int Skip { get; private set; } = Usual;

    /// <summary>À appeler après chaque seconde mesurée en accéléré.</summary>
    /// <param name="wanted">Vitesse demandée par le joueur ; 0 = sans limite.</param>
    public void Next(double wanted, SpeedReading r)
    {
        if (wanted < 2 || r.Capacity <= 0) return;
        if (_sinceDrop < int.MaxValue) _sinceDrop++;
        if (r.Capacity < wanted * Short)
        {
            // Redessiner davantage a échoué : attendre plus longtemps avant de retenter, sinon l'image changerait de fluidité sans arrêt.
            if (_sinceDrop <= 5) _wait = Math.Min(LongestWait, _wait * 2);
            _sinceDrop = int.MaxValue; _calm = 0; Skip = Math.Min(Most, Skip + 2); return;
        }
        if (Skip == Usual || r.Capacity < wanted * Ample) { _calm = 0; return; }
        if (++_calm < _wait) return;
        _calm = 0; _sinceDrop = 0; Skip -= 2;
    }

    /// <summary>Images dessinées à passer entre deux affichages : inutile d'en montrer beaucoup plus de 60 par seconde.</summary>
    public static int ShowEvery(double speed, int skip) => Math.Max(1, (int)(speed <= 0 ? 8 : speed) / (skip + 1));
}
