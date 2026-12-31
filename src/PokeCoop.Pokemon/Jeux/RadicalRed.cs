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

    // Équipes des champions dans la cartouche, dresseurs 414 à 417, 420, 418, 419 et 74 (Clair), puis 438 pour la Ligue.
    // Même ordre que le plafond du jeu (090C226C), qui laisse au plus un niveau de marge à chaque étape.
    public override int[] LevelCaps { get; } = [14, 27, 34, 44, 58, 68, 76, 81, 85];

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

    /// <summary>
    /// Pas encore de combat à deux : CFRU remplace le moteur de combat de Rouge Feu, avec d'autres messages entre les deux jeux et des
    /// numéros d'espèces, d'attaques et d'objets plus grands. Le programme d'Émeraude et ses contrôles ne conviennent pas ; il en faut un à ce jeu.
    /// </summary>
    public override IDuoGame? Duo(RomIdentity rom, bool prepared) => null;
}
