using PKHeX.Core;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>Efficacités et fiche de l'adversaire dans Noir 2 agrandi : dix-huit types, attaques et espèces récentes. Comme ailleurs, un mélange qui change les types fait taire l'indicateur.</summary>
sealed class Noir2Regles : IBattleRules
{
    /// <summary>Type variable selon la forme, l'objet ou le terrain : Revelation Dance, Multi-Attack, Terrain Pulse, Aura Wheel, Tera Blast, Raging Bull, Ivy Cudgel, Tera Starstorm.</summary>
    static readonly HashSet<int> Unsure = [686, 718, 805, 783, 851, 873, 904, 906];
    /// <summary>Dégâts fixes ajoutés : Nature's Madness, Guardian of Alola, Ruination.</summary>
    static readonly HashSet<int> Fixed = [717, 698, 877];
    const int FreezeDry = 573, Water = 10, Eevee = 133, Vaporeon = 134, WaterStone = 84;
    readonly Noir2Numeros _numbers; readonly string _code; readonly byte[] _type, _power; readonly List<ArraySegment<byte>> _evolutions;
    Noir2Regles(Noir2Numeros numbers, string code, byte[] type, byte[] power, List<ArraySegment<byte>> evolutions) => (_numbers, _code, _type, _power, _evolutions) = (numbers, code, type, power, evolutions);

    public static Noir2Regles? Read(RomImage rom, Noir2Numeros numbers, string code)
    {
        if (rom.NdsFile(Noir2Attaques.Records) is not { } m || rom.NdsFile(Noir2Etendu.Evolutions) is not { } e) return null;
        var records = RomImage.Narc(m); var type = new byte[records.Count]; var power = new byte[records.Count];
        for (int i = 1; i < records.Count; i++)
        {
            if (!numbers.Move(i)) continue; type[i] = records[i][0]; power[i] = records[i][2] == 0 ? (byte)0 : Math.Max((byte)1, records[i][3]);
            if (type[i] != MoveInfo.GetType((ushort)i, EntityContext.Gen9)) return null;
        }
        for (int dex = 1; dex <= 1025; dex++) if (Noir2Numeros.Official(dex, 0) is { } p && numbers.Sheet(numbers.Id(dex), 0) is var s && (s[6] != p.Type1 || s[7] != p.Type2)) return null;
        return new(numbers, code, type, power, RomImage.Narc(e));
    }

    public MatchupMove? Rate(int move, IndividualValues? ivs, IReadOnlyList<int[]> foes)
    {
        if (move <= 0 || move >= _type.Length || !_numbers.Move(move)) return null; int type = _type[move]; bool known = true; if (move == BattleRules.HiddenPower) { known = ivs is not null; if (ivs is { } v) type = BattleRules.HiddenType(v); }
        bool rated = known && _power[move] > 0 && !Unsure.Contains(move) && !BattleRules.Unsure.Contains(move);
        return new(GameData.Move(move, _code), known ? GameData.Type(type) : "", rated ? [.. foes.Select(f => Times(move, type, f))] : null);
    }
    static double Times(int move, int type, int[] foe)
    {
        double x = TypeChart.Against(type, foe, true); if (x > 0 && (Fixed.Contains(move) || BattleRules.Fixed.Contains(move))) return 1;
        return move switch { FreezeDry when foe.Contains(Water) => x * 4 /* l'Eau : deux au lieu d'un demi */, _ => x };
    }

    public MatchupFoe Describe(Active foe)
    {
        var taken = Enumerable.Range(0, TypeChart.ModernCount).Select(t => new TypeEffect(GameData.Type(t), TypeChart.Against(t, foe.Types, true))).Where(e => e.Times != 1).OrderByDescending(e => e.Times).ToArray();
        return new(foe.Name, [.. foe.Types.Select(GameData.Type)]) { Dex = foe.Dex, Taken = taken, BaseStats = Stats(foe.Dex), Evolutions = Next(foe.Dex) };
    }

    /// <summary>PV, Attaque, Défense, Attaque Spéciale, Défense Spéciale, Vitesse. Null si un mélange les a changées, ou si une autre forme en a d'autres : le combat ne dit pas quelle forme est en face.</summary>
    internal int[]? Stats(ushort dex)
    {
        int id = _numbers.Id(dex); if (id == 0 || Noir2Numeros.Official(dex, 0) is not { } p) return null; var s = _numbers.Sheet(id, 0);
        if (!s.AsSpan(0, 6).SequenceEqual([(byte)p.HP, (byte)p.ATK, (byte)p.DEF, (byte)p.SPE, (byte)p.SPA, (byte)p.SPD])) return null;
        for (int f = 1; f < _numbers.Forms(id); f++) if (!FormInfo.IsBattleOnlyForm(dex, (byte)f, 9) && !_numbers.Sheet(id, f).AsSpan(0, 6).SequenceEqual(s.AsSpan(0, 6))) return null;
        return [s[0], s[1], s[2], s[4], s[5], s[3]];
    }

    /// <summary>Lues dans la copie : ses conditions ne sont pas toujours les officielles. Null si un mélange a changé les lignées.</summary>
    internal IReadOnlyList<FoeEvolution>? Next(ushort dex)
    {
        int id = _numbers.Id(dex); if (id == 0 || id >= _evolutions.Count) return null; var l = new List<FoeEvolution>(); var rows = _evolutions[id].AsSpan(); int root = GameData.LineRoot(dex);
        for (int i = 0; i + 6 <= rows.Length; i += 6)
        {
            int kind = Noir2Etendu.U16(rows, i), to = _numbers.Dex(Noir2Etendu.U16(rows, i + 4) & Noir2Evolutions.SpeciesMask); if (kind == 0 || to == 0) continue; if (GameData.LineRoot((ushort)to) != root) return null;
            var next = new FoeEvolution(GameData.Species(to), How(kind, Noir2Etendu.U16(rows, i + 2))); if (!l.Contains(next)) l.Add(next);
        }
        if (dex == Eevee && l.Count > 0 && l.All(e => e.SpeciesName != GameData.Species(Vaporeon))) l.Insert(0, new(GameData.Species(Vaporeon), How(Noir2Evolutions.Stone, WaterStone)));   // une huitième, écrite dans le code du jeu
        return l;
    }
    static string How(int kind, int n) => kind switch
    {
        32 => $"niveau {n}, le jour", 33 => $"niveau {n}, la nuit", 43 => $"niveau {n}, le soir", 35 => $"niveau {n}, sous la pluie", 36 => "bonheur, le jour", 37 => "bonheur, la nuit", 39 => "bonheur", 38 => "en marchant",
        41 => SpeciesFacts.How(20, n, EntityContext.Gen5), 42 => "bonheur, avec une attaque Fée", 44 => SpeciesFacts.How(8, n, EntityContext.Gen5), _ => SpeciesFacts.How(kind, n, EntityContext.Gen5),
    };
}
