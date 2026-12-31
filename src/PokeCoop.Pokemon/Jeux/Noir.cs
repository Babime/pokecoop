using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Noir en français (IRBF v0), randomisé ou non. L'équipe, le lieu et les combats viennent du lecteur commun, <see cref="DsTracker"/>.</summary>
public sealed class Noir : GameSupport
{
    public override string Name => "Pokémon Noir";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.NintendoDS, GameCode: "IRBF", Revision: 0 };

    public override bool? FieldClear(IGameMemory memory) => NativeFieldOverlay.BlackIsClear(memory);
}
