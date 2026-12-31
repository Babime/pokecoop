using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Platine en anglais (CPUE, révision 1), randomisé ou non.</summary>
public sealed class Platine : GameSupport
{
    public override string Name => "Pokémon Platine";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.NintendoDS, GameCode: "CPUE", Revision: 1 };
}
