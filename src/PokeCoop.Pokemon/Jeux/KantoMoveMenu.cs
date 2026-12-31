namespace PokeCoop.Pokemon.Jeux;

sealed class KantoMoveMenu : IMoveMenu
{
    static readonly byte[] Pp = [0b11100111, 0b10010100, 0b10010100, 0b11100111, 0b10000100, 0b10000100, 0b10000100];

    public int Read(ReadOnlySpan<int> pixels, int width, int height, int moves)
    {
        if (width != 240 || height != 160 || pixels.Length < width * height || moves is < 1 or > 4)
            return 0;

        // Le nombre et la couleur des PP peuvent changer. Le libellé et la séparation des cadres restent fixes.
        if (!Dark(pixels[134 * width + 159]) || Dark(pixels[134 * width + 150]) || Dark(pixels[134 * width + 185]))
            return 0;

        int differences = 0;
        for (int y = 0; y < Pp.Length; y++)
        for (int x = 0; x < 9; x++)
        {
            bool ink = x < 8 ? (Pp[y] & (0x80 >> x)) != 0 : y is 1 or 2;
            if (Dark(pixels[(126 + y) * width + 168 + x]) != ink && ++differences > 2)
                return 0;
        }

        return (1 << moves) - 1;
    }

    static bool Dark(int color) => Math.Max(color >> 16 & 255, Math.Max(color >> 8 & 255, color & 255)) < 120;

    public (double Right, double Middle, double Size) Tag(int i) => (76 + 76 * (i % 2), 134 + 16 * (i / 2), 7);
}
