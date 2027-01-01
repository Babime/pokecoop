using PKHeX.Core;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon;

interface IBattleRules
{
    MatchupMove? Rate(int move, IndividualValues? ivs, IReadOnlyList<int[]> foes);
    MatchupFoe Describe(Active foe);
}

/// <summary>Attaques d'une ROM dont les types sont ceux d'origine. Une ROM aux types modifiés n'en a pas : mieux vaut ne rien dire que se tromper.</summary>
sealed class BattleRules : IBattleRules
{
    readonly int _gen; readonly string _code; readonly byte[] _type, _power; // puissance 0 : attaque de statut
    public SpeciesFacts Facts { get; }
    BattleRules(int gen, string code, byte[] type, byte[] power, SpeciesFacts facts) { _gen = gen; _code = code; _type = type; _power = power; Facts = facts; }

    /// <summary>Lit et compare toutes les espèces et toutes les attaques. Null au moindre écart. À faire hors du fil d'émulation.</summary>
    public static BattleRules? Read(RomImage rom, int gen, string code, bool alt)
    {
        int count = gen switch { 3 => 354, 4 => 467, _ => 559 }; var type = new byte[count + 1]; var power = new byte[count + 1]; var facts = new SpeciesFacts(gen, alt);
        if (gen == 3 ? !ReadGba(rom, type, power) || !GbaSpecies(rom, facts) || !GbaChart(rom) : !ReadDs(rom, gen, code, alt, type, power, facts)) return null;
        var context = gen switch { 3 => EntityContext.Gen3, 4 => EntityContext.Gen4, _ => EntityContext.Gen5 };
        for (ushort i = 1; i <= count; i++) if (type[i] != MoveInfo.GetType(i, context) && !(i == Curse && gen < 5 && type[i] == NoType)) return null;
        return new(gen, code, type, power, facts);
    }
    const byte NoType = 0xFF; const int Curse = 174;
    static byte Modern(int raw) => GameData.TypeFromGen3(raw) is >= 0 and var t ? (byte)t : NoType;

    // ---- GBA : tables en clair dans la ROM ---------------------------------------------------------
    static ReadOnlySpan<byte> Pound => [0x00, 40, 0, 100, 35, 0, 0, 0, 0x33, 0, 0, 0, 0x2B, 50, 1, 100, 25];
    static ReadOnlySpan<byte> Bulbasaur => [45, 49, 49, 45, 65, 65];
    static long Find(RomImage rom, ReadOnlySpan<byte> what) => rom.Length is > 0 and < int.MaxValue ? rom.At(0, (int)rom.Length).IndexOf(what) : -1;
    static bool ReadGba(RomImage rom, byte[] type, byte[] power)
    {
        // Rouge Feu, Vert Feuille et Émeraude donnent l'adresse dans leur en-tête ; Rubis et Saphir, non.
        uint t = rom.Gba32(0x080001CC); long at = rom.IsGba(t, 12 * type.Length) && rom.Gba(t + 12, 5).SequenceEqual(Pound[..5]) ? t - 0x08000000L : Find(rom, Pound) - 12;
        for (int i = 1; i < type.Length; i++) { var m = at < 0 ? default : rom.At(at + i * 12, 12); if (m.IsEmpty) return false; power[i] = m[1]; type[i] = Modern(m[2]); }
        return true;
    }
    static bool GbaSpecies(RomImage rom, SpeciesFacts facts)
    {
        uint p = rom.Gba32(0x080001BC); long at = rom.IsGba(p, 28 * 412) && rom.Gba(p + 28, 1) is { IsEmpty: false } ? p - 0x08000000L : Find(rom, Bulbasaur) - 28; if (at < 0) return false; long evolutions = Find(rom, SpeciesFacts.GbaStart) - SpeciesFacts.GbaSize;
        for (ushort s = 1; s <= 411; s++)
        {
            if (s is > 251 and < 277) continue; var b = rom.At(at + s * 28, 8); if (b.IsEmpty) return false;
            var dex = SpeciesConverter.GetNational3(s); var want = PersonalTable.E.GetFormEntry(dex, 0); if (Modern(b[6]) != want.Type1 || Modern(b[7]) != want.Type2) return false;
            facts.Compare(dex, b); if (evolutions >= 0) facts.CompareEvolutions(dex, rom.At(evolutions + s * SpeciesFacts.GbaSize, SpeciesFacts.GbaSize), 8, SpeciesConverter.GetNational3);
        }
        return true;
    }
    static bool GbaChart(RomImage rom) => Find(rom, TypeChart.ListStart) is >= 0 and var at && TypeChart.IsList(rom.At(at, TypeChart.ListSize));

    // ---- DS : archives de la cartouche. La table des types, elle, se vérifie en mémoire (voir DsActive) ----
    static bool ReadDs(RomImage rom, int gen, string code, bool alt, byte[] type, byte[] power, SpeciesFacts facts)
    {
        string game = code.Length >= 3 ? code[..3] : "";
        var (moves, species) = gen == 5 ? ("a/0/2/1", "a/0/1/6") : alt ? ("a/0/1/1", "a/0/0/2") : game switch
        {
            "CPU" => ("poketool/waza/pl_waza_tbl.narc", "poketool/personal/pl_personal.narc"),
            "APA" => ("poketool/waza/waza_tbl.narc", "poketool/personal_pearl/personal.narc"), _ => ("poketool/waza/waza_tbl.narc", "poketool/personal/personal.narc"),
        };
        if (rom.NdsFile(moves) is not { } mf || rom.NdsFile(species) is not { } sf) return false; var ml = RomImage.Narc(mf); var sl = RomImage.Narc(sf); IPersonalTable known = GameData.Table(gen, alt);
        var el = rom.NdsFile(gen == 5 ? "a/0/1/9" : alt ? "a/0/3/4" : "poketool/personal/evo.narc") is { } ef ? RomImage.Narc(ef) : [];
        if (ml.Count < type.Length || sl.Count <= known.MaxSpeciesID) return false;
        for (int i = 1; i < type.Length; i++)
        {
            var m = ml[i]; if (m.Count < 6) return false;
            bool status = gen == 5 ? m[2] == 0 : m[2] == 2; type[i] = gen == 5 ? m[0] : Modern(m[4]); power[i] = status ? (byte)0 : Math.Max((byte)1, m[3]);
        }
        for (ushort s = 1; s <= known.MaxSpeciesID; s++)
        {
            var b = sl[s]; if (b.Count < 8) return false; var want = known.GetFormEntry(s, 0);
            if ((gen == 5 ? b[6] : Modern(b[6])) != want.Type1 || (gen == 5 ? b[7] : Modern(b[7])) != want.Type2) return false;
            facts.Compare(s, b); if (s < el.Count) facts.CompareEvolutions(s, el[s], 6, x => x);
        }
        return true;
    }

    // ---- Résultat ---------------------------------------------------------------------------------------
    /// <summary>Dégâts fixes et K.O. en un coup : le type ne compte que s'il protège entièrement.</summary>
    internal static readonly HashSet<int> Fixed = [12, 32, 49, 68, 69, 82, 90, 101, 149, 162, 243, 283, 329, 368, 515];
    /// <summary>Type variable selon l'objet, la météo ou le jeu : Patience, Lutte, Ball'Météo, Don Naturel, Jugement, Techno-Buster.</summary>
    internal static readonly HashSet<int> Unsure = [117, 165, 311, 363, 449, 546];
    /// <summary>Sans type avant la génération 5 : Prescience, Baston, Carnareket.</summary>
    static readonly HashSet<int> OldTypeless = [248, 251, 353];

    public MatchupMove? Rate(int move, IndividualValues? ivs, IReadOnlyList<int[]> foes)
    {
        if (move <= 0 || move >= _type.Length) return null;
        int type = _type[move]; if (move == HiddenPower) type = ivs is { } v ? HiddenType(v) : NoType;
        bool rated = _power[move] > 0 && type < TypeChart.Count && !Unsure.Contains(move) && !(_gen < 5 && OldTypeless.Contains(move));
        return new(GameData.Move(move, _code), type == NoType ? "" : GameData.Type(type), !rated ? null : [.. foes.Select(f => TypeChart.Against(type, f) is var x && x > 0 && Fixed.Contains(move) ? 1 : x)]);
    }
    /// <summary>L'attaque fait des dégâts, même fixes.</summary>
    public bool Hits(int move) => move > 0 && move < _power.Length && _power[move] > 0;
    /// <summary>Fiche d'un adversaire : ce que l'on sait de son espèce, jamais de ce Pokémon-là.</summary>
    public MatchupFoe Describe(Active foe)
    {
        var taken = Enumerable.Range(0, TypeChart.Count).Select(t => new TypeEffect(GameData.Type(t), TypeChart.Against(t, foe.Types))).Where(e => e.Times != 1).OrderByDescending(e => e.Times).ToArray();
        return new(foe.Name, [.. foe.Types.Select(GameData.Type)]) { Dex = foe.Dex, Taken = taken, BaseStats = Facts.Stats(foe.Dex), Evolutions = Facts.Evolutions(foe.Dex) };
    }
    internal const int HiddenPower = 237;
    internal static int HiddenType(IndividualValues v) => 1 + ((v.Hp & 1) | (v.Attack & 1) << 1 | (v.Defense & 1) << 2 | (v.Speed & 1) << 3 | (v.SpecialAttack & 1) << 4 | (v.SpecialDefense & 1) << 5) * 15 / 63;
}

/// <summary>Un Pokémon sur le terrain, tel que le combat le décrit.</summary>
readonly record struct Active(string Name, int[] Types, ushort[] Moves, IndividualValues? IVs, ushort Dex = 0);

/// <summary>Prépare l'indicateur : règles de la ROM lues une fois à part, résultat refait seulement quand le terrain change.</summary>
sealed class MatchupBuilder(RomImage rom, int gen, string code, bool alt, Func<RomImage, IBattleRules?>? custom = null)
{
    readonly Task<IBattleRules?> _rules = Task.Run(() => custom != null ? custom(rom) : BattleRules.Read(rom, gen, code, alt));
    readonly List<int> _seen = []; Matchup? _last; int _hold;
    /// <summary>Relevés gardés quand un camp est vide : un K.O. est noté avant d'être montré, l'indicateur n'a pas à l'annoncer.</summary>
    const int Hold = 20;
    public void Reset() => _last = null;
    /// <summary>Les règles sont lues et d'origine.</summary>
    public bool Ready => _rules.IsCompletedSuccessfully && _rules.Result != null;
    /// <param name="split">Catégories modernes en service dans cette partie, ou null.</param>
    public Matchup? Build(IReadOnlyList<Active> mine, IReadOnlyList<Active> foes, Categories.IMoveSplit? split = null)
    {
        if (!Ready) return null; if (mine.Count == 0 || foes.Count == 0) return _hold > 0 && --_hold > 0 ? _last : _last = null;
        _hold = Hold;
        var now = new List<int> { (Names.English ? 1 : 0) + (split != null ? 2 : 0) }; foreach (var a in mine.Concat(foes)) { now.Add(-1); now.AddRange(a.Name.Select(c => (int)c)); now.AddRange(a.Types); foreach (var m in a.Moves) now.Add(m); }
        if (_last != null && _last.Mine.Count == mine.Count && now.SequenceEqual(_seen)) return _last;
        _seen.Clear(); _seen.AddRange(now); var types = foes.Select(f => f.Types).ToArray();
        return _last = new([.. foes.Select(_rules.Result!.Describe)],
            [.. mine.Select(a => new MatchupMon(a.Name, [.. a.Moves.Select(m => Rate(m, a.IVs)).OfType<MatchupMove>()]))]);
        MatchupMove? Rate(int move, IndividualValues? ivs) { var r = _rules.Result!.Rate(move, ivs, types); return r != null && split != null && _rules.Result is BattleRules rules && rules.Hits(move) ? r with { Physical = split.Physical(move) } : r; }
    }
}
