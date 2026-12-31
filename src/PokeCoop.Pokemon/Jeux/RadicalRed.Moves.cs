using PokeCoop.Core.Pokemon;

namespace PokeCoop.Pokemon.Jeux;

public sealed partial class RadicalRed
{
    public override IMoveMenu Moves { get; } = new Menu();

    sealed class Menu : IMoveMenu
    {
        public (double Right, double Middle, double Size) Tag(int i) => (81 + 74 * (i % 2), 120 + 16 * (i / 2), 6);

        public int Read(ReadOnlySpan<int> pixels, int width, int height, int moves)
        {
            if (width != 240 || height != 160 || pixels.Length < 240 * 160 || moves is < 1 or > 4) return 0;
            // CFRU remplace « PP » par le type et la catégorie. Bord arrondi commun
            // aux deux fenêtres, puis séparation verticale sur toute leur hauteur.
            for (int y = 116; y <= 155; y++)
            {
                int radius = y switch { 116 or 155 => 5, 117 or 154 => 2, 118 or 153 => 1, _ => 0 };
                for (int x = 150; x < 170; x++)
                {
                    int c = pixels[y * 240 + x];
                    bool dark = Math.Min(c >> 16 & 255, Math.Min(c >> 8 & 255, c & 255)) < 175;
                    if (dark != (x >= 155 - radius && x < 165 + radius)) return 0;
                }
            }
            return (1 << moves) - 1;
        }
    }

    // Table carrée de CFRU, dans l'ordre des types du jeu. Les indices 9 et
    // 18 à 22 sont réservés. La valeur 0 est neutre et 1 est une immunité.
    internal static double Against(ReadOnlySpan<byte> table, int attack, int[] defense)
    {
        static int Raw(int t) => t switch { 17 => 23, >= 9 => t + 1, _ => t };
        double value = 1;
        foreach (int d in defense)
            value *= table[24 * Raw(attack) + Raw(d)] switch { 1 => 0, 5 => 0.5, 20 => 2, _ => 1 };
        return value;
    }

    sealed class Rules(RomImage image) : IBattleRules
    {
        readonly byte[] _chart = image.At(0x1146CE2, 24 * 24).ToArray();

        public MatchupMove? Rate(int move, IndividualValues? ivs, IReadOnlyList<int[]> foes)
        {
            if (move == 0) return null;
            if (move is < 0 or > 1003) return new("", "", null);
            var data = image.Gba(image.U32(0x1CC) + 12u * (uint)move, 12);
            string name = Gen3Text.Decode(image.At(0x10EEEDC + 17 * move, 17));
            int type = GameData.TypeFromGen3(data[2]);
            bool rated = type >= 0 && data[1] > 0 && data[10] != 2 &&
                move is not (117 or 165 or 237 or 311 or 500 or 506 or 546 or 599 or 606 or 721 or 813)
                && foes.All(types => types.All(t => t is >= 0 and < 18));
            return new(name, GameData.Type(type), rated ? [.. foes.Select(f => RateDamage(move, type, f))] : null);
        }

        double RateDamage(int move, int type, int[] defense)
        {
            double x = Against(_chart, type, defense);
            return move switch
            {
                12 or 32 or 49 or 68 or 69 or 82 or 90 or 101 or 149 or 162 or 243 or 283 or 329 or 495 or 600 => x == 0 ? 0 : 1,
                501 when defense.Contains(10) => 4 * x, // Lyophilisation
                644 => x * Against(_chart, 2, defense), // Flying Press
                _ => x
            };
        }

        public MatchupFoe Describe(Active foe)
        {
            int[] types = [.. foe.Types.Where(t => t is >= 0 and < 18)];
            return new(foe.Name, [.. types.Select(GameData.Type)])
            {
                Dex = foe.Dex,
                Taken = [.. Enumerable.Range(0, 18).Select(t => new TypeEffect(GameData.Type(t), Against(_chart, t, types)))
                    .Where(e => e.Times != 1).OrderByDescending(e => e.Times)]
            };
        }
    }
}
