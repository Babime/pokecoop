using PokeCoop.Core.Emulation;

namespace PokeCoop.Pokemon.Jeux;

/// <summary>Repousse permanent de Rouge Feu et Vert Feuille. Programme : tools/kanto-gba/repel.c.</summary>
static class KantoRepel
{
    const uint Mailbox = 0x0203FF40;
    const byte Enabled = 0xA7;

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
