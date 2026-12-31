using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Voyage;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Noir en français (IRBF v0), randomisé ou non. L'équipe, le lieu et les combats viennent du lecteur commun, <see cref="DsTracker"/>.</summary>
public sealed class Noir : GameSupport
{
    public override string Name => "Pokémon Noir";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.NintendoDS, GameCode: "IRBF", Revision: 0 };

    public override bool? FieldClear(IGameMemory memory) => NativeFieldOverlay.BlackIsClear(memory);
    public override Func<ushort, SpriteImage?>? Icons(IGameMemory memory, string romPath) => SpeciesIcon.ReadGen5(memory, romPath);
    public override IMoveMenu Moves => MoveMenu.Gen5;
    public override ITravelGame? Travel(RomIdentity rom) => Matches(rom) ? VoyageGen5.Create(rom) : null;

    public override IDuoGame? Duo(RomIdentity rom, bool prepared) => Matches(rom) ? new DuoGen5("noir-1-IRBF", DuoRam.Black) : null;

    /// <summary>Posé en mémoire pendant la partie : <see cref="GameSupport.Prepare(byte[], bool)"/> n'a rien à faire. Les limites de niveau sont dans la table commune.</summary>
    public override IGameExperience? Experience(bool prepared) => Gen5Experience.Create("IRBF");

    public override string? RepelReason(CoreInfo core, bool hasCheats) => PermanentRepel.Gen5Reason(core, hasCheats);
    public override void SyncRepel(LibretroCore core, bool enabled) => PermanentRepel.SyncGen5(core, enabled, PermanentRepel.Black);
    public override byte[]? CleanSaveState(LibretroCore core, bool enabled) => PermanentRepel.CleanSaveState(core, core.SaveState, PermanentRepel.Black);
}
