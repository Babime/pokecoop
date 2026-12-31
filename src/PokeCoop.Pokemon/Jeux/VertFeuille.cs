using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Vert Feuille en français (BPGF v0), randomisé ou non.</summary>
public sealed class VertFeuille : GameSupport
{
    public override string Name => "Pokémon Vert Feuille";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.GameBoyAdvance, GameCode: "BPGF", Revision: 0, Size: 0x1000000 };
}
