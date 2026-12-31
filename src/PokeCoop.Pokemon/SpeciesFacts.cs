using System.Buffers.Binary;
using PKHeX.Core;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon;

/// <summary>
/// Stats de base et évolutions que tout le monde peut trouver sur Internet. Chaque espèce est comparée à la ROM : si le jeu a changé l'information, on ne dit rien.
/// </summary>
sealed class SpeciesFacts(int gen, bool alt)
{
    readonly IPersonalTable _table = GameData.Table(gen, alt); readonly HashSet<ushort> _stats = [], _evolutions = [];
    readonly EntityContext _context = gen switch { 3 => EntityContext.Gen3, 4 => EntityContext.Gen4, _ => EntityContext.Gen5 };

    static int[] Of(IPersonalInfo p) => [p.HP, p.ATK, p.DEF, p.SPA, p.SPD, p.SPE];
    /// <param name="raw">Début de la fiche d'espèce : PV, Attaque, Défense, Vitesse, Attaque Spéciale, Défense Spéciale.</param>
    public void Compare(ushort dex, ReadOnlySpan<byte> raw)
    {
        var p = _table.GetFormEntry(dex, 0); int[] want = Of(p); if (raw.Length < 6 || !want.SequenceEqual([raw[0], raw[1], raw[2], raw[4], raw[5], raw[3]])) return;
        for (byte f = 1; f < p.FormCount; f++) if (_table.IsPresentInGame(dex, f) && !Of(_table.GetFormEntry(dex, f)).SequenceEqual(want)) return; // le combat ne dit pas quelle forme est en face
        _stats.Add(dex);
    }
    EvolutionMethod[] Known(ushort dex) => EvolutionTree.GetEvolutionTree(_context).Forward.GetForward(dex, 0).ToArray();
    /// <summary>Évolutions lues dans la ROM : méthode, valeur, espèce, sur trois nombres de 16 bits.</summary>
    /// <param name="stride">Taille d'une ligne.</param><param name="national">Numéro national d'une espèce de la ROM.</param>
    public void CompareEvolutions(ushort dex, ReadOnlySpan<byte> raw, int stride, Func<ushort, ushort> national)
    {
        var l = new List<(int, int, int)>();
        for (int i = 0; i + 6 <= raw.Length; i += stride)
        {
            int method = BinaryPrimitives.ReadUInt16LittleEndian(raw[i..]); if (method == 0) continue;
            if (gen < 5 && method >= 7) method++; // la génération 5 a ajouté un échange particulier au milieu de la liste
            l.Add((method, BinaryPrimitives.ReadUInt16LittleEndian(raw[(i + 2)..]), national(BinaryPrimitives.ReadUInt16LittleEndian(raw[(i + 4)..]))));
        }
        if (l.Order().SequenceEqual(Known(dex).Select(e => ((int)e.Method, (int)e.Argument, (int)e.Species)).Order())) _evolutions.Add(dex);
    }

    /// <summary>PV, Attaque, Défense, Attaque Spéciale, Défense Spéciale, Vitesse. Null si le jeu les a changées.</summary>
    public int[]? Stats(ushort dex) => _stats.Contains(dex) ? Of(_table.GetFormEntry(dex, 0)) : null;
    /// <summary>Vide : n'évolue pas. Null : inconnu ou changé.</summary>
    public IReadOnlyList<FoeEvolution>? Evolutions(ushort dex) => _evolutions.Contains(dex) ? [.. Known(dex).Select(e => new FoeEvolution(GameData.Species(e.Species), How((int)e.Method, e.Argument, _context)))] : null;

    /// <summary>Condition d'une évolution, en clair. Numéros de la génération 5.</summary>
    internal static string How(int method, int n, EntityContext context)
    {
        string Item() => GameData.Item(context, n) is { Length: > 0 } i ? i : "un objet";
        return method switch
        {
            1 => "bonheur", 2 => "bonheur, le jour", 3 => "bonheur, la nuit", 4 or 14 => $"niveau {n}", 5 => "échange", 6 => $"échange, avec {Item()}", 7 => "échange particulier", 8 => Item(),
            9 => $"niveau {n}, Attaque > Défense", 10 => $"niveau {n}, Attaque = Défense", 11 => $"niveau {n}, Attaque < Défense", 12 or 13 => $"niveau {n}, au hasard", 15 => $"niveau {n}, place libre", 16 => "beauté",
            17 => $"{Item()}, mâle", 18 => $"{Item()}, femelle", 19 => $"{Item()}, le jour", 20 => $"{Item()}, la nuit", 21 => $"avec {Names.Move(GameData.Move(n))}", 22 => $"avec {Names.Species(GameData.Species(n))} dans l'équipe",
            23 => $"niveau {n}, mâle", 24 => $"niveau {n}, femelle", 25 => "dans un lieu magnétique", 26 => "près d'une pierre moussue", 27 => "près d'une pierre glacée", _ => "méthode particulière",
        };
    }

    /// <summary>Table des évolutions d'un jeu GBA : Bulbizarre puis Herbizarre, cinq lignes de huit octets chacun.</summary>
    public static ReadOnlySpan<byte> GbaStart => [4, 0, 16, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4, 0, 32, 0, 3, 0, 0, 0];
    public const int GbaSize = 40;
}
