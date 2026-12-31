using System.Buffers.Binary;
using System.Numerics;
using PokeCoop.Core.Emulation;
using PokeCoop.Pokemon;
using PokeCoop.Pokemon.Jeux;

/// <summary>Met une partie de Rouge Feu ou Vert Feuille dans l'état voulu pour un essai : équipe, badges, objets, combats.</summary>
internal sealed class KantoKit(LibretroCore core, byte[] rom)
{
    public const uint Party = 0x02024284, PartyCount = 0x02024029, Enemy = 0x0202402C;
    const uint Script = 0x0203FC00, Context = 0x03000EB0, ContextStatus = 0x03000EA8, Lock = 0x03000F9C;
    const int Flags = 0xEE0, Items = 0x310, ItemSlots = 42;
    readonly uint _shift = KantoRom.CodeOf(rom) == "bpgf" ? 0x24u : 0;

    uint Save => core.U32(KantoGba.SaveBlock1);
    uint Profile => core.U32(KantoGba.SaveBlock2);
    uint Key => core.U32(Profile + 0xF20);
    int R8(uint at) => rom[at & 0xFFFFFF];

    public byte[] Mon(int slot) => core.Bytes(Party + (uint)slot * 100, 100)!;

    public static byte[]? Data(byte[] mon)
    {
        var data = new byte[48];
        return MonCodec.TryDecodeGen3(mon, data, out _) ? data : null;
    }

    public static uint Exp(byte[] mon) => Data(mon) is { } data ? BitConverter.ToUInt32(data, 4) : 0;

    public uint Curve(int species, int level) =>
        BitConverter.ToUInt32(rom, (int)(0x24DF34 - _shift) + (R8(0x0824EBD4 - _shift + (uint)species * 28 + 0x13) * 101 + level) * 4);

    public byte[] Make(int species, int level, int[] moves, int item, uint seed)
    {
        uint info = 0x0824EBD4 - _shift + (uint)species * 28;
        var mon = new byte[100];
        BitConverter.TryWriteBytes(mon.AsSpan(0), 0x51A3C000u + seed * 7919);
        core.Bytes(Profile + 10, 4)!.CopyTo(mon, 4);
        new byte[] { 0xBB, 0xBC, 0xBD, (byte)(0xBB + seed % 26), 0xFF, 0, 0, 0, 0, 0 }.CopyTo(mon, 8);
        mon[0x12] = 3;
        mon[0x13] = 2;
        core.Bytes(Profile, 7)!.CopyTo(mon, 0x14);

        void Put(int at, int value) => BitConverter.TryWriteBytes(mon.AsSpan(at), (ushort)value);
        Put(0x20, species);
        Put(0x22, item);
        BitConverter.TryWriteBytes(mon.AsSpan(0x24), Curve(species, level));
        mon[0x29] = 70;
        for (int i = 0; i < 4 && i < moves.Length; i++)
        {
            Put(0x2C + i * 2, moves[i]);
            mon[0x34 + i] = 20;
        }
        mon[0x45] = 88; // L'équipe de départ est déclarée à Bourg Palette.
        BitConverter.TryWriteBytes(mon.AsSpan(0x48), 0x1FFFFFFFu >> 0 & 0x3FFFFFFF & ~(1u << 30));

        mon[0x54] = (byte)level;
        mon[0x55] = 0xFF;
        int Stat(int index) => (2 * R8(info + (uint)index) + 31) * level / 100 + 5;
        int hp = (2 * R8(info) + 31) * level / 100 + level + 10;
        Put(0x56, hp);
        Put(0x58, hp);
        for (int i = 1; i < 6; i++) Put(0x58 + i * 2, Stat(i));
        return MonCodec.EncodeGen3(mon);
    }

    public void Give(int slot, byte[] mon)
    {
        core.Write(Party + (uint)slot * 100, mon);
        if (core.U8(PartyCount) <= slot) core.Write(PartyCount, [(byte)(slot + 1)]);
    }

    public void Hp(int slot, int value) => core.Write(Party + (uint)slot * 100 + 0x56, BitConverter.GetBytes((ushort)value));

    /// <summary>Points d'XP d'un Pokémon, sans changer son niveau affiché.</summary>
    public void SetExp(int slot, uint value)
    {
        var mon = Mon(slot);
        Data(mon)!.CopyTo(mon, 0x20);
        BitConverter.TryWriteBytes(mon.AsSpan(0x24), value);
        core.Write(Party + (uint)slot * 100, MonCodec.EncodeGen3(mon));
    }

    public bool Flag(int flag) => (core.U8(Save + Flags + (uint)(flag >> 3)) >> (flag & 7) & 1) != 0;
    public void Flag(int flag, bool on)
    {
        uint at = Save + Flags + (uint)(flag >> 3);
        int value = core.U8(at), bit = 1 << (flag & 7);
        core.Write(at, [(byte)(on ? value | bit : value & ~bit)]);
    }

    public void Badges(int count) => core.Write(Save + Flags + (0x820 >> 3), [(byte)((1 << count) - 1)]);
    public uint Money => core.U32(Save + 0x290) ^ Key;

    public void SetBattleStyle() => core.W8(Profile + 0x15, (byte)(core.U8(Profile + 0x15) | 6));

    /// <summary>Poche Objets : d'autres objets y passent aussi, quelle que soit leur vraie poche.</summary>
    public void Item(int slot, int item, int count)
    {
        core.Write(Save + Items + (uint)slot * 4, [.. BitConverter.GetBytes((ushort)item), .. BitConverter.GetBytes((ushort)(count ^ (Key & 0xFFFF)))]);
    }

    public void MasterBalls(int count) =>
        core.Write(Save + 0x430, [1, 0, .. BitConverter.GetBytes((ushort)(count ^ (Key & 0xFFFF)))]);
    public string Bag() => string.Join(", ", Enumerable.Range(0, ItemSlots).Select(i => (Item: core.U16(Save + Items + (uint)i * 4), Count: core.U16(Save + Items + (uint)i * 4 + 2) ^ (int)(Key & 0xFFFF)))
        .Where(x => x.Item != 0).Select(x => $"{x.Item}x{x.Count}"));

    void Run(byte[] script)
    {
        core.Write(Script, script);
        uint commands = 0x0815F9D0 - _shift;
        core.Write(Context + 8, BitConverter.GetBytes(Script));
        core.Write(Context + 0x5C, [.. BitConverter.GetBytes(commands), .. BitConverter.GetBytes(commands + 0x354)]);
        core.Write(Context, [0, 1]);
        core.Write(ContextStatus, [0]);
        core.Write(Lock, [1]);
    }

    /// <summary>La commande « trainerbattle » du jeu, sans phrase d'approche, puis fin du script.</summary>
    public void Fight(int trainer)
    {
        var script = new byte[0x24];
        new byte[] { 0x5C, 3, (byte)trainer, (byte)(trainer >> 8), 0, 0 }.CopyTo(script, 0);
        BitConverter.TryWriteBytes(script.AsSpan(6), Script + 0x20);
        script[10] = 0x6C;
        script[11] = 2;
        new byte[] { 0xC9, 0xC5, 0xAB, 0xFF }.CopyTo(script, 0x20);
        Run(script);
    }

    /// <summary>Un Pokémon sauvage choisi : setwildbattle puis dowildbattle.</summary>
    public void Wild(int species, int level) => Run([0xB6, (byte)species, (byte)(species >> 8), (byte)level, 0, 0, 0xB7, 0x6C, 2]);

    public string Describe()
    {
        int count = core.U8(PartyCount);
        return string.Join(" | ", Enumerable.Range(0, Math.Min(count, 6)).Select(Mon).Select(m => $"{BitConverter.ToUInt32(m):X8} n°{(Data(m) is { } d ? BitConverter.ToUInt16(d) : 0)} N.{m[0x54]} PV {BitConverter.ToUInt16(m, 0x56)}/{BitConverter.ToUInt16(m, 0x58)} XP {Exp(m)}"));
    }
}
