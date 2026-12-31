using System.Buffers.Binary;
using System.Reflection;
namespace PokeCoop.Pokemon.Gba;

/// <summary>
/// Pose un programme GBA de PokeCoop dans une copie en mémoire de la ROM, avec les détours décrits par sa table
/// (« gTable » dans tools/duo-gba, tools/experience-gba et tools/terrain-gba).
/// </summary>
static class GbaProgram
{
    const uint Rom = 0x08000000;

    public static byte[] Load(string resource)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource) ?? throw new InvalidOperationException(resource);
        var b = new byte[s.Length]; s.ReadExactly(b); return b;
    }

    static uint R4(ReadOnlySpan<byte> b, uint at) => BinaryPrimitives.ReadUInt32LittleEndian(b[(int)(at - Rom)..]);
    static ushort R2(ReadOnlySpan<byte> b, uint at) => BinaryPrimitives.ReadUInt16LittleEndian(b[(int)(at - Rom)..]);
    static void W4(Span<byte> b, uint at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b[(int)(at - Rom)..], v);
    static void W2(Span<byte> b, uint at, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b[(int)(at - Rom)..], v);

    /// <summary>Copie modifiée, ou null si la place est prise ou si le jeu ne contient pas le code attendu aux points d'accroche.</summary>
    /// <param name="room">Place réservée au programme ; elle doit être libre dans la ROM.</param>
    /// <param name="active">Faux : le programme est posé mais jamais appelé (partie partagée). Un état rapide pris avec lui reste valable.</param>
    /// <param name="chain">Zone d'un programme déjà posé, dont un pointeur peut être repris à la suite.</param>
    public static byte[]? Install(byte[] rom, ReadOnlySpan<byte> program, uint place, int room, uint magic, bool active, (uint From, uint To) chain = default)
    {
        if (rom.Length < place - Rom + room || program.Length < 16 || program.Length > room || rom.AsSpan((int)(place - Rom), room).ContainsAnyExcept((byte)0xFF)) return null;
        var r = (byte[])rom.Clone(); program.CopyTo(r.AsSpan((int)(place - Rom))); if (R4(r, place) != magic) return null; if (!active) return r;
        uint n = R4(r, place + 8);
        for (uint i = 0; i < n; i++)
        {
            uint h = place + 16 + i * 16, kind = R4(r, h), at = R4(r, h + 4), to = R4(r, h + 8), back = R4(r, h + 12);
            if (kind == 2) { if (R4(r, at) != back) return null; W4(r, at, to); continue; }
            if (kind == 3)
            {
                uint now = R4(r, at); if (now != R4(r, back) && (now < chain.From || now >= chain.To)) return null;
                W4(r, back, now); W4(r, at, to); continue;
            }
            at &= ~1u; if ((at & 3) != 0 || (R2(r, at) & 0xFE00) != 0xB400) return null;               // une fonction Thumb commence par « push »
            if (kind == 4)
            {
                // La fonction reçoit un paramètre dans r3 : il est gardé dans r12, et le détour prend six instructions au lieu de quatre.
                if (!Relocate(r, at, back, 6)) return null;
                W2(r, at, 0x469C); W2(r, at + 2, 0x4B01); W2(r, at + 4, 0x4718); W2(r, at + 6, 0x46C0); W4(r, at + 8, to | 1); continue;   // mov r12, r3 ; ldr r3, =to ; bx r3 ; nop
            }
            if (kind == 0 && !Relocate(r, at, back)) return null;
            W2(r, at, 0x4B00); W2(r, at + 2, 0x4718); W4(r, at + 4, to | 1);                           // ldr r3, =to ; bx r3
        }
        return r;
    }

    /// <summary>Recopie les premières instructions, en nombre pair, puis revient à la suivante sans toucher aux registres.</summary>
    static bool Relocate(byte[] r, uint from, uint slot, int count = 4)
    {
        var literals = new List<(int Index, uint Value)>();
        for (int i = 0; i < count; i++)
        {
            uint a = from + (uint)i * 2; ushort op = R2(r, a);
            if ((op & 0xF800) == 0x4800) literals.Add((i, R4(r, (a + 4 & ~3u) + (uint)(op & 0xFF) * 4)));   // ldr rX, [pc, …]
            else if ((op & 0xF000) is 0xD000 or 0xE000 or 0xF000 || (op & 0xFF00) == 0x4700 || (op & 0xF800) == 0xA000 || (op & 0xFF87) == 0x4687 || (op & 0xFF78) == 0x4478) return false;
            W2(r, slot + (uint)i * 2, op);
        }
        uint tail = slot + (uint)count * 2, pool = tail + 8;
        void Load(uint at, int reg, uint value) { W2(r, at, (ushort)(0x4800 | reg << 8 | (int)(pool - (at + 4 & ~3u)) / 4)); W4(r, pool, value); pool += 4; }
        foreach (var (i, v) in literals) Load(slot + (uint)i * 2, R2(r, slot + (uint)i * 2) >> 8 & 7, v);
        W2(r, tail, 0xB403); Load(tail + 2, 0, from + (uint)count * 2 | 1); W2(r, tail + 4, 0x9001); W2(r, tail + 6, 0xBD01);  // push {r0,r1} ; ldr r0 ; str r0,[sp,#4] ; pop {r0,pc}
        return pool <= slot + 32 + (uint)count * 2;
    }
}
