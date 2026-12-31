using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Pokémon Radical Red, hack de Rouge Feu anglais (BPRE, 32 Mo).</summary>
public sealed partial class RadicalRed : GameSupport
{
    public override string Name => "Pokémon Radical Red";
    public override bool Matches(RomIdentity rom) => rom is { System: GameSystem.GameBoyAdvance, GameCode: "BPRE", Revision: 0, Size: 0x2000000 }
        && (string.IsNullOrEmpty(rom.Sha1) || Known(rom));

    const string Sha1 = "964f951a0fdaf209e4ea1344883ef0d557bb3a80";
    static bool Known(RomIdentity rom) => string.Equals(rom.Sha1, Sha1, StringComparison.OrdinalIgnoreCase);
    const int SpeciesCount = 1375;

    // SpeciesToNationalPokedexNum (08043298) lit cette table, même pour les formes
    // et les noms abrégés. Chillet réutilise le numéro de Fouinar.
    internal static ushort National(RomImage image, ushort species) =>
        species is > 0 and < SpeciesCount && image.U16(0x18218F0 + (species - 1) * 2) is > 0 and <= 1025 and var dex ? dex : (ushort)0;

    public override IGameTracker? Tracker(IGameMemory memory, RomIdentity rom) => Known(rom)
        ? new Gen3Tracker(memory, Gen3Tracker.FrLg, Name, rom.Path, rom.Sha1, false, rom.GameCode, National, image => new Rules(image))
        : null;

    public override bool? FieldClear(IGameMemory memory) =>
        memory.U32(0x030030F0) == 0x08056535 && memory.U32(0x030030F4) == 0x080565B5
        && NativeFieldOverlay.EmeraldIsClear(memory, 0x03000F9C) // sLockFieldControls
        && memory.U8(0x03000EA8) != 0 && (memory.U8(0x02037ABF) & 0x80) == 0;
}
