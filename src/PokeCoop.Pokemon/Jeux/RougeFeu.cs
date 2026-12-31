using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Rouge Feu en français (BPRF v0), randomisé ou non.</summary>
public sealed class RougeFeu : GameSupport
{
    public override string Name => "Pokémon Rouge Feu";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.GameBoyAdvance, GameCode: "BPRF", Revision: 0, Size: 0x1000000 };
}
