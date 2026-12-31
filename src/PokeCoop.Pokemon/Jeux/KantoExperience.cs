using System.Buffers.Binary;
using System.Numerics;
using PokeCoop.Core.Emulation;
using PokeCoop.Pokemon.Experience;

namespace PokeCoop.Pokemon.Jeux;

/// <summary>MultiXP et plafond dans Rouge Feu et Vert Feuille, randomisés ou non. Programme : tools/kanto-gba/experience.c.</summary>
sealed class KantoExperience : IGameExperience
{
    const uint Mailbox = 0x0203FFEC, BattleType = 0x02022B4C, Buffer = 0x02022BC4;
    const uint ControllerFlags = 0x02023BC8, ExpState = 0x02023FC4 + 0x1C, Party = 0x02024284, Tasks = 0x03004FE0;
    // Les trois tâches qui donnent l'XP au Pokémon du joueur ; les mêmes adresses dans les deux éditions.
    const uint GiveExp = 0x0802FD85, PrepareExpBar = 0x0802FEFD, GiveExpWithBar = 0x0802FFCD;
    const uint Link = 1u << 1;
    const int SpeciesCount = 412, SpeciesSize = 28, TaskSize = 40, Badges = 0xEE0 + (0x820 >> 3);
    const byte ExpUpdate = 25;

    readonly byte[] _curves, _species;

    public string GameName { get; }
    /// <summary>Partie partagée : chaque joueur exécute le jeu d'origine, comme sur Émeraude.</summary>
    public string StateRevision => "";

    KantoExperience(string name, byte[] curves, byte[] species) => (GameName, _curves, _species) = (name, curves, species);

    public static KantoExperience? Create(ReadOnlySpan<byte> rom, string name)
    {
        int shift = KantoRom.CodeOf(rom) switch { "bprf" => 0, "bpgf" => 0x24, _ => -1 };
        if (shift < 0) return null;
        return new(name, rom.Slice(0x24DF34 - shift, 8 * 101 * 4).ToArray(), rom.Slice(0x24EBD4 - shift, SpeciesCount * SpeciesSize).ToArray());
    }

    public int ReadBadges(IGameMemory memory)
    {
        uint save = memory.U32(KantoGba.SaveBlock1);
        return save is < 0x02000000 or > 0x02040000 - 0x3D68 ? 0 : BitOperations.PopCount(memory.U8(save + Badges));
    }

    public void Silence(IGameMemory memory) => Apply(memory, 0, 0);

    /// <summary>Remet les règles de la séance avant chaque image, y compris après le chargement d'un ancien état.</summary>
    public bool Apply(IGameMemory memory, int share, int cap)
    {
        cap = Math.Clamp(cap, 0, 100);
        Span<byte> config = stackalloc byte[4];
        bool mapped = memory.Read(KantoGba.SaveBlock1, config);
        uint options = (uint)(cap << 8) | (uint)Gen3Experience.NormalizeShare(share);
        BinaryPrimitives.WriteUInt32LittleEndian(config, mapped && options != 0 ? 0x58500000u | options : 0);
        if (!memory.Write(Mailbox, config) || !mapped)
            return false;
        if (cap != 0 && (memory.U8(KantoGba.Main + 0x439) & 2) != 0 && (memory.U32(BattleType) & Link) == 0)
            LimitPending(memory, cap);
        return true;
    }

    /// <summary>Un ancien état rapide, ou un plafond qui baisse, peut laisser un gain déjà parti : on borne ce qui attend, jamais l'équipe.</summary>
    void LimitPending(IGameMemory memory, int cap)
    {
        if (memory.U8(ExpState) == 4)
        {
            uint flags = memory.U32(ControllerFlags);
            for (int battler = 0; battler < 4; battler += 2)
            {
                uint command = Buffer + (uint)(battler * 512);
                if ((flags & (1u << battler)) != 0 && memory.U8(command) == ExpUpdate)
                    LimitAmount(memory, memory.U8(command + 1), command + 2, cap);
            }
        }

        Span<byte> tasks = stackalloc byte[16 * TaskSize];
        if (!memory.Read(Tasks, tasks))
            return;
        for (int offset = 0; offset < tasks.Length; offset += TaskSize)
        {
            var task = tasks[offset..];
            if (task[4] != 0 && R32(task) is GiveExp or PrepareExpBar or GiveExpWithBar)
                LimitAmount(memory, R16(task[8..]), Tasks + (uint)offset + 10, cap);
        }
    }

    void LimitAmount(IGameMemory memory, int slot, uint address, int cap)
    {
        if (slot >= 6 || memory.S16(address) is not (> 0 and var gain))
            return;
        Span<byte> mon = stackalloc byte[MonCodec.Gen3Size];
        Span<byte> data = stackalloc byte[48];
        if (!memory.Read(Party + (uint)(slot * mon.Length), mon) || !MonCodec.TryDecodeGen3(mon, data, out bool plain) || plain)
            return;
        int species = R16(data);
        if (species is <= 0 or >= SpeciesCount || _species[species * SpeciesSize + 0x13] is not (< 8 and var growth))
            return;
        uint ceiling = R32(_curves.AsSpan((growth * 101 + cap) * 4)), current = R32(data[4..]);
        uint allowed = mon[0x54] < cap && current < ceiling ? ceiling - current : 0;
        if (allowed < gain)
            memory.W16(address, (ushort)allowed);
    }

    static ushort R16(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16LittleEndian(data);
    static uint R32(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);
}
