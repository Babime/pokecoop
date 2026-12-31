using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;

namespace PokeCoop.Pokemon.Jeux;

/// <summary>Fonctions communes à Rouge Feu et Vert Feuille en français, révision 0.</summary>
public abstract class KantoGba : GameSupport
{
    const uint Main = 0x03003040;
    const uint FieldLoop = 0x08056614;

    static readonly Gen3Map Addresses = Gen3Tracker.FrLg.Known with
    {
        Main = Main, Sb1Ptr = 0x03004F58, Sb2Ptr = 0x03004F5C, Camera = 0x03004FA0,
    };

    static bool HasFieldLoop(RomImage image) => image.Gba(FieldLoop, 12).SequenceEqual(
        new byte[] { 0x10, 0xB5, 0x09, 0x4C, 0x61, 0x68, 0x09, 0x48, 0x81, 0x42, 0x17, 0xD1 })
        && image.Gba32(FieldLoop + 0x28) == Main
        && image.Gba32(FieldLoop + 0x2C) == 0x08056695;

    public override IGameTracker? Tracker(IGameMemory memory, RomIdentity rom)
    {
        using var image = new RomImage(rom.Path);
        return HasFieldLoop(image)
            ? new Gen3Tracker(memory, Gen3Tracker.FrLg, Name, rom.Path, rom.Sha1, false, rom.GameCode, Addresses)
            : null;
    }
}
