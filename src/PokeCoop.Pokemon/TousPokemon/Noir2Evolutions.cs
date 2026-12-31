namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>
/// Évolutions de Noir 2 agrandi. Une fiche : 7 places de 6 octets « condition, valeur, espèce ». L'espèce tient sur 11 bits ; au-dessus, la forme obtenue plus 1
/// (0 : la forme ne change pas). Le code agrandi connaît les conditions récentes (jour, nuit, pluie, pas, attaque Fée…). Mais les objets d'évolution ajoutés
/// ne se trouvent nulle part dans Noir 2 : ces évolutions demandent donc une pierre que le jeu donne déjà.
/// </summary>
static class Noir2Evolutions
{
    public const int Places = 7, Eevee = 133, OldItems = 638, FormShift = 11, SpeciesMask = 0x7FF;
    public const int TradeWith = 6, Stone = 8, NearIce = 27, NightItem = 41, StoneToForm = 44;
    const int Sun = 80, Moon = 81, Water = 84, Leaf = 85, Fire = 82, Shiny = 107, Dusk = 108, IceStone = 740;
    static readonly Dictionary<int, int> Instead = new()
    {
        [732] = Shiny, [733] = Shiny,               // Spritzee, Swirlix : au lieu d'un échange avec un objet
        [734] = Fire, [735] = Leaf, [736] = Sun,    // Applin : Flapple, Appletun, Dipplin
        [737] = Shiny,                              // Duraludon, Goomy de Hisui
        [738] = Shiny, [739] = Dusk,                // Charcadet : Armarouge, Ceruledge
        [IceStone] = Water,                         // formes d'Alola, de Galar et de Hisui, Crabrawler, Cetoddle
        [741] = Moon, [743] = Dusk,                 // Ursaring (la nuit), Scyther vers Kleavor
        [744] = Dusk, [745] = Dusk, [746] = Shiny, [747] = Shiny, // Sinistea, Poltchageist, Milcery, Gimmighoul
        [748] = Dusk, [810] = Water,                // Kubfu : poing obscur, poing d'eau
        [817] = Dusk, [818] = Shiny,                // Slowpoke de Galar : Slowbro, Slowking
    };

    /// <summary>La même condition si Noir 2 la permet, sinon une plus simple.</summary>
    internal static (int Kind, int Value) Simple(int kind, int value, bool eevee)
    {
        if (kind is not (TradeWith or Stone or NightItem or StoneToForm) || value <= OldItems) return (kind, value);
        if (eevee && value == IceStone) return (NearIce, 0); // Vaporeon prend déjà la Pierre Eau ; le rocher glacé de Noir 2 est toujours là
        return Instead.TryGetValue(value, out int stone) ? (kind == TradeWith ? Stone : kind, stone) : throw new InvalidDataException($"Objet d'évolution inattendu : {value}.");
    }

    /// <param name="files">Une fiche par espèce, puis par forme ; modifiées sur place.</param>
    public static void Simplify(IReadOnlyList<byte[]> files)
    {
        for (int i = 0; i < files.Count; i++) for (int k = 0; k < Places; k++)
        {
            var row = files[i].AsSpan(k * 6, 6); int kind = Noir2Etendu.U16(row, 0), value = Noir2Etendu.U16(row, 2); bool eevee = (Noir2Etendu.U16(row, 4) & SpeciesMask) == 471;
            var made = Simple(kind, value, eevee); Noir2Etendu.W16(row, 0, made.Kind); Noir2Etendu.W16(row, 2, made.Value);
        }
    }
}
