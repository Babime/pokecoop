using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Gba;
namespace PokeCoop.Pokemon.Voyage;

/// <summary>Les jeux où PokeCoop sait déplacer le joueur (Rassemblement, Unstuck).</summary>
public static class TravelGames
{
    /// <summary>Pourquoi les déplacements n'existent pas dans cette partie ; null : ils marchent.</summary>
    public static string? UnavailableReason(RomIdentity rom, bool sharedGame) =>
        sharedGame ? "Indisponible en partie partagée : il n'y a qu'un seul personnage." :
        Jeux.GameSupports.For(rom) is { } own ? own.Travel(rom) == null ? "Indisponible pour ce jeu." : null :
        !EmeraldRom.Is(rom) && !NativeFieldOverlay.IsBlack2(rom) ? $"Indisponible pour ce jeu ou cette version (pris en charge sur Noir 2 anglais, Noir français et {EmeraldRom.Names})." : null;

    /// <summary>Null si ce jeu ne sait pas faire, ou si ses cartes ne sont pas lisibles.</summary>
    public static ITravelGame? Create(RomIdentity rom) => Jeux.GameSupports.For(rom) is { } own ? own.Travel(rom) : (ITravelGame?)VoyageGen3.Create(rom) ?? VoyageGen5.Create(rom);
}
