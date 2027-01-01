namespace PokeCoop.Pokemon;

/// <summary>
/// Table des types des générations 2 à 5 (sans la Fée). Une ligne par type d'attaque, une colonne par type du défenseur, dans le même ordre.
/// 2 : double, / : moitié, 0 : sans effet, · : normal. Comparée aux tables d'Émeraude, de Platine et de Noir 2.
/// </summary>
static class TypeChart
{
    public const int Count = 17;
    static readonly string[] Rows =
    [
        //No Co Vo Po So Ro In Sp Ac Fe Ea Pl El Ps Gl Dr Té
        "·····/·0/········", // Normal
        "2·//·2/02····/2·2", // Combat
        "·2···/2·/··2/····", // Vol
        "···///·/0··2·····", // Poison
        "··02·2/·22·/2····", // Sol
        "·/2·/·2·/2····2··", // Roche
        "·///···///·2·2··2", // Insecte
        "0······2/····2··/", // Spectre
        "·····2··///·/·2··", // Acier
        "·····/2·2//2··2/·", // Feu
        "····22···2//···/·", // Eau
        "··//22/·//2/···/·", // Plante
        "··2·0·····2//··/·", // Électrik
        "·2·2····/····/··0", // Psy
        "··2·2···///2··/2·", // Glace
        "········/······2·", // Dragon
        "·/·····2/····2··/", // Ténèbres
    ];
    public static double Of(int attack, int defend) => Times(Rows[attack][defend]);
    /// <param name="modern">Table des jeux récents, avec la Fée (Noir 2 agrandi).</param>
    public static double Against(int attack, IReadOnlyList<int> foe, bool modern = false) { double r = 1; foreach (var t in foe) if (t >= 0 && t < (modern ? ModernCount : Count)) r *= modern ? Modern(attack, t) : Of(attack, t); return r; }

    /// <summary>Dix-huit types : la Fée en plus, et l'Acier ne résiste plus au Spectre ni aux Ténèbres.</summary>
    public const int ModernCount = 18; const int Ghost = 7, Steel = 8, Dark = 16, Fairy = 17;
    const string FairyAttacks = "·2·/····//·····22·", AgainstFairy = "·/·2··/·2······0/·";
    public static double Modern(int attack, int defend) => attack == Fairy ? Times(FairyAttacks[defend]) : defend == Fairy ? Times(AgainstFairy[attack]) : attack is Ghost or Dark && defend == Steel ? 1 : Of(attack, defend);
    static double Times(char c) => c switch { '2' => 2, '/' => .5, '0' => 0, _ => 1 };

    /// <summary>Début de la table des générations 3 et 4 : attaque, défense, dixièmes ; seules les exceptions y figurent.</summary>
    public static ReadOnlySpan<byte> ListStart => [0x00, 0x05, 0x05, 0x00, 0x08, 0x05, 0x0A, 0x0A, 0x05, 0x0A, 0x0B, 0x05];
    public const int ListSize = 0x180;
    /// <summary>Le jeu suit exactement cette table : aucune règle changée, ajoutée ou retirée.</summary>
    public static bool IsList(ReadOnlySpan<byte> b)
    {
        Span<double> t = stackalloc double[Count * Count]; t.Fill(1); bool end = false;
        for (int i = 0; i + 2 < b.Length; i += 3)
        {
            if (b[i] == 0xFF) { end = true; break; }
            if (b[i] == 0xFE) continue;                       // les règles suivantes ignorent l'attaque Clairvoyance, mais comptent comme les autres
            int a = GameData.TypeFromGen3(b[i]), d = GameData.TypeFromGen3(b[i + 1]); if (a is < 0 or >= Count || d is < 0 or >= Count) return false;
            t[a * Count + d] = b[i + 2] / 10.0;
        }
        if (!end) return false;
        for (int a = 0; a < Count; a++) for (int d = 0; d < Count; d++) if (t[a * Count + d] != Of(a, d)) return false;
        return true;
    }
    /// <summary>Table complète de la génération 5 : 8 double, 4 normal, 2 moitié, 0 sans effet.</summary>
    public static readonly byte[] Square = [.. from a in Enumerable.Range(0, Count) from d in Enumerable.Range(0, Count) select (byte)(Of(a, d) * 4)];
    /// <summary>La même à dix-huit types, dans Noir 2 agrandi.</summary>
    public static readonly byte[] ModernSquare = [.. from a in Enumerable.Range(0, ModernCount) from d in Enumerable.Range(0, ModernCount) select (byte)(Modern(a, d) * 4)];
}
