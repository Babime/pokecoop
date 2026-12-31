using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Experience;

namespace PokeCoop.Pokemon.Jeux;

/// <summary>Fonctions communes à Rouge Feu et Vert Feuille en français, révision 0.</summary>
public abstract class KantoGba : GameSupport
{
    internal const uint Main = 0x03003040, SaveBlock1 = 0x03004F58, SaveBlock2 = 0x03004F5C;
    const uint FieldLoop = 0x08056614;
    const uint FieldScreen = 0x08056695;
    const uint FieldLocked = 0x03000F9C;
    const uint HelpOpen = 0x0203F177;

    static readonly Gen3Map Addresses = Gen3Tracker.FrLg.Known with
    {
        Main = Main, Sb1Ptr = SaveBlock1, Sb2Ptr = SaveBlock2, Camera = 0x03004FA0,
    };

    static bool HasFieldLoop(RomImage image) => image.Gba(FieldLoop, 12).SequenceEqual(
        new byte[] { 0x10, 0xB5, 0x09, 0x4C, 0x61, 0x68, 0x09, 0x48, 0x81, 0x42, 0x17, 0xD1 })
        && image.Gba32(FieldLoop + 0x28) == Main
        && image.Gba32(FieldLoop + 0x2C) == FieldScreen;

    public override IGameTracker? Tracker(IGameMemory memory, RomIdentity rom)
    {
        using var image = new RomImage(rom.Path);
        return HasFieldLoop(image)
            ? new Gen3Tracker(memory, Gen3Tracker.FrLg, Name, rom.Path, rom.Sha1, false, rom.GameCode, known: Addresses)
            : null;
    }

    public override bool? FieldClear(IGameMemory memory) => OnField(memory);

    /// <summary>Sur la carte, sans menu, dialogue ni aide L/R.</summary>
    internal static bool OnField(IGameMemory memory)
    {
        if (memory.U32(Main) != (FieldLoop | 1) || memory.U32(Main + 4) != FieldScreen)
            return false;

        Span<byte> value = stackalloc byte[1];
        return memory.Read(FieldLocked, value) && value[0] == 0
            && memory.Read(HelpOpen, value) && value[0] == 0;
    }

    public override IMoveMenu Moves { get; } = new KantoMoveMenu();

    public override int[] LevelCaps => [14, 21, 24, 29, 43, 43, 47, 50, 63];

    public override byte[]? Prepare(byte[] rom, bool active) => Prepare(rom, active, out _);

    public override byte[]? Prepare(byte[] rom, bool active, out IGameExperience? experience)
    {
        var copy = KantoRom.Prepare(rom, active, out var installed);
        experience = installed.Contains(KantoRom.Experience.Name) ? KantoExperience.Create(rom, Name) : null;
        return copy;
    }

    public override ITravelGame? Travel(RomIdentity rom) => KantoTravel.Create(rom);

    // Le combat de dresseur à deux est prévu pour une étape suivante.
    public override IDuoGame? Duo(RomIdentity rom, bool prepared) => null;

    public override WildZone? Wild(string romPath, string place, string slot, bool mixed) => KantoWild.Read(romPath, place, slot);

    public override Func<ushort, SpriteImage?> Icons(IGameMemory memory, string romPath) =>
        dex => SpeciesIcon.ReadGba(romPath, dex);

    public override string? RepelReason(RomIdentity rom, CoreInfo core, bool hasCheats)
    {
        if (hasCheats) return "Indisponible avec des codes de triche actifs.";
        if (core.Id is not ("mgba" or "gpsp")) return "Indisponible avec ce moteur.";
        return KantoRom.Supports(rom, KantoRom.Repel) ? null : "Indisponible sur cette copie du jeu.";
    }

    public override void SyncRepel(LibretroCore core, bool enabled) => KantoRepel.Sync(core, enabled);

    public override byte[]? CleanSaveState(LibretroCore core, bool enabled) => KantoRepel.CleanSaveState(core, enabled);
}
