using PokeCoop.Core.Emulation;
namespace PokeCoop.App.Services;

/// <summary>Auto-clic : une touche tenue devient une suite d'appuis. Le rythme se compte en images du jeu, donc il suit la vitesse.</summary>
public sealed class RapidFire
{
    /// <summary>Quatre images : assez pour un jeu DS qui ne lit les boutons qu'une image sur deux.</summary>
    public const int Press = 4, Release = 4;
    PadButtons _held; int _frame;
    /// <summary>Une image du jeu vient de passer.</summary>
    public void Tick() => _frame++;
    /// <summary>Boutons à enfoncer pour l'image en cours. L'appui part dès que la touche est tenue ; relire la même image ne change rien.</summary>
    public PadButtons Next(PadButtons held)
    {
        if (_held == 0) _frame = 0;
        _held = held; return _frame % (Press + Release) < Press ? held : 0;
    }
    /// <summary>Rafales demandées par la manette. used : boutons physiques qu'elles réservent, tenus ou non.</summary>
    public static PadButtons Pressed(PadButtons raw, IReadOnlyDictionary<PadButtons, PadButtons> rapid, out PadButtons used)
    {
        PadButtons b = used = 0; foreach (var (f, p) in rapid) { used |= p; if ((raw & p) != 0) b |= f; }
        return b;
    }
}

/// <summary>Attend un bouton de manette : d'abord tout relâché, puis le premier appui. Les clics de stick ouvrent le menu et ne comptent pas.</summary>
public sealed class PadCapture
{
    bool _ready;
    public PadButtons? Feed(PadButtons raw)
    {
        raw &= ~(PadButtons.L3 | PadButtons.R3);
        if (raw == 0) { _ready = true; return null; }
        return _ready ? (PadButtons)((int)raw & -(int)raw) : null;
    }
}
