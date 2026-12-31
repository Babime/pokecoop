using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.TousPokemon;
using PokeCoop.Pokemon.Voyage;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>
/// Noir 2 anglais avec les Pokémon de tous les jeux et le type Fée, copie fabriquée par <see cref="Noir2Etendu"/>. La carte, les menus et les dresseurs sont ceux de Noir 2 ;
/// les numéros d'espèces, les types et quelques fonctions du jeu ont changé. L'équipe, le lieu et les combats viennent du lecteur commun, <see cref="DsTracker"/>.
/// </summary>
public sealed class Noir2Tous : GameSupport
{
    /// <summary>Le même que Noir 2 : mêmes champions, donc mêmes limites de niveau.</summary>
    public override string Name => "Pokémon Noir 2";
    public override bool Matches(RomIdentity rom) => NativeFieldOverlay.IsBlack2(rom) && Noir2Copie.Is(rom.Path);

    public override bool? FieldClear(IGameMemory memory) => NativeFieldOverlay.Black2IsClear(memory);
    public override Func<ushort, SpriteImage?>? Icons(IGameMemory memory, string romPath) => SpeciesIcon.ReadGen5(memory, romPath);
    public override IMoveMenu Moves => MoveMenu.Gen5;
    public override ITravelGame? Travel(RomIdentity rom) => Matches(rom) ? VoyageGen5.Create(rom) : null;

    public override IDuoGame? Duo(RomIdentity rom, bool prepared) => Matches(rom) && Edition(rom.Path) is { } game ? new DuoGen5("noir2-tous-1-IREO", game) : null;
    /// <summary>Le programme de Noir 2 ; seuls les Pokémon, attaques et objets acceptés d'un ami changent.</summary>
    internal static DuoRam.Edition? Edition(string path) => Noir2Numeros.Of(path) is { } n ? DuoRam.Black2All with { Items = n.Items, Exists = n.Exists, Move = n.Move } : null;

    public override IGameExperience? Experience(bool prepared) => Gen5Experience.Create(Gen5Experience.Black2All);

    public override string? RepelReason(CoreInfo core, bool hasCheats) => PermanentRepel.Gen5Reason(core, hasCheats);
    public override void SyncRepel(LibretroCore core, bool enabled) => PermanentRepel.SyncGen5(core, enabled, PermanentRepel.Black2All);
    public override byte[]? CleanSaveState(LibretroCore core, bool enabled) => PermanentRepel.CleanSaveState(core, core.SaveState, PermanentRepel.Black2All);
}
