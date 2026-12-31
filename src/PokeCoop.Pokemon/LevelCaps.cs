namespace PokeCoop.Pokemon;

/// <summary>Niveau du meilleur Pokémon de chaque champion, puis du Maître : la limite tant que le badge suivant n'est pas gagné.</summary>
public static class LevelCaps
{
    public const string Auto = "auto";
    static readonly Dictionary<string, int[]> Games = Build();
    static Dictionary<string, int[]> Build()
    {
        var d = new Dictionary<string, int[]>();
        void Add(int[] caps, params string[] names) { foreach (var n in names) d["Pokémon " + n] = caps; }
        Add([14, 21, 24, 29, 43, 43, 47, 50, 65], "Rouge", "Bleu"); Add([12, 21, 28, 32, 50, 50, 54, 55, 65], "Jaune");
        Add([9, 16, 20, 25, 30, 35, 35, 40, 50], "Or", "Argent", "Cristal");
        Add([14, 21, 24, 29, 43, 43, 47, 50, 63], "Rouge Feu", "Vert Feuille");
        Add([15, 18, 23, 28, 31, 33, 42, 43, 58], "Rubis", "Saphir"); Add([15, 19, 24, 29, 31, 33, 42, 46, 58], "Émeraude");
        Add([14, 22, 30, 30, 36, 39, 42, 49, 66], "Diamant", "Perle"); Add([14, 22, 26, 32, 37, 41, 44, 50, 62], "Platine");
        Add([13, 17, 19, 25, 31, 35, 35, 41, 50], "Or HeartGold", "Argent SoulSilver");
        Add([14, 20, 23, 27, 31, 35, 39, 43, 54], "Noir", "Blanc"); Add([13, 18, 24, 30, 33, 39, 48, 51, 59], "Noir 2", "Blanc 2");
        return d;
    }
    /// <summary>Lit une liste écrite à la main : nombres de 1 à 100 séparés par des virgules ou des espaces. Null si elle n'a pas de sens.</summary>
    public static int[]? Parse(string? text)
    {
        var p = (text ?? "").Split([',', ';', ' ', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); if (p.Length is 0 or > 20) return null;
        var l = new int[p.Length]; for (int i = 0; i < p.Length; i++) if (!int.TryParse(p[i], out l[i]) || l[i] is < 1 or > 100) return null; return l;
    }
    public static bool Knows(string game) => Of(game) != null;
    static int[]? Of(string game) => Jeux.GameSupports.Named(game)?.LevelCaps ?? Games.GetValueOrDefault(game);
    /// <summary>0 = pas de limite (désactivée, jeu inconnu ou hack, ou tout est déjà gagné).</summary>
    public static int For(string rule, string game, int badges)
    {
        var l = rule == Auto ? Of(game) : Parse(rule); return l != null && badges >= 0 && badges < l.Length ? l[badges] : 0;
    }
}
