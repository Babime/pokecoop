using System.Security.Cryptography;
using PokeCoop.Core.Emulation;
using PokeCoop.Pokemon.Gba;

namespace PokeCoop.Pokemon.Jeux;

public sealed partial class RadicalRed
{
    // tools/radical-red-gba/programme.c. Le programme initialise la boîte sur
    // la carte. Avant cela, aucune écriture du côté de PokeCoop.
    const uint Box = 0x0203FF40, Magic = 0x31525250, Repel = Box + 8;
    static bool Installed(IGameMemory memory) => memory.U32(Box) == Magic;

    public override byte[]? Prepare(byte[] rom, bool active)
    {
        if (rom.Length != 1 << 25 || !SHA1.HashData(rom).AsSpan().SequenceEqual(Convert.FromHexString(Sha1))) return null;
        return GbaProgram.Install(rom, GbaProgram.Load("jeux.radical-red-gba.bin"), 0x09FD0000, 0x2000, Magic, active);
    }

    public override string? RepelReason(CoreInfo core, bool hasCheats) =>
        core.Id is "mgba" or "gpsp" ? null : "Le Repousse de Radical Red demande mGBA ou gpSP.";

    public override void SyncRepel(LibretroCore core, bool enabled)
    {
        if (core.Prepared && Installed(core) && (core.U8(Repel) != 0) != enabled)
            core.W8(Repel, enabled ? (byte)1 : (byte)0);
    }

    public override byte[]? CleanSaveState(LibretroCore core, bool enabled)
    {
        if (!core.Prepared || !Installed(core) || core.U8(Repel) == 0) return core.SaveState();
        SyncRepel(core, false);
        try { return core.SaveState(); }
        finally { SyncRepel(core, enabled); }
    }
}
