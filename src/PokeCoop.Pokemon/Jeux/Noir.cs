using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Voyage;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Noir en français (IRBF v0), randomisé ou non. L'équipe, le lieu et les combats viennent du lecteur commun, <see cref="DsTracker"/>.</summary>
public sealed class Noir : GameSupport
{
    public override string Name => "Pokémon Noir";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.NintendoDS, GameCode: "IRBF", Revision: 0 };

    public override bool? FieldClear(IGameMemory memory) => NativeFieldOverlay.BlackIsClear(memory);
    public override IMoveMenu Moves => MoveMenu.Gen5;
    public override ITravelGame? Travel(RomIdentity rom) => Matches(rom) ? VoyageGen5.Create(rom) : null;

    public override string? RepelReason(CoreInfo core, bool hasCheats) => PermanentRepel.Gen5Reason(core, hasCheats);
    public override void SyncRepel(LibretroCore core, bool enabled) => PermanentRepel.SyncGen5(core, enabled, PermanentRepel.Black);
    public override byte[]? CleanSaveState(LibretroCore core, bool enabled) => PermanentRepel.CleanSaveState(core, core.SaveState, PermanentRepel.Black);
}
