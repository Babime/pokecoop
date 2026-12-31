using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using PokeCoop.Core.Emulation;

namespace PokeCoop.Pokemon.Experience;

/// <summary>
/// Battle experience and Rare Candies in English Black Version 2 (IREO v0) and French Black Version (IRBF v0), randomized or not.
/// The cartridge is never changed: the program (tools/experience-nds) is placed in unused RAM, and four calls are
/// redirected to it each time the game loads its battle or party overlay. Every routine involved must match the known game.
/// </summary>
public sealed class Gen5Experience : IGameExperience
{
    /// <summary>Code the program relies on, and the calls it replaces inside it.</summary>
    internal sealed record Section(uint Sum, uint Start, (uint At, int Length)[] Code, (uint At, uint Original, int Entry)[] Calls);

    /// <summary>What changes from one game to the other. The program, the battle structures and the path to the save are the same.</summary>
    /// <param name="Code">Game code of the header, revision 0.</param>
    /// <param name="Name">Game name, as the tracker and the level caps use it.</param>
    /// <param name="Program">Embedded program, built with the addresses of tools/experience-nds/jeux.</param>
    /// <param name="SaveControl">Pointer to the save control structure.</param>
    /// <param name="Badge">Badges in the save.</param>
    internal sealed record Edition(string Code, string Name, string Program, uint SaveControl, uint Badge, Section Main, Section[] Overlays);

    const uint Header = 0x023FFE0C;
    internal const uint Place = 0x023D8000;
    const uint Config = Place + 4, Magic = 0x35505850;
    const int Room = 0x400, Patience = 60;
    public const string Revision = "Pokémon Noir 2 (USA/Europe, IREO v0) et Pokémon Noir (France, IRBF v0), randomisés ou non";
    public string GameName => _game.Name;
    // Nothing is installed in a synchronized game, so its states stay the same as without this feature.
    string IGameExperience.StateRevision => "";

    internal static readonly Edition Black2 = new("IREO", "Pokémon Noir 2", "experience.ireo.bin", 0x02140F60, 0x21104,
        // Main program: division, Pass Power, growth tables, Pokémon fields and save access.
        new(0x8DB1125B, 0,
            [(0x0208D868, 0x1F0), (0x020137F0, 0x2C), (0x0201D5B4, 0x12), (0x0201EE20, 0x28), (0x0201CCF8, 0x22), (0x020072FC, 0x28)], []),
        [
            // Overlay 167, battle: AddExpAndEVs, GiveExp, BattleMon_AddExp and their accessors.
            new(0x5C66C9D3, 0x021998C0,
                [(0x021AEE0C, 0x2C0), (0x021A8E68, 0xC8), (0x021BC1B8, 0x1B4), (0x0219D488, 4), (0x0219D4E4, 0x20), (0x021BAC40, 4), (0x021BB368, 0x14), (0x021BC604, 0x1E)],
                [(0x021AEF38, 0xEC96F6DE, 8), (0x021AF070, 0xFBBEF664, 12)]),
            // Overlay 165, party menu: StatusRecover_CanUseItem and StatusRecover_UseItem.
            new(0xC0763922, 0x02199A00,
                [(0x021A23E8, 0x540), (0x021A2928, 0x5CA)],
                [(0x021A2526, 0xFBE7F67A, 16), (0x021A2A68, 0xF946F67A, 16)]),
        ]);

    /// <summary>Black 2 with the species of every game (<see cref="TousPokemon.Noir2Etendu"/>). The routines and the calls are those of Black 2; only the growth lookup and the items in the party menu differ.</summary>
    internal static readonly Edition Black2All = Black2 with { Main = Black2.Main with { Sum = 0x4BA115AF }, Overlays = [Black2.Overlays[0] with { Sum = 0x5C66C9D3 }, Black2.Overlays[1] with { Sum = 0x3A70794D }] };

    /// <summary>The same routines as in Black 2, in overlays 93 (battle) and 91 (party menu). AddExpAndEVs keeps the same locals and registers where its calls are replaced.</summary>
    internal static readonly Edition Black = new("IRBF", "Pokémon Noir", "experience.irbf.bin", 0x021460E8, 0x21204,
        new(0x672CB11C, 0,
            [(0x0209C230, 0x1F0), (0x02011168, 0x34), (0x02018584, 0x12), (0x02019B94, 0x28), (0x02017E1C, 0x22), (0x020070A4, 0x24)], []),
        [
            new(0xC99F771A, 0x021B6080,
                [(0x021CB254, 0x288), (0x021C52D0, 0xC8), (0x021D6938, 0x1B4), (0x021B9B14, 4), (0x021B9B70, 0x20), (0x021D53C0, 4), (0x021D5AE8, 0x14), (0x021D6D84, 0x1E)],
                [(0x021CB370, 0xEF5EF6D0, 8), (0x021CB48E, 0xFE6BF645, 12)]),
            new(0x5BD65A6E, 0x021B61C0,
                [(0x021BDCF8, 0x53C), (0x021BE234, 0x5C0)],
                [(0x021BDE36, 0xFFF1F659, 16), (0x021BE374, 0xFD52F659, 16)]),
        ]);

    readonly Edition _game;
    readonly byte[] _program;
    readonly byte[]?[] _seen;
    readonly int[] _misses;

    internal Gen5Experience(byte[] program, Edition game)
    {
        if (program.Length is < 20 or > Room || R32(program) != Magic)
            throw new InvalidDataException("Programme d'expérience DS invalide.");
        (_program, _game) = (program, game);
        _seen = new byte[game.Overlays.Length][];
        _misses = new int[game.Overlays.Length];
    }

    public static Gen5Experience? Create(string gameCode) => new[] { Black2, Black }.FirstOrDefault(g => g.Code == gameCode) is { } game ? new(LoadProgram(game), game) : null;

    internal static Gen5Experience Create(Edition game) => new(LoadProgram(game), game);

    internal static byte[] LoadProgram(Edition game)
    {
        using var resource = typeof(Gen5Experience).Assembly.GetManifestResourceStream(game.Program)
            ?? throw new InvalidOperationException("Programme d'expérience DS manquant.");
        var program = new byte[resource.Length];
        resource.ReadExactly(program);
        return program;
    }

    /// <summary>Badges of the loaded save, or -1 while there is none.</summary>
    public int ReadBadges(IGameMemory memory)
    {
        uint at = memory.U32(_game.SaveControl);
        foreach (uint offset in (ReadOnlySpan<uint>)[0x10, 0x34])
        {
            if (!InRam(at))
                return -1;
            at = memory.U32(at + offset);
        }
        return InRam(at) ? BitOperations.PopCount(memory.U8(at + _game.Badge)) : -1;
    }

    /// <summary>To call before each frame, including the first one after loading a state.</summary>
    public bool Apply(IGameMemory memory, int share, int cap)
    {
        Span<byte> header = stackalloc byte[0x13];
        if (!memory.Read(Header, header) || !header[..4].SequenceEqual(Encoding.ASCII.GetBytes(_game.Code)) || header[0x12] != 0 || !PlaceProgram(memory))
            return false;

        cap = Math.Clamp(cap, 0, 100);
        uint options = (uint)(cap << 8) | (uint)Gen3Experience.NormalizeShare(share);
        uint config = options != 0 ? 0x58500000u | options : 0;
        if (memory.U32(Config) != config)
            W32(memory, Config, config);

        bool ready = true;
        for (int i = 0; i < _game.Overlays.Length; i++)
            ready &= Redirect(memory, i);
        return ready;
    }

    public void Silence(IGameMemory memory)
    {
        if (memory.U32(Place) == Magic && memory.U32(Config) != 0)
            W32(memory, Config, 0);
    }

    bool PlaceProgram(IGameMemory memory)
    {
        var now = memory.Bytes(Place, _program.Length);
        if (now == null)
            return false;
        now.AsSpan(4, 4).Clear();
        if (now.AsSpan().SequenceEqual(_program))
            return true;
        // Free room, or another version of this program left in a saved state.
        if (R32(now) != Magic && memory.Bytes(Place, Room)!.AsSpan().ContainsAnyExcept((byte)0))
            return false;
        if (Sum(memory, _game.Main) != _game.Main.Sum)
            return false;
        return memory.Write(Place, new byte[Room]) && memory.Write(Place, _program);
    }

    /// <summary>False only when a loaded overlay is not the expected one.</summary>
    bool Redirect(IGameMemory memory, int index)
    {
        var overlay = _game.Overlays[index];
        bool present = true, done = true;
        foreach (var (at, original, entry) in overlay.Calls)
        {
            uint now = memory.U32(at);
            present &= now == original || Target(at, now) is >= Place and < Place + Room;
            done &= now == Call(at, R32(_program.AsSpan(entry)));
        }
        if (!present || done)
        {
            _seen[index] = null;
            // Another overlay in the same place says nothing about this one.
            return _misses[index] < Patience;
        }

        // The game unpacks an overlay in place, from its end to its start: wait until everything before the calls is still.
        int length = (int)(overlay.Calls.Max(c => c.At) - overlay.Start);
        var code = memory.Bytes(overlay.Start, length);
        if (code == null || _seen[index] is not { } before || !before.AsSpan().SequenceEqual(code))
        {
            _seen[index] = code;
            return _misses[index] < Patience;
        }
        if (Sum(memory, overlay) != overlay.Sum)
            return ++_misses[index] < Patience;

        foreach (var (at, _, entry) in overlay.Calls)
            W32(memory, at, Call(at, R32(_program.AsSpan(entry))));
        _misses[index] = 0;
        _seen[index] = null;
        return true;
    }

    /// <summary>Checksum of the original code, whether or not its calls are already redirected.</summary>
    internal static uint Sum(IGameMemory memory, Section section)
    {
        uint sum = 2166136261;
        foreach (var (start, length) in section.Code)
        {
            if (memory.Bytes(start, length) is not { } code)
                return 0;
            foreach (var (at, original, _) in section.Calls)
                if (at >= start && at + 4 <= start + length)
                    BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan((int)(at - start)), original);
            foreach (byte value in code)
                sum = (sum ^ value) * 16777619;
        }
        return sum;
    }

    /// <summary>Thumb « bl » from <paramref name="at"/>, as the little-endian word in memory.</summary>
    internal static uint Call(uint at, uint to)
    {
        uint offset = (to & ~1u) - (at + 4);
        return 0xF800F000u | (offset >> 12 & 0x7FF) | (offset >> 1 & 0x7FF) << 16;
    }

    static uint Target(uint at, uint call)
    {
        if ((call & 0xF800F800) != 0xF800F000)
            return 0;
        int high = (int)(call << 21) >> 9;
        return at + 4 + (uint)high + (call >> 16 & 0x7FF) * 2;
    }

    static bool InRam(uint at) => at is >= 0x02000000 and < 0x023E0000 && (at & 3) == 0;
    static uint R32(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);
    static void W32(IGameMemory memory, uint at, uint value)
    {
        Span<byte> data = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        memory.Write(at, data);
    }
}
