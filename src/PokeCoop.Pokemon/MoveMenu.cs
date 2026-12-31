namespace PokeCoop.Pokemon;

/// <summary>
/// Repère le menu d'attaque sur l'image du jeu, sans toucher à la ROM. En génération 5, chaque bouton porte la mention « PP » ; dans les jeux GBA,
/// elle est écrite une seule fois, à droite des quatre attaques. Elle est toujours au même endroit et n'existe là sur aucun autre écran de combat.
/// Sa couleur change quand il reste peu de PP : seule sa forme compte.
/// </summary>
public static class MoveMenu
{
    public const int Width = 256, Height = 384, GbaWidth = 240, GbaHeight = 160;
    /// <summary>Les jeux où la mention a été vérifiée ; ailleurs, on attend de l'avoir vue une fois.</summary>
    public static bool Known(string gameCode) => gameCode is "IREO" or "BPEF";
    /// <summary>Jeux dont le menu est cherché.</summary>
    public static bool Searched(string gameCode) => gameCode is ['I', 'R', 'A' or 'B' or 'D' or 'E', _] or "BPEF";
    /// <summary>Le même menu pour un jeu de génération 5 qui a son fichier dans Jeux.</summary>
    internal static readonly Jeux.IMoveMenu Gen5 = new Gen5Menu();
    sealed class Gen5Menu : Jeux.IMoveMenu
    {
        public int Read(ReadOnlySpan<int> pixels, int width, int height, int moves) => MoveMenu.Read(pixels, width, height);
        public (double Right, double Middle, double Size) Tag(int i) => MoveMenu.Tag(false, i);
    }

    /// <summary>Où poser le multiplicateur d'une attaque : bord droit et milieu, en pixels de l'écran du jeu qui porte le menu, avec la taille du texte.</summary>
    public static (double Right, double Middle, double Size) Tag(bool gba, int i) =>
        gba ? (79 + 77 * (i % 2), 124.5 + 16 * (i / 2), 7) : (Button(i).X + Button(i).W - 3, Button(i).Y + 1, 13);
    /// <summary>Place d'un bouton sur l'écran tactile : gauche, haut, largeur, hauteur.</summary>
    public static (int X, int Y, int W, int H) Button(int i) => (1 + 128 * (i % 2), 34 + 48 * (i / 2), 125, 43);

    static readonly string[] P = ["####.", "#...#", "#...#", "#...#", "#...#", "####.", "#....", "#....", "#....", "#...."];
    /// <summary>Boutons visibles, un bit chacun : en haut à gauche, en haut à droite, en bas à gauche, en bas à droite. 0 : le menu n'est pas à l'écran.</summary>
    public static int Read(ReadOnlySpan<int> pixels, int width, int height)
    {
        if (width != Width || height != Height || pixels.Length < Width * Height) return 0;
        foreach (int left in (ReadOnlySpan<int>)[53, 51]) // Noir 2 et Blanc 2, puis Noir et Blanc
        {
            int seen = 0; for (int i = 0; i < 4; i++) if (Label(pixels, left + 128 * (i % 2), 192 + 60 + 48 * (i / 2))) seen |= 1 << i;
            if (seen != 0) return seen;
        }
        return 0;
    }
    static readonly string[] GbaPp = ["###..###..", "#..#.#..#.", "#..#.#..#.", "#..#.#..#.", "#..#.#..#.", "###..###..", "#....#....", "#....#....", "#....#...."];
    /// <summary>Jeux GBA : le menu d'attaque est à l'écran. Texte foncé ou coloré sur fond clair, avec une ombre grise.</summary>
    public static bool ReadGba(ReadOnlySpan<int> pixels, int width, int height)
    {
        if (width != GbaWidth || height != GbaHeight || pixels.Length < GbaWidth * GbaHeight) return false; int wrong = 0;
        for (int y = 0; y < GbaPp.Length; y++) for (int x = 0; x < 10; x++)
        {
            int c = pixels[(124 + y) * GbaWidth + 168 + x]; bool lit = Math.Min(c >> 16 & 255, Math.Min(c >> 8 & 255, c & 255)) < 180;
            if (lit != (GbaPp[y][x] == '#') && ++wrong > 2) return false;
        }
        return true;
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
