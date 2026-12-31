using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Radical Red, hack de Rouge Feu anglais (BPRE, 32 Mo).</summary>
public sealed class RadicalRed : GameSupport
{
    public override string Name => "Pokémon Radical Red";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.GameBoyAdvance, GameCode: "BPRE", Revision: 0, Size: 0x2000000 };
}
