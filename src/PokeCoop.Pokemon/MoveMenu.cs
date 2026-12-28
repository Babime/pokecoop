namespace PokeCoop.Pokemon;

/// <summary>
/// Repère le menu d'attaque de Noir 2 et Blanc 2 sur l'image du jeu, sans toucher à la ROM. Chaque bouton porte la mention « PP », toujours au même endroit ;
/// elle n'existe sur aucun autre écran de combat. Sa couleur change quand il reste peu de PP : seule sa forme compte.
/// </summary>
public static class MoveMenu
{
    public const int Width = 256, Height = 384;
    /// <summary>Le jeu où la mention a été vérifiée ; ailleurs, on attend de l'avoir vue une fois.</summary>
    public static bool Known(string gameCode) => gameCode == "IREO";
    /// <summary>Place d'un bouton sur l'écran tactile : gauche, haut, largeur, hauteur.</summary>
    public static (int X, int Y, int W, int H) Button(int i) => (1 + 128 * (i % 2), 34 + 48 * (i / 2), 125, 43);

    static readonly string[] P = ["####.", "#...#", "#...#", "#...#", "#...#", "####.", "#....", "#....", "#....", "#...."];
    /// <summary>Boutons visibles, un bit chacun : en haut à gauche, en haut à droite, en bas à gauche, en bas à droite. 0 : le menu n'est pas à l'écran.</summary>
    public static int Read(ReadOnlySpan<int> pixels, int width, int height)
    {
        if (width != Width || height != Height || pixels.Length < Width * Height) return 0; int seen = 0;
        for (int i = 0; i < 4; i++) if (Label(pixels, 53 + 128 * (i % 2), 192 + 60 + 48 * (i / 2))) seen |= 1 << i;
        return seen;
    }
    static bool Label(ReadOnlySpan<int> px, int left, int top)
    {
        int wrong = 0;
        for (int letter = 0; letter < 2; letter++) for (int y = 0; y < P.Length; y++) for (int x = 0; x < 5; x++)
        {
            int c = px[(top + y) * Width + left + letter * 6 + x]; bool lit = Math.Max(c >> 16 & 255, Math.Max(c >> 8 & 255, c & 255)) >= 150;
            if (lit != (P[y][x] == '#') && ++wrong > 3) return false;
        }
        return true;
    }
}
