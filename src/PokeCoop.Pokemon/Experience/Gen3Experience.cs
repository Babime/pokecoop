using System.Buffers.Binary;
using System.Numerics;
using PokeCoop.Core.Emulation;
using PokeCoop.Pokemon.Gba;

namespace PokeCoop.Pokemon.Experience;

/// <summary>Battle experience in English and French Emerald (BPEE and BPEF v0), randomized or not. Program: tools/experience-gba.</summary>
public sealed class Gen3Experience : IGameExperience
{
    const uint Mailbox = 0x0203FFEC, BattleType = 0x02022FEC, Buffer = 0x02023064;
    const uint ControllerFlags = 0x02024068, ExpState = 0x02024490, Party = 0x020244EC;
    const uint Main = 0x030022C0, SaveBlock1 = 0x03005D8C, Tasks = 0x03005E00, ItemCallback = 0x03006328;
    const uint PartnerId = 0x02038BCE; const ushort PartnerPlayer = 0xC03;                  // tools/duo-gba/duo.c, ALLY_ID
    const uint Partner = 1u << 22, Link = (1u << 1) | (1u << 25), ProgramMagic = 0x32505850;
    const int SpeciesCount = 412, TaskSize = 40;
    internal const uint Place = 0x08FF8000; internal const int Room = 0x2000;
    public const string GameName = "Pokémon Émeraude";
    public const string Revision = "Pokémon Émeraude (française, randomisée ou non, ou anglaise d'origine)";
    // A synchronized game keeps the program out of the way: every player runs the untouched cartridge code.
    public const string StateRevision = "";
    string IGameExperience.GameName => GameName;
    string IGameExperience.StateRevision => StateRevision;
    int IGameExperience.ReadBadges(IGameMemory memory) => Badges(memory);
    void IGameExperience.Silence(IGameMemory memory) => Apply(memory, 0, 0);

    readonly byte[] _curves, _species;
    readonly uint _candy;

    internal Gen3Experience(ReadOnlySpan<byte> rom, EmeraldRom.Edition edition)
    {
        _curves = rom.Slice(edition.Growth, 8 * 101 * 4).ToArray();
        _species = rom.Slice(edition.Species, SpeciesCount * 28).ToArray();
        _candy = edition.RareCandy;
    }

    public static bool ValidShare(int share) => share is 0 or >= 50 and <= 100;
    public static int NormalizeShare(int share) => ValidShare(share) ? share : 0;

    /// <summary>Null when the game is another one, or was changed too much for its experience routines to be recognized.</summary>
    public static byte[]? Prepare(byte[] rom, bool active, out Gen3Experience? experience)
    {
        experience = null;
        if (EmeraldRom.Of(rom) is not { } edition)
            return null;
        var patched = GbaProgram.Install(rom, GbaProgram.Load($"experience.{edition.Code.ToLowerInvariant()}.bin"), Place, Room, ProgramMagic, active);
        if (patched != null)
            experience = new Gen3Experience(rom, edition);
        return patched;
    }

    public static int Badges(IGameMemory memory)
    {
        uint block = memory.U32(SaveBlock1);
        if (block is < 0x02000000 or > 0x02040000 - 0x3D88)
            return 0;
        return BitOperations.PopCount((uint)(memory.U16(block + 0x137C) >> 7) & 0xFF);
    }

    /// <summary>Reapply the session's rules before running a frame, including after loading an old state.</summary>
    public bool Apply(IGameMemory memory, int share, int cap)
    {
        cap = Math.Clamp(cap, 0, 100);
        Span<byte> config = stackalloc byte[4];
        bool mapped = memory.Read(SaveBlock1, config);
        uint options = (uint)(cap << 8) | (uint)NormalizeShare(share);
        BinaryPrimitives.WriteUInt32LittleEndian(config, mapped && options != 0 ? 0x58500000u | options : 0);
        if (!memory.Write(Mailbox, config))
            return false;
        if (!mapped)
            return false;
        if (memory.U32(ItemCallback) is >= Place and < Place + Room)
        {
            // Versions before 0.6.0 stored their own function here: a quick state taken in the party menu may still hold it.
            BinaryPrimitives.WriteUInt32LittleEndian(config, _candy);
            memory.Write(ItemCallback, config);
        }
        if (cap != 0 && (memory.U8(Main + 0x439) & 2) != 0 && (memory.U32(BattleType) & Link) == 0)
            LimitPending(memory, cap);
        return true;
    }

    void LimitPending(IGameMemory memory, int cap)
    {
        // An older quick state, or a lower room cap, can leave an award beyond the script hook.
        // Clamp the queued controller argument and pending animation tasks, never the party data.
        int slots = (memory.U32(BattleType) & Partner) != 0 && memory.U16(PartnerId) != PartnerPlayer ? 3 : 6;
        if (memory.U8(ExpState) == 4)
        {
            uint flags = memory.U32(ControllerFlags);
            for (int battler = 0; battler < 4; battler += 2)
            {
                uint command = Buffer + (uint)(battler * 512);
                if ((flags & (1u << battler)) != 0 && memory.U8(command) == 25)
                    LimitPendingAmount(memory, memory.U8(command + 1), slots, command + 2, cap);
            }
        }

        Span<byte> tasks = stackalloc byte[16 * TaskSize];
        if (!memory.Read(Tasks, tasks))
            return;
        for (int offset = 0; offset < tasks.Length; offset += TaskSize)
        {
            var task = tasks[offset..];
            if (task[4] != 0 && R32(task) is 0x080591B9 or 0x08059331 or 0x08059401)
                LimitPendingAmount(memory, R16(task[8..]), slots, Tasks + (uint)offset + 10, cap);
        }
    }

    void LimitPendingAmount(IGameMemory memory, int slot, int slots, uint address, int cap)
    {
        if (slot >= slots || memory.S16(address) is not (> 0 and var gain))
            return;
        Span<byte> mon = stackalloc byte[MonCodec.Gen3Size];
        Span<byte> data = stackalloc byte[48];
        if (!memory.Read(Party + (uint)(slot * mon.Length), mon) ||
            !MonCodec.TryDecodeGen3(mon, data, out bool plain) || plain)
            return;
        int species = R16(data);
        if (species is <= 0 or >= SpeciesCount || _species[species * 28 + 0x13] is not (< 8 and var growth))
            return;
        uint ceiling = R32(_curves.AsSpan((growth * 101 + cap) * 4));
        uint current = R32(data[4..]);
        uint allowed = mon[0x54] < cap && current < ceiling ? ceiling - current : 0;
        if (allowed < gain)
            memory.W16(address, (ushort)allowed);
    }

    static ushort R16(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16LittleEndian(data);
    static uint R32(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);
}
