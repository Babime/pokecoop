using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using PokeCoop.Core.Emulation;

namespace PokeCoop.Pokemon.Experience;

/// <summary>Battle experience in the original English Emerald cartridge (BPEE v0).</summary>
public sealed class Gen3Experience : IGameExperience
{
    const uint Mailbox = 0x0203FFEC, BattleType = 0x02022FEC, Buffer = 0x02023064;
    const uint ControllerFlags = 0x02024068, ExpState = 0x02024490, Party = 0x020244EC;
    const uint Main = 0x030022C0, SaveBlock1 = 0x03005D8C, Tasks = 0x03005E00, ItemCallback = 0x03006328;
    const uint Partner = 1u << 22, Link = (1u << 1) | (1u << 25);
    const int GrowthTable = 0x31F72C, SpeciesTable = 0x3203CC, SpeciesCount = 412;
    const int Place = 0xFF8000, Dispatch = 0x31BD10 + 0x23 * 4, CandyUse = 0x0FDF2C, CandyUseSize = 0x1C;
    const uint Original = 0x0804A32D, CandyOriginal = 0x081B7405, ProgramMagic = 0x31505850;
    const int Size = 0x1000000, TaskSize = 40;
    const string ExpectedSha1 = "F3AE088181BF583E55DAF962A92BB46F4F1D07B7";
    public const string GameName = "Pokémon Émeraude";
    public const string Revision = "Pokémon Émeraude (USA/Europe, BPEE v0)";
    // Included in the synchronized-state handshake when the same inert patch is loaded there.
    public const string StateRevision = "/xp1";
    string IGameExperience.GameName => GameName;
    string IGameExperience.StateRevision => StateRevision;
    int IGameExperience.ReadBadges(IGameMemory memory) => Badges(memory);
    void IGameExperience.Silence(IGameMemory memory) => Apply(memory, 0, 0);

    readonly byte[] _curves, _species;
    readonly uint _candyHook;

    internal Gen3Experience(ReadOnlySpan<byte> rom, uint candyHook)
    {
        _curves = rom.Slice(GrowthTable, 8 * 101 * 4).ToArray();
        _species = rom.Slice(SpeciesTable, SpeciesCount * 28).ToArray();
        _candyHook = candyHook;
    }

    public static bool ValidShare(int share) => share is 0 or >= 50 and <= 100;
    public static int NormalizeShare(int share) => ValidShare(share) ? share : 0;

    public static byte[]? Prepare(byte[] rom, out Gen3Experience? experience)
    {
        experience = null;
        if (rom.Length != Size || rom[0xBC] != 0 || !rom.AsSpan(0xAC, 4).SequenceEqual("BPEE"u8) ||
            Convert.ToHexString(SHA1.HashData(rom)) != ExpectedSha1)
            return null;

        using var resource = typeof(Gen3Experience).Assembly.GetManifestResourceStream("experience.bpee.bin")
            ?? throw new InvalidOperationException("Programme d'expérience GBA manquant.");
        var program = new byte[resource.Length];
        resource.ReadExactly(program);
        var patched = Install(rom, program);
        if (patched != null)
            experience = new Gen3Experience(rom, R32(program.AsSpan(8)));
        return patched;
    }

    internal static byte[]? Install(byte[] rom, ReadOnlySpan<byte> program)
    {
        if (rom.Length != Size || program.Length < 16 || program.Length > Size - Place || R32(program) != ProgramMagic ||
            R32(rom.AsSpan(Dispatch)) != Original || rom.AsSpan(Place).ContainsAnyExcept((byte)0xFF))
            return null;
        uint experience = R32(program[4..]), candy = R32(program[8..]);
        uint end = 0x08000000 + Place + (uint)program.Length;
        bool IsEntry(uint entry) => (entry & 1) != 0 && entry >= 0x08000000 + Place + 12 && entry < end;
        if (!IsEntry(experience) || !IsEntry(candy) || experience == candy)
            return null;
        int candyLiteral = -1;
        for (int offset = CandyUse; offset < CandyUse + CandyUseSize; offset += 4)
        {
            if (R32(rom.AsSpan(offset)) != CandyOriginal)
                continue;
            if (candyLiteral >= 0)
                return null;
            candyLiteral = offset;
        }
        if (candyLiteral < 0)
            return null;
        var patched = (byte[])rom.Clone();
        program.CopyTo(patched.AsSpan(Place));
        BinaryPrimitives.WriteUInt32LittleEndian(patched.AsSpan(Dispatch), experience);
        BinaryPrimitives.WriteUInt32LittleEndian(patched.AsSpan(candyLiteral), candy);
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
        if (cap != 0 && memory.U32(ItemCallback) == CandyOriginal)
        {
            // A quick state from before the patch may already be in the candy party menu.
            BinaryPrimitives.WriteUInt32LittleEndian(config, _candyHook);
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
        int slots = (memory.U32(BattleType) & Partner) != 0 ? 3 : 6;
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
