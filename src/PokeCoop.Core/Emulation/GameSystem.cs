namespace PokeCoop.Core.Emulation;

public enum GameSystem { Unknown, GameBoy, GameBoyColor, GameBoyAdvance, NintendoDS }

/// <summary>Boutons, dans l'ordre des identifiants "joypad" de libretro.</summary>
[Flags]
public enum PadButtons : ushort
{
    None = 0,
    B = 1 << 0, Y = 1 << 1, Select = 1 << 2, Start = 1 << 3,
    Up = 1 << 4, Down = 1 << 5, Left = 1 << 6, Right = 1 << 7,
    A = 1 << 8, X = 1 << 9, L = 1 << 10, R = 1 << 11,
    L2 = 1 << 12, R2 = 1 << 13, L3 = 1 << 14, R3 = 1 << 15,
}

/// <summary>État complet des commandes pour une image. Le toucher est en pixels de l'écran tactile DS (256x192).</summary>
public readonly record struct InputState(PadButtons Buttons, bool Touching = false, byte TouchX = 0, byte TouchY = 0)
{
    public const int Size = 5;
    public void Write(Span<byte> d)
    {
        BitConverter.TryWriteBytes(d, (ushort)Buttons);
        d[2] = Touching ? (byte)1 : (byte)0; d[3] = TouchX; d[4] = TouchY;
    }
    public static InputState Read(ReadOnlySpan<byte> s) =>
        new((PadButtons)BitConverter.ToUInt16(s), s[2] != 0, s[3], Math.Min(s[4], (byte)191));
    public InputState Merge(InputState o) => new(Buttons | o.Buttons, Touching || o.Touching,
        Touching ? TouchX : o.TouchX, Touching ? TouchY : o.TouchY);
}
