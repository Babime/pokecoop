using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Version Noire en français (IRBF v0), randomisée ou non.</summary>
public sealed class Noire : GameSupport
{
    public override string Name => "Pokémon Noir";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.NintendoDS, GameCode: "IRBF", Revision: 0 };
}
