using PKHeX.Core;
namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>Formes permanentes que Boundless n'a pas : les tailles de Pitrouille et Banshitrouye (0 normale, 1 mini, 2 maxi, 3 ultra), qui changent les stats et se gardent en évoluant.
/// Elles prennent des fiches laissées vides, et l'image, le cri et les attaques de la taille normale.</summary>
static class Noir2Formes
{
    const int FirstEmpty = 1086, Sizes = 4, FirstForm = 28, FormCount = 32;

    /// <param name="species">Numéro interne d'une espèce, par son nom anglais.</param>
    public static void AddSizes(IReadOnlyDictionary<string, int> species, IList<byte[]> stats, IList<byte[]> learned, IList<byte[]> evolutions)
    {
        int free = FirstEmpty;
        foreach (var (name, dex) in new[] { ("Pumpkaboo", 710), ("Gourgeist", 711) })
        {
            int id = species[name]; if (stats[id][FormCount] > 1) throw new InvalidDataException($"{name} a déjà des formes."); var normal = stats[id] = [.. stats[id]]; Noir2Etendu.W16(normal, FirstForm, free); normal[FormCount] = Sizes;
            for (int form = 1; form < Sizes; form++, free++)
            {
                if (stats[free].Any(x => x != 0)) throw new InvalidDataException($"Fiche {free} déjà prise."); var p = PersonalTable.SWSH.GetFormEntry((ushort)dex, (byte)form); var made = stats[free] = [.. normal];
                (made[0], made[1], made[2], made[3], made[4], made[5]) = ((byte)p.HP, (byte)p.ATK, (byte)p.DEF, (byte)p.SPE, (byte)p.SPA, (byte)p.SPD); learned[free] = learned[id]; evolutions[free] = evolutions[id];
            }
        }
    }
}
