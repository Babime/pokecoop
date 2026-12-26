using System.Buffers.Binary;
using System.Reflection;
using System.Text;
namespace PokeCoop.Pokemon.Duo;

/// <summary>
/// Prépare une copie en mémoire de la ROM avec le programme du combat à deux (source : tools/duo-gba).
/// Le fichier du joueur n'est jamais touché, et l'identité du jeu reste celle de ce fichier.
/// </summary>
public static class DuoRom
{
    const uint Rom = 0x08000000, Place = 0x08FF4000, Magic = 0x314F5544;
    // Jeu -> programme. Le programme américain n'a pas pu être essayé sur une vraie cartouche : il n'est pas proposé.
    static readonly Dictionary<string, string> Programs = new() { ["BPEF"] = "bpef.bin" };

    public static bool Known(string code) => Programs.ContainsKey(code);
    public static string? CodeOf(ReadOnlySpan<byte> rom) => rom.Length < 0xC0 ? null : Encoding.ASCII.GetString(rom.Slice(0xAC, 4));
    /// <summary>Le jeu est pris en charge et contient bien le code attendu aux points d'accroche.</summary>
    public static bool Supports(byte[] rom) => Prepare(rom) != null;
    public static byte[]? Prepare(byte[] rom) => Prepare(rom, true);
    /// <summary>Pour une partie partagée : même jeu à l'octet près pour ce qui s'exécute.</summary>
    public static byte[]? Quiet(byte[] rom) => Prepare(rom, false);

    internal static byte[] Program(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("duo." + name) ?? throw new InvalidOperationException(name);
        var b = new byte[s.Length]; s.ReadExactly(b); return b;
    }

    static uint R4(ReadOnlySpan<byte> b, uint at) => BinaryPrimitives.ReadUInt32LittleEndian(b[(int)(at - Rom)..]);
    static ushort R2(ReadOnlySpan<byte> b, uint at) => BinaryPrimitives.ReadUInt16LittleEndian(b[(int)(at - Rom)..]);
    static void W4(Span<byte> b, uint at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b[(int)(at - Rom)..], v);
    static void W2(Span<byte> b, uint at, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b[(int)(at - Rom)..], v);

    /// <summary>ROM modifiée, ou null si le jeu n'est pas pris en charge ou a été trop transformé.</summary>
    /// <param name="active">Faux : le programme est posé mais jamais appelé (partie partagée). Un état rapide pris avec lui reste valable.</param>
    public static byte[]? Prepare(byte[] rom, bool active)
    {
        if (rom.Length != 0x1000000 || CodeOf(rom) is not { } code || !Programs.TryGetValue(code, out var file)) return null;
        var program = Program(file); var place = rom.AsSpan((int)(Place - Rom));
        if (program.Length > place.Length || place.ContainsAnyExcept((byte)0xFF)) return null;         // la fin de la cartouche doit être libre
        var r = (byte[])rom.Clone(); program.CopyTo(r.AsSpan((int)(Place - Rom)));
        if (R4(r, Place) != Magic) return null;
        if (!active) return r; uint n = R4(r, Place + 8);
        for (uint i = 0; i < n; i++)
        {
            uint h = Place + 16 + i * 16, kind = R4(r, h), at = R4(r, h + 4), to = R4(r, h + 8), back = R4(r, h + 12);
            if (kind == 2) { if (R4(r, at) != back) return null; W4(r, at, to); continue; }
            at &= ~1u; if ((at & 3) != 0 || (R2(r, at) & 0xFE00) != 0xB400) return null;               // une fonction Thumb commence par « push »
            if (kind == 0 && !Relocate(r, at, back)) return null;
            W2(r, at, 0x4B00); W2(r, at + 2, 0x4718); W4(r, at + 4, to | 1);                           // ldr r3, =to ; bx r3
        }
        return r;
    }

    /// <summary>Recopie les quatre premières instructions, puis revient à la cinquième sans toucher aux registres.</summary>
    static bool Relocate(byte[] r, uint from, uint slot)
    {
        var literals = new List<(int Index, uint Value)>();
        for (int i = 0; i < 4; i++)
        {
            uint a = from + (uint)i * 2; ushort op = R2(r, a);
            if ((op & 0xF800) == 0x4800) literals.Add((i, R4(r, (a + 4 & ~3u) + (uint)(op & 0xFF) * 4)));   // ldr rX, [pc, …]
            else if ((op & 0xF000) is 0xD000 or 0xE000 or 0xF000 || (op & 0xFF00) == 0x4700 || (op & 0xF800) == 0xA000 || (op & 0xFF87) == 0x4687 || (op & 0xFF78) == 0x4478) return false;
            W2(r, slot + (uint)i * 2, op);
        }
        uint tail = slot + 8, pool = slot + 16;
        void Load(uint at, int reg, uint value) { W2(r, at, (ushort)(0x4800 | reg << 8 | (int)(pool - (at + 4 & ~3u)) / 4)); W4(r, pool, value); pool += 4; }
        foreach (var (i, v) in literals) Load(slot + (uint)i * 2, R2(r, slot + (uint)i * 2) >> 8 & 7, v);
        W2(r, tail, 0xB403); Load(tail + 2, 0, from + 8 | 1); W2(r, tail + 4, 0x9001); W2(r, tail + 6, 0xBD01);  // push {r0,r1} ; ldr r0 ; str r0,[sp,#4] ; pop {r0,pc}
        return pool <= slot + 40;
    }
}
