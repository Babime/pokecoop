using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Or HeartGold en français (IPKF v0), randomisé ou non.</summary>
public sealed class HeartGold : GameSupport
{
    public override string Name => "Pokémon Or HeartGold";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.NintendoDS, GameCode: "IPKF", Revision: 0 };
}
