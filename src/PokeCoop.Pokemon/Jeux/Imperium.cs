using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Emerald Imperium v1.2, hack d'Émeraude anglaise (BPEE, 32 Mo).</summary>
public sealed class Imperium : GameSupport
{
    public override string Name => "Pokémon Emerald Imperium";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.GameBoyAdvance, GameCode: "BPEE", Revision: 0, Size: 0x2000000 };
}
