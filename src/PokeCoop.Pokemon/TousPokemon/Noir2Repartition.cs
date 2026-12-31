using PKHeX.Core;
namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>Où un même Pokémon d'origine est toujours remplacé par le même.</summary>
public enum WildScope { Group, Set, Slot, Place, Game }
/// <summary>Légendaires sauvages : aucun, seulement dans les rencontres rares de fin d'aventure, ou partout.</summary>
public enum WildLegends { None, Rare, Anywhere }
public enum StageRule { Free, Basic, Same }
public enum WildTypes { Free, Theme, Primary }
public enum StarterRule { TwoEvolutions, Basic, Any }
public enum StarterTypes { Free, FireWaterGrass, Triangle, Unique, Single }
/// <summary>Types des équipes : libres, celui d'origine quand l'équipe en avait un, le type principal de chacun, un type par dresseur, ou un type par champion et membre du Conseil 4.</summary>
public enum TeamTypes { Free, Keep, Primary, Theme, BossTheme }

/// <summary>Comment répartir toutes les espèces. Les valeurs de départ servent quand le joueur n'a pas choisi de mélange. Même graine et mêmes valeurs : même jeu sur tous les PC.</summary>
public sealed record Repartition(long Seed)
{
    /// <summary>Un Pokémon en remplace un autre de puissance comparable : chez les sauvages, chez les dresseurs.</summary>
    public bool WildStrength { get; init; } = true; public bool TeamStrength { get; init; } = true;
    public WildScope Scope { get; init; } = WildScope.Group; public WildLegends Legends { get; init; } = WildLegends.Rare; public StageRule WildStage { get; init; } public WildTypes WildTypes { get; init; }
    public bool TeamLegends { get; init; } public TeamTypes Teams { get; init; } = TeamTypes.Keep; public bool Evolved { get; init; } public bool RivalKeepsStarter { get; init; } = true;
    public StarterRule Starters { get; init; } public StarterTypes StarterTypes { get; init; } = StarterTypes.Triangle; public int StarterType { get; init; } = -1;
    public bool StarterOneType { get; init; } public bool StarterLegends { get; init; } public int StarterMin { get; init; } public int StarterMax { get; init; }
    /// <summary>Numéros nationaux imposés aux trois starters ; 0 : au hasard.</summary>
    public IReadOnlyList<int> Chosen { get; init; } = [0, 0, 0];
    public bool Forms { get; init; } = true;
    /// <summary>Générations écartées par le joueur.</summary>
    public IReadOnlyList<int> Without { get; init; } = [];
}

/// <summary>Hasard qui dépend seulement de la graine, le même avec toutes les versions de Windows et de .NET.</summary>
sealed class Draw(long seed, ulong stream)
{
    ulong _s = unchecked((ulong)seed * 0x9E3779B97F4A7C15 ^ stream * 0xD1B54A32D192ED03);
    public int Next(int n) { ulong z = _s = unchecked(_s + 0x9E3779B97F4A7C15); z = unchecked((z ^ z >> 30) * 0xBF58476D1CE4E5B9); z = unchecked((z ^ z >> 27) * 0x94D049BB133111EB); return (int)((z ^ z >> 31) % (ulong)n); }
    public T Pick<T>(IReadOnlyList<T> l) => l[Next(l.Count)];
    public List<T> Shuffle<T>(IEnumerable<T> items) { var l = items.ToList(); for (int i = l.Count - 1; i > 0; i--) { int k = Next(i + 1); (l[i], l[k]) = (l[k], l[i]); } return l; }
}

/// <summary>Répartit toutes les espèces entre sauvages, starters et dresseurs, par-dessus les fichiers de Noir 2, mélangés ou non.</summary>
sealed class Noir2Placement
{
    public const string Encounters = "a/1/2/7", Hollows = "a/2/7/3", Areas = "a/1/7/6", Zones = "a/0/1/2", Trainers = "a/0/9/1", Teams = "a/0/9/2", Scripts = "a/0/5/6", Story = "a/0/0/3", StarterPictures = "a/2/0/2", Pictures = "a/0/0/4";
    const int Fairy = 17, OldEnd = 650, FirstNew = 710, Season = 232, Rates = 8, Places = 56, MaxLevel = 100;

    /// <summary>File : sa fiche. Id : numéro interne, celui des cartes et des équipes. Stage : rang dans sa famille. After : évolutions qui lui restent.</summary>
    internal sealed class Mon(int file, int id, int form, int dex, int strength, int type1, int type2, bool legend)
    {
        public readonly int File = file, Id = id, Form = form, Dex = dex, Strength = strength, Type1 = type1, Type2 = type2; public readonly bool Legend = legend; public int Stage, After; public Mon? From; public readonly List<(Mon To, int Level)> Next = [];
        public bool Has(int type) => Type1 == type || Type2 == type; public int Wild => Id | Form << 11;
        public Mon Line => From?.Line ?? this;
    }
    readonly Repartition _r; readonly Dictionary<int, Mon> _byFile = []; readonly List<Mon> _all; readonly Dictionary<int, (int Strength, int Type1, int Type2, int Stage)> _old = []; readonly byte[][] _stats; readonly Func<int, int, int> _chart; readonly HashSet<Mon> _placed = [];
    /// <summary>Espèces placées quelque part, et celles qui n'ont pas trouvé de place.</summary>
    public IReadOnlyCollection<Mon> Placed => _placed; public IEnumerable<Mon> Missing => _all.Where(m => !_placed.Contains(m)); public IReadOnlyList<Mon> StarterMons { get; private set; } = [];

    /// <param name="mons">Numéro national, forme, fiche et numéro interne de chaque Pokémon.</param>
    /// <param name="original">Fiches de Noir 2, pour la force de celui qu'on remplace.</param>
    /// <param name="chart">Efficacité d'un type sur un autre : 0, 2, 4 ou 8.</param>
    public Noir2Placement(Repartition r, IReadOnlyList<(int Dex, int Form, int File, int Id)> mons, IReadOnlyList<byte[]> stats, IReadOnlyList<byte[]> evolutions, IReadOnlyList<byte[]> original, Func<int, int, int> chart)
    {
        _r = r; _stats = [.. stats]; _chart = chart; var by = new Dictionary<(int, int), Mon>();
        foreach (var (dex, form, file, id) in mons) { var s = stats[file]; by[(id, form)] = _byFile[file] = new(file, id, form, dex, Total(s), s[6], s[7], GameData.IsLegendary((ushort)dex) || SpeciesCategory.IsUltraBeast((ushort)dex)); }
        foreach (var m in _byFile.Values.OrderBy(m => m.File))
            for (int i = 0; i + 6 <= evolutions[m.File].Length; i += 6)
            {
                int kind = Noir2Etendu.U16(evolutions[m.File], i), target = Noir2Etendu.U16(evolutions[m.File], i + 4); if (kind == 0 || target == 0) continue; int id = target & 0x7FF, form = target >> 11; form = form == 0 ? m.Form : form - 1;
                if (!by.TryGetValue((id, form), out var to) && !by.TryGetValue((id, 0), out to) || to == m || Before(m, to)) continue; if (m.Next.All(n => n.To != to)) m.Next.Add((to, kind == 4 ? Noir2Etendu.U16(evolutions[m.File], i + 2) : 0)); to.From ??= m;
            }
        foreach (var m in _byFile.Values) for (var p = m.From; p != null; p = p.From) p.After = Math.Max(p.After, ++m.Stage);
        for (int i = 1; i < OldEnd && i < original.Count; i++) if (_byFile.TryGetValue(i, out var m)) _old[i] = (Total(original[i]), original[i][6], original[i][7], m.Stage);
        _all = [.. _byFile.Values.Where(m => (m.Form == 0 || r.Forms && Regional(m.Dex, m.Form)) && !r.Without.Contains(Generation(m))).OrderBy(m => m.File)];
        if (_all.Count == 0) throw new InvalidDataException("Ces réglages n'autorisent aucun Pokémon.");
    }
    /// <summary>Un mélange d'évolutions peut boucler : le lien qui refermerait la boucle est ignoré.</summary>
    static bool Before(Mon m, Mon to) { for (var p = m.From; p != null; p = p.From) if (p == to) return true; return false; }
    static int Total(byte[] s) => s[0] + s[1] + s[2] + s[3] + s[4] + s[5];
    static int Generation(Mon m) => m.Form > 0 ? 0 : m.Dex switch { <= 151 => 1, <= 251 => 2, <= 386 => 3, <= 493 => 4, <= 649 => 5, _ => 6 };

    // ---- Formes régionales ---------------------------------------------------------------------------
    static readonly GameStrings English = GameInfo.GetStrings("en");
    static readonly EntityContext[] Eras = [EntityContext.Gen7, EntityContext.Gen8, EntityContext.Gen8a, EntityContext.Gen9];
    /// <summary>Les formes qui vivent dans la nature : Alola, Galar, Hisui, Paldea, et les tailles de Pitrouille. Ni Méga, ni Gigamax, ni forme de combat.</summary>
    internal static bool Regional(int dex, int form)
    {
        if (dex is 710 or 711) return form < 4; if (dex == 128) return form < 4; if (dex == 25) return false;
        foreach (var era in Eras) { var l = FormConverter.GetFormList((ushort)dex, English.types, English.forms, GameInfo.GenderSymbolASCII, era); if (form < l.Length && l[form] is "Alola" or "Galar" or "Hisui" or "Hisuian" or "Paldea" or "Paldean") return true; }
        return false;
    }

    // ---- Choix ---------------------------------------------------------------------------------------
    const int Near = 10, Far = 20;
    /// <summary>D'abord un Pokémon encore jamais placé et de force proche, puis n'importe lequel de force proche, puis le plus proche.</summary>
    Mon Choose(Draw d, IReadOnlyList<Mon> pool, int strength, bool close, Func<Mon, bool> avoid)
    {
        var free = pool.Where(m => !avoid(m)).ToList(); if (free.Count == 0) free = [.. pool];
        bool In(Mon m, int percent) => !close || Math.Abs(m.Strength - strength) * 100 <= strength * percent;
        foreach (var (percent, fresh) in new[] { (Near, true), (Far, true), (Near, false), (Far, false) }) { var l = free.Where(m => In(m, percent) && (!fresh || !_placed.Contains(m))).ToList(); if (l.Count > 0) return d.Pick(l); }
        int best = free.Min(m => Math.Abs(m.Strength - strength)); return d.Pick([.. free.Where(m => Math.Abs(m.Strength - strength) == best)]);
    }

    // ---- Sauvages ------------------------------------------------------------------------------------
    static readonly (int From, int To)[] Groups = [(0, 12), (12, 24), (24, 36), (36, 41), (41, 46), (46, 51), (51, 56)];
    /// <summary>Taches d'ombre, herbes qui bougent et clairières cachées : les rencontres rares.</summary>
    static bool Rare(int group) => group is 2 or 4 or 6 or 7;
    const int RareLevel = 30, HollowSize = 26, HollowStart = 78, HollowKinds = 3;
    sealed class Site { public required int Old, Group, File; public int Level; public List<Action<Mon>> Put = []; public Mon Mon = null!; }

    /// <summary>Pose les Pokémon sauvages et refait les zones du Pokédex.</summary>
    public void PlaceWild(IList<byte[]> files, IList<byte[]> hollows, IList<byte[]> areas, byte[] zones)
    {
        var d = new Draw(_r.Seed, 1); var sites = new Dictionary<(int, int, int), Site>(); var place = Named(zones);
        void Add(int file, int group, int index, int old, int level, Action<Mon> put)
        {
            var key = _r.Scope switch { WildScope.Game => (0, 0, old), WildScope.Place => (place.GetValueOrDefault(file, -1 - file), 0, old), WildScope.Set => (file, 0, old), WildScope.Slot => (file, group, -1 - index), _ => (file, group, old) };
            if (!sites.TryGetValue(key, out var s)) sites[key] = s = new() { Old = old, Group = group, File = file, Level = level }; else if (!Rare(group)) s.Group = group; s.Level = Math.Min(s.Level, level); s.Put.Add(put);
        }
        for (int f = 0; f < files.Count; f++)
        {
            var t = files[f] = [.. files[f]];
            for (int season = 0; season + Season <= t.Length; season += Season) for (int g = 0; g < Groups.Length; g++) for (int i = Groups[g].From; i < Groups[g].To; i++)
            { int at = season + Rates + i * 4, old = Noir2Etendu.U16(t, at) & 0x7FF; if (old != 0) Add(f, g, season * Places + i, old, t[at + 2], m => Noir2Etendu.W16(t, at, m.Wild)); }
        }
        // Clairières cachées, version Noir 2 : trois raretés, quatre fois { espèce }, puis niveaux, part de femelles et formes.
        for (int f = 0; f < hollows.Count; f++)
        {
            var t = hollows[f] = [.. hollows[f]];
            for (int k = 0; k < HollowKinds; k++)
            {
                int at = HollowStart + k * HollowSize, old = Noir2Etendu.U16(t, at); if (old is 0 or >= OldEnd) continue;
                Add(1000 + f, 7, k, old, t[at + 12], m => { int ratio = _stats[m.File][18]; for (int i = 0; i < 4; i++) { Noir2Etendu.W16(t, at + i * 2, m.Id); t[at + 16 + i] = (byte)(ratio is 0 or 255 ? 0 : ratio == 254 ? 100 : 30); t[at + 20 + i] = (byte)m.Form; } });
            }
        }
        var themes = new Dictionary<int, int>(); bool Allowed(Site s, Mon m)
        {
            var old = _old[s.Old]; if (m.Legend && (_r.Legends == WildLegends.None || _r.Legends == WildLegends.Rare && !(Rare(s.Group) && s.Level >= RareLevel))) return false;
            if (_r.WildStage == StageRule.Basic && m.Stage > 0 || _r.WildStage == StageRule.Same && m.Stage != old.Stage) return false;
            return _r.WildTypes switch { WildTypes.Primary => m.Has(old.Type1), WildTypes.Theme => m.Has(themes[s.File]), _ => true };
        }
        for (int f = 0; f < files.Count + 1000 + hollows.Count; f++) themes[f] = d.Next(Fairy + 1);
        var together = new Dictionary<(int, int), HashSet<Mon>>(); var count = new Dictionary<Mon, int>(); HashSet<Mon> Beside(Site s) => together.TryGetValue((s.File, s.Group), out var h) ? h : together[(s.File, s.Group)] = [];
        void Set(Site s, Mon m) { if (s.Mon != null) { count[s.Mon]--; Beside(s).Remove(s.Mon); } s.Mon = m; count[m] = count.GetValueOrDefault(m) + 1; Beside(s).Add(m); _placed.Add(m); }
        var order = d.Shuffle(sites.OrderBy(x => x.Key).Select(x => x.Value));
        foreach (var s in order) { var pool = _all.Where(m => Allowed(s, m)).ToList(); Set(s, Choose(d, pool.Count > 0 ? pool : _all.Where(m => !m.Legend).DefaultIfEmpty(_all[0]).ToList(), _old[s.Old].Strength, _r.WildStrength, Beside(s).Contains)); }
        // Les espèces restées sans place prennent celle d'un Pokémon présent ailleurs : d'abord celles dont toute la famille manque.
        foreach (bool family in new[] { true, false }) foreach (var m in d.Shuffle(_all))
        {
            if (_placed.Contains(m) || family && (m.Stage > 0 || _placed.Any(p => p.Line == m))) continue;
            var s = order.Where(s => count[s.Mon] > 1 && Allowed(s, m) && !Beside(s).Contains(m) && (!_r.WildStrength || m.Legend || Math.Abs(m.Strength - _old[s.Old].Strength) * 100 <= _old[s.Old].Strength * (family ? 60 : Far))).MinBy(s => Math.Abs(m.Strength - _old[s.Old].Strength)); if (s != null) Set(s, m);
        }
        foreach (var s in order) foreach (var put in s.Put) put(s.Mon);
        WriteAreas(files, areas);
    }
    static Dictionary<int, int> Named(byte[] zones)
    {
        var r = new Dictionary<int, int>(); for (int at = 0; at + 48 <= zones.Length; at += 48) if (zones[at + 20] != 0xFF) r.TryAdd(zones[at + 20], zones[at + 26]); return r;
    }

    /// <summary>Quels fichiers de rencontres chaque point du plan du Pokédex regroupe. Retrouvé en comparant les deux fichiers de Noir 2 ; le n° 0 n'est pas un lieu, il dit « zone inconnue ».</summary>
    static readonly (int Point, int[] Files)[] Map = [.. ("3:0 3|5:1|9:2 117|13:132|20:6 7|21:3 8 9|22:10 11|23:12 13 14 15 16 17 18 19|25:20 21 22|26:23 24 25 26 31 74|27:27 28 29 30|28:32 33 34 35 36|30:42|31:31 102 103|32:108 109 110|33:112 113 114 115|34:2 117|35:3 123|36:43|37:126|38:99|39:100|"
        + "40:0 3 101|41:104 105|42:106 125|43:107|44:111|45:2 116 117|46:118|47:3 119|48:120|49:121 132|50:3 122|51:124|52:106 125|53:133|54:127 133|56:96|58:97|59:98|60:3|62:4|64:5|67:128|68:44 129|69:134|70:3 130|71:37 38 39 40 41|72:44 45|73:4 46 47|"
        + "74:31 48 49 50 51 52 53 54 55 56 57 58 59 60|75:61 62 63 64 65 66 67 68 69 70 112|76:131|77:30 31 71 72 73 74 75 76 77 78 79 80|78:81 82 83|79:31 93 94|80:31 74 84 85 86 87 88 89 90 91 92 102 103").Split('|').Select(x => x.Split(':')).Select(x => (int.Parse(x[0]), x[1].Split(' ').Select(int.Parse).ToArray()))];
    const int AreaPoints = 86, OldForms = 684;
    /// <summary>Une fiche par espèce : 1 si les quatre saisons sont pareilles, puis par saison 86 points, un bit par sorte de rencontre. Les formes ajoutées comptent avec leur espèce.</summary>
    internal static void WriteAreas(IList<byte[]> files, IList<byte[]> areas)
    {
        int size = 1 + 4 * AreaPoints; var made = new Dictionary<int, byte[]>();
        foreach (var (point, from) in Map) foreach (int f in from) for (int s = 0; s < 4; s++) for (int g = 0; g < Groups.Length; g++) for (int i = Groups[g].From; i < Groups[g].To; i++)
        {
            int id = Noir2Etendu.U16(files[f], (files[f].Length >= 4 * Season ? s * Season : 0) + Rates + i * 4) & 0x7FF; if (id == 0) continue; if (!made.TryGetValue(id, out var a)) made[id] = a = new byte[size]; a[1 + s * AreaPoints + point] |= (byte)(1 << g);
        }
        for (int i = 0; i < areas.Count; i++)
        {
            if (i >= OldEnd - 1 && i < OldForms) continue; // formes d'origine : leur dessin seulement
            var a = made.GetValueOrDefault(i + 1) ?? new byte[size]; for (int s = 0; s < 4; s++) if (!a.AsSpan(1 + s * AreaPoints, AreaPoints).ContainsAnyExcept((byte)0)) a[1 + s * AreaPoints] = 1;
            a[0] = (byte)(Enumerable.Range(1, 3).All(s => a.AsSpan(1, AreaPoints).SequenceEqual(a.AsSpan(1 + s * AreaPoints, AreaPoints))) ? 1 : 0); areas[i] = a;
        }
    }

    // ---- Starters ------------------------------------------------------------------------------------
    const int StarterScript = 854, StarterText = 169, RivalText = 60, FirstStarter = 495, LastStarter = 503, CryTable = 0x2C14, DexGiven = 0x6BE; public const int CryOverlay = 316;
    static readonly int[] TextOf = [37, 36, 35]; // plante, feu, eau
    static readonly byte[] SetStep = [0x28, 0, 0xA1, 0x40, 4, 0];
    static readonly string[] TypeNames = ["Normal", "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug", "Ghost", "Steel", "Fire", "Water", "Grass", "Electric", "Psychic", "Ice", "Dragon", "Dark", "Fairy"];
    const int Fire = 9, Water = 10, Grass = 11;

    /// <summary>Choisit les trois starters. Le deuxième craint le troisième et bat le premier, comme dans le jeu, quand les types le permettent.</summary>
    public void PickStarters()
    {
        var d = new Draw(_r.Seed, 2); var r = _r; bool Fits(Mon m) => m.Form == 0 && (r.StarterLegends || !m.Legend) && (!r.StarterOneType || m.Type1 == m.Type2) && (r.StarterMin == 0 || m.Strength >= r.StarterMin) && (r.StarterMax == 0 || m.Strength <= r.StarterMax)
            && (r.Starters == StarterRule.Any || m.Stage == 0 && (r.Starters == StarterRule.Basic || m.After >= 2));
        var pool = _all.Where(Fits).ToList(); if (pool.Count < 3) pool = [.. _all.Where(m => m.Form == 0 && (r.StarterLegends || !m.Legend))]; if (pool.Count < 3) throw new InvalidDataException("Ces réglages laissent moins de trois starters possibles.");
        var chosen = r.Chosen.Select(n => n == 0 ? null : _byFile.Values.FirstOrDefault(m => m.Dex == n && m.Form == 0)).ToArray(); int single = r.StarterTypes != StarterTypes.Single ? -1 : r.StarterType >= 0 ? r.StarterType : d.Next(Fairy + 1);
        bool Beats(Mon a, Mon b) => new[] { a.Type1, a.Type2 }.Any(t => Against(t, b) > 1) && new[] { b.Type1, b.Type2 }.All(t => Against(t, a) <= 1);
        bool Good(Mon[] t) => t.Distinct().Count() == 3 && r.StarterTypes switch
        {
            StarterTypes.FireWaterGrass => t[0].Has(Grass) && t[1].Has(Fire) && t[2].Has(Water), StarterTypes.Triangle => Beats(t[1], t[0]) && Beats(t[2], t[1]) && Beats(t[0], t[2]),
            StarterTypes.Unique => t.SelectMany(m => new[] { m.Type1, m.Type2 }.Distinct()).GroupBy(x => x).All(g => g.Count() == 1), StarterTypes.Single => t.All(m => m.Has(single)), _ => true,
        };
        Mon[] trio = []; bool found = false;
        for (int tries = 0; tries < 200_000 && !found; tries++) { trio = [chosen[0] ?? d.Pick(pool), chosen[1] ?? d.Pick(pool), chosen[2] ?? d.Pick(pool)]; found = Good(trio); if (chosen.All(c => c != null)) break; }
        if (!found && trio.Distinct().Count() < 3 && chosen.Any(c => c == null)) trio = [.. chosen.Concat(d.Shuffle(pool.Except(chosen.OfType<Mon>()))).OfType<Mon>().Distinct().Take(3)];
        StarterMons = trio; foreach (var m in trio) _placed.Add(m);
    }
    double Against(int type, Mon m) => _chart(type, m.Type1) / 4.0 * (m.Type2 == m.Type1 ? 1 : _chart(type, m.Type2) / 4.0);

    /// <summary>Le choix du début : numéros, textes, images et cris. Le Pokédex national est donné avec le Pokédex, et Chacripan y est déjà vu : il se fige s'il ne contient aucun Pokémon d'Unys.</summary>
    /// <param name="pictures">Images de combat de la copie, où chaque espèce a vingt fichiers.</param>
    public void WriteStarters(IList<byte[]> scripts, IList<byte[]> story, IList<byte[]> screen, IReadOnlyList<ReadOnlyMemory<byte>> pictures, byte[] cries)
    {
        const int seen = 509, firstPicture = 15065; var s = scripts[StarterScript]; int[] old = [FirstStarter, FirstStarter + 3, FirstStarter + 6]; int changed = 0;
        for (int i = 0; i + 6 <= s.Length; i++)
        {
            // « 28 00 25 80 n » retient l'espèce choisie, « 57 00 place n » met son nom dans un texte.
            int at = s[i] == 0x28 && s[i + 1] == 0 && s[i + 2] == 0x25 && s[i + 3] == 0x80 ? i + 4 : s[i] == 0x57 && s[i + 1] == 0 && s[i + 2] is 1 or 2 or 3 ? i + 3 : -1; if (at < 0 || Array.IndexOf(old, Noir2Etendu.U16(s, at)) is not (>= 0 and var k)) continue;
            if (changed++ == 0) s = scripts[StarterScript] = [.. s]; Noir2Etendu.W16(s, at, StarterMons[k].Id);
        }
        if (changed < 12 || !s.AsSpan(DexGiven, SetStep.Length).SequenceEqual(SetStep)) throw new InvalidDataException("Le début du jeu n'est pas celui attendu.");
        // À la place d'une affectation, un saut vers la fin du fichier : elle, puis « Chacripan est vu », « Pokédex national », et retour.
        int end = s.Length; s = scripts[StarterScript] = [.. s, .. SetStep, 0xDE, 0, 0, 0, seen & 0xFF, seen >> 8, 0xC6, 1, 5, 0]; s[DexGiven] = 0x1E; s[DexGiven + 1] = 0; Noir2Etendu.W32(s, DexGiven + 2, (uint)(end - DexGiven - 6));

        var lines = Gen5Text.Read(story[StarterText]); var texts = new Dictionary<int, string>();
        for (int k = 0; k < 3; k++) { var m = StarterMons[k]; texts[TextOf[k]] = lines[TextOf[k]].Replace(new[] { "Grass", "Fire", "Water" }[k] + "-type", TypeNames[m.Type1] + "-type"); }
        story[StarterText] = Gen5Text.Replace(story[StarterText], texts);
        for (int k = 0; k < 3; k++)
        {
            int id = StarterMons[k].Id, at = id < OldEnd ? id * 20 : firstPicture + (id - FirstNew) * 20; screen[k * 2] = pictures[at + 18].ToArray(); screen[12 + k] = Inflate(pictures[at].Span); Noir2Etendu.W16(cries, CryTable + k * 2, id);
        }
    }
    /// <summary>Compression ordinaire de la DS : 0x11, taille, puis des octets ou des renvois en arrière.</summary>
    internal static byte[] Inflate(ReadOnlySpan<byte> d)
    {
        if (d.Length < 4 || d[0] != 0x11) return d.ToArray(); var r = new byte[d[1] | d[2] << 8 | d[3] << 16]; int s = 4, o = 0;
        while (o < r.Length)
        {
            int flags = d[s++];
            for (int i = 0; i < 8 && o < r.Length; i++, flags <<= 1)
            {
                if ((flags & 0x80) == 0) { r[o++] = d[s++]; continue; }
                int a = d[s++], b = d[s++], n, back;
                switch (a >> 4)
                {
                    case 0: { int c = d[s++]; n = ((a & 15) << 4 | b >> 4) + 0x11; back = ((b & 15) << 8 | c) + 1; break; }
                    case 1: { int c = d[s++], e = d[s++]; n = ((a & 15) << 12 | b << 4 | c >> 4) + 0x111; back = ((c & 15) << 8 | e) + 1; break; }
                    default: n = (a >> 4) + 1; back = ((a & 15) << 8 | b) + 1; break;
                }
                for (; n > 0 && o < r.Length; n--, o++) r[o] = r[o - back];
            }
        }
        return r;
    }

    // ---- Dresseurs -----------------------------------------------------------------------------------
    const int Rival = 161, WithMoves = 1, WithItems = 2; static readonly HashSet<string> Bosses = ["Leader", "Elite Four", "Champion"];

    /// <param name="names">Noms des dresseurs dans Noir 2 ; <paramref name="classes"/> : leurs catégories. Les rivaux ont une fiche par starter possible.</param>
    public void PlaceTeams(IList<byte[]> trainers, IList<byte[]> teams, IReadOnlyList<string> names, IReadOnlyList<string> classes, IReadOnlyList<byte[]> learned, IReadOnlyList<byte[]> records)
    {
        var d = new Draw(_r.Seed, 3); var pool = _all.Where(m => _r.TeamLegends || !m.Legend).ToList(); if (pool.Count == 0) pool = _all;
        for (int t = 0; t < trainers.Count; t++)
        {
            int flags = trainers[t][0], count = trainers[t][3], size = 8 + ((flags & WithItems) != 0 ? 2 : 0) + ((flags & WithMoves) != 0 ? 8 : 0); if (count == 0 || teams[t].Length < count * size) continue; var team = teams[t] = [.. teams[t]];
            var old = Enumerable.Range(0, count).Select(i => (int)Noir2Etendu.U16(team, i * size + 4)).ToArray(); if (old.Any(o => !_old.ContainsKey(o))) continue;
            bool boss = Bosses.Contains(classes[trainers[t][1]]); int shared = Enumerable.Range(0, Fairy + 1).Where(x => old.All(o => _old[o].Type1 == x || _old[o].Type2 == x)).DefaultIfEmpty(-1).First();
            int theme = _r.Teams switch { TeamTypes.Keep or TeamTypes.Primary when boss || count > 1 => shared, TeamTypes.Theme => d.Next(Fairy + 1), TeamTypes.BossTheme when boss => d.Next(Fairy + 1), _ => -1 }; var had = new HashSet<Mon>();
            for (int i = 0; i < count; i++)
            {
                int at = i * size, level = Math.Clamp((int)team[at + 2], 1, MaxLevel); Mon m;
                if (_r.RivalKeepsStarter && old[i] is >= FirstStarter and <= LastStarter)
                {
                    // Même étape que le starter d'origine : le rival garde celui qu'il a pris au début, évolué.
                    m = StarterMons[(old[i] - FirstStarter) / 3]; for (int step = (old[i] - FirstStarter) % 3; step > 0 && m.Next.Count > 0; step--) m = m.Next[0].To;
                }
                else
                {
                    int type = theme >= 0 ? theme : _r.Teams == TeamTypes.Primary ? _old[old[i]].Type1 : -1; var own = type < 0 ? pool : pool.Where(x => x.Has(type)).ToList(); if (own.Count == 0) own = pool;
                    m = Choose(d, own, _old[old[i]].Strength, _r.TeamStrength, had.Contains); if (_r.Evolved) while (m.Next.Where(n => n.Level > 0 ? level >= n.Level : level >= 36).Select(n => n.To).FirstOrDefault() is { } up) m = up;
                }
                had.Add(m); _placed.Add(m); team[at + 1] = (byte)((team[at + 1] & 0xF0) != 0 ? 0x10 : 0); Noir2Etendu.W16(team, at + 4, m.Id); Noir2Etendu.W16(team, at + 6, m.Form);
                if ((flags & WithMoves) != 0) { var moves = Moves(m, level, learned[m.File], records); for (int k = 0; k < 4; k++) Noir2Etendu.W16(team, at + size - 8 + k * 2, k < moves.Count ? moves[k] : 0); }
            }
        }
    }
    /// <summary>Quatre attaques qu'il connaît à ce niveau : les plus fortes de types différents, puis les dernières apprises.</summary>
    static List<int> Moves(Mon m, int level, byte[] learned, IReadOnlyList<byte[]> records)
    {
        var known = new List<int>(); for (int i = 0; i + 4 <= learned.Length && Noir2Etendu.U16(learned, i) is var move && move != 0xFFFF; i += 4) if (Noir2Etendu.U16(learned, i + 2) <= level) { known.Remove(move); known.Add(move); }
        int Force(int x) { var a = records[x]; int precision = Math.Min((int)a[4], 100); return a[2] == 0 || a[3] <= 1 ? 0 : a[3] * precision * (m.Has(a[0]) ? 3 : 2) * Math.Max(1, a[7] & 15); }
        var r = new List<int>(); foreach (var x in known.Where(x => Force(x) > 0).OrderByDescending(Force).ThenBy(x => x)) if (r.Count < 3 && r.All(y => records[y][0] != records[x][0])) r.Add(x);
        foreach (var x in Enumerable.Reverse(known)) if (r.Count < 4 && !r.Contains(x)) r.Add(x); return r;
    }
}
