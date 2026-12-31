using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Gba;

namespace PokeCoop.Pokemon.Jeux;

static class KantoRepel
{
    const uint Mailbox = 0x0203FF40;
    const byte Enabled = 0xA7;
    const uint ProgramAddress = 0x08FFC000;
    const int ProgramOffset = 0xFFC000, Room = 0x1000;

    static string? Check(ReadOnlySpan<byte> rom)
    {
        if (rom.Length != 0x1000000 || rom[0xBC] != 0 || Crc32.Of(rom.Slice(0x3FAC0, 96)) != 0xDA060077
            || rom.Slice(ProgramOffset, Room).ContainsAnyExcept((byte)0xFF))
            return null;

        var code = rom.Slice(0xAC, 4);
        if (code.SequenceEqual("BPRF"u8) && Crc32.Of(rom.Slice(0x83130, 104)) == 0x9EFDAC6D)
            return "bprf";
        if (code.SequenceEqual("BPGF"u8) && Crc32.Of(rom.Slice(0x83104, 104)) == 0xCDC6F3ED)
            return "bpgf";
        return null;
    }

    public static bool Supports(RomIdentity identity)
    {
        using var image = new RomImage(identity.Path);
        return Check(image.At(0, 0x1000000)) != null;
    }

    public static byte[]? Prepare(byte[] rom) => Check(rom) is { } code
        ? GbaProgram.Install(rom, GbaProgram.Load($"jeux.kanto-repel-{code}.bin"), ProgramAddress, Room, 0x3150524B, true)
        : null;

    public static void Sync(LibretroCore core, bool enable)
    {
        if (!core.Prepared) return;
        byte value = enable && !core.NetActive ? Enabled : (byte)0;
        if (core.U8(Mailbox) != value)
            core.W8(Mailbox, value);
    }

    public static byte[]? CleanSaveState(LibretroCore core, bool enable)
    {
        Sync(core, false);
        try { return core.SaveState(); }
        finally { Sync(core, enable); }
    }
}
