using PKHeX.Core;
namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>
/// Attaques récentes que Boundless n'a pas (table Noir2Attaques.txt) : leur fiche, leur nom, leur description, l'animation d'une attaque proche, et la règle d'une attaque existante quand il en faut une.
/// Puis chaque espèce apprend les attaques récentes de sa dernière apparition officielle (tables de PKHeX), au même niveau.
/// </summary>
static class Noir2Attaques
{
    /// <param name="Simplified">Une partie de l'effet officiel manque : l'attaque marche comme une attaque proche de Noir 2.</param>
    /// <param name="Model">Attaque dont la fiche est copiée, puis corrigée par <paramref name="Head"/> et <paramref name="Bytes"/>.</param>
    /// <param name="Rule">Attaque dont le code d'effet sert aussi à celle-ci ; 0 : la fiche suffit.</param>
    internal sealed record Added(int Id, bool Simplified, string Name, int Model, int Animation, int Rule, int[] Head, (int At, byte Value)[] Bytes, string Text);
    internal static readonly IReadOnlyList<Added> All = Load();

    internal const string Records = "a/0/2/1", Animations = "a/0/6/5", Eggs = "a/1/2/4";
    /// <summary>Overlay des règles de combat, et sa table d'origine { attaque, fonction }.</summary>
    public const int BattleOverlay = 167; const uint OldRules = 0x021DA0B4; const int OldRuleCount = 0x102;
    /// <summary>Première attaque récente, et nombre d'attaques qu'une liste peut contenir.</summary>
    internal const int FirstNew = 560, MaxLearned = 25, MaxEggs = 23;
    const int NameText = 403, DescriptionText = 402, UsedText = 16, Pattern = 585 /* Moonblast */, LineWidth = 37;
    // Morceau de programme chargé en combat, rangé avec les animations : en-tête de 16 octets, code, adresses de ses fonctions, places à corriger selon l'endroit où il est chargé.
    const int Module = 844, ModuleHead = 16; const uint ModuleBase = 0x02400000; const int AnimationTable = 0x1B0C, AnimationCount = 0x1B06, AnimationRow = 6, RuleTable = 0x1CF8;

    static Added[] Load()
    {
        using var s = new StreamReader(typeof(Noir2Attaques).Assembly.GetManifestResourceStream("tous.attaques.txt")!); var r = new List<Added>();
        while (s.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue; var p = line.Split(';', 8);
            r.Add(new(int.Parse(p[0].TrimEnd('~')), p[0].EndsWith('~'), p[1], int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]), [.. p[5].Split(' ').Select(int.Parse)],
                [.. p[6].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).Select(x => (int.Parse(x[0]), byte.Parse(x[1])))], p[7]));
        }
        return [.. r];
    }

    public static void AddRecords(IList<byte[]> records)
    {
        foreach (var a in All)
        {
            var d = (byte[])records[a.Model].Clone(); d[0] = (byte)a.Head[0]; for (int i = 1; i < 6; i++) d[i + 1] = (byte)a.Head[i]; // type, puis catégorie, puissance, précision, PP, priorité
            foreach (var (at, value) in a.Bytes) d[at] = value; records[a.Id] = d;
        }
    }

    public static void AddTexts(IList<byte[]> texts)
    {
        var used = Gen5Text.Read(texts[UsedText]); string pattern = Gen5Text.Read(texts[NameText])[Pattern]; var lines = new Dictionary<int, string>();
        foreach (var a in All) for (int k = 0; k < 3; k++) lines[a.Id * 3 + k] = used[Pattern * 3 + k].Replace(pattern, a.Name);
        texts[UsedText] = Gen5Text.Replace(texts[UsedText], lines);
        texts[NameText] = Gen5Text.Replace(texts[NameText], All.ToDictionary(a => a.Id, a => a.Name)); texts[DescriptionText] = Gen5Text.Replace(texts[DescriptionText], All.ToDictionary(a => a.Id, a => Wrap(a.Text)));
    }
    internal static string Wrap(string text)
    {
        var r = new System.Text.StringBuilder(); int width = 0;
        foreach (var w in text.Split(' ')) { if (width > 0) { bool same = width + 1 + w.Length <= LineWidth; r.Append(same ? ' ' : Gen5Text.NewLine); width = same ? width + 1 : 0; } r.Append(w); width += w.Length; }
        return r.ToString();
    }

    /// <summary>Allonge les deux tables du morceau de programme : l'animation et la règle de chaque attaque ajoutée.</summary>
    /// <param name="battle">Overlay <see cref="BattleOverlay"/>, chargé à <paramref name="address"/>.</param>
    public static void AddRules(IList<byte[]> animations, ReadOnlySpan<byte> battle, uint address)
    {
        var d = animations[Module]; int size = I32(d, 4), functions = I32(d, 8), moved = I32(d, 12); var code = new List<byte>(d.AsSpan(ModuleHead, size).ToArray());
        var fixes = Enumerable.Range(0, moved).Select(i => Noir2Etendu.U16(d, ModuleHead + size + functions * 4 + i * 2)).ToList(); void Add16(int v) { code.Add((byte)v); code.Add((byte)(v >> 8)); } void Add32(uint v) { Add16((int)(v & 0xFFFF)); Add16((int)(v >> 16)); }
        void Align() { while (code.Count % 4 != 0) code.Add(0); } int Table(int literal) => (int)(Noir2Etendu.U32(d, ModuleHead + literal) - ModuleBase); var at = new Dictionary<int, uint>();

        int anim = Table(AnimationTable), count = d[ModuleHead + AnimationCount]; Align(); at[AnimationTable] = (uint)code.Count; code.AddRange(d.AsSpan(ModuleHead + anim, count * AnimationRow).ToArray());
        foreach (var a in All) { Add16(a.Id); Add16(a.Animation); Add16(0); } // 0 : images de l'animation d'origine
        count += All.Count; if (count > byte.MaxValue) throw new InvalidDataException("Trop d'animations.");

        var rules = new Dictionary<uint, (uint Code, bool Moves)>(); for (int i = 0; i < OldRuleCount; i++) { int o = (int)(OldRules - address) + i * 8; rules[Noir2Etendu.U32(battle, o)] = (Noir2Etendu.U32(battle, o + 4), false); }
        var rows = new List<(uint Move, uint Code, bool Moves)>(); for (int o = ModuleHead + Table(RuleTable); Noir2Etendu.U32(d, o) is var move && move != 0; o += 8) { var row = (move, Noir2Etendu.U32(d, o + 4), fixes.Contains((ushort)((o + 4 - ModuleHead) / 4))); rows.Add(row); rules[move] = (row.Item2, row.Item3); }
        foreach (var a in All) if (a.Rule != 0) { var rule = rules[(uint)a.Rule]; rows.Add(((uint)a.Id, rule.Code, rule.Moves)); }
        Align(); at[RuleTable] = (uint)code.Count; foreach (var (move, function, moves) in rows) { Add32(move); if (moves) fixes.Add((ushort)(code.Count / 4)); Add32(function); } Add32(0); Add32(0);

        var made = new byte[Math.Max(d.Length, ModuleHead + code.Count + functions * 4 + fixes.Count * 2 + 3 & ~3)]; d.AsSpan(0, ModuleHead).CopyTo(made); code.CopyTo(made, ModuleHead); made[ModuleHead + AnimationCount] = (byte)count;
        foreach (var (literal, table) in at) Noir2Etendu.W32(made, ModuleHead + literal, ModuleBase + table);
        Noir2Etendu.W32(made, 4, (uint)code.Count); Noir2Etendu.W32(made, 12, (uint)fixes.Count); int end = ModuleHead + code.Count; d.AsSpan(ModuleHead + size, functions * 4).CopyTo(made.AsSpan(end)); end += functions * 4;
        foreach (var fix in fixes) { Noir2Etendu.W16(made, end, fix); end += 2; } animations[Module] = made;
    }
    /// <summary>Animation de chaque attaque récente, lue dans le morceau de programme. Pour le contrôle.</summary>
    internal static Dictionary<int, int> Animated(byte[] module)
    {
        int at = ModuleHead + (int)(Noir2Etendu.U32(module, ModuleHead + AnimationTable) - ModuleBase); return Enumerable.Range(0, module[ModuleHead + AnimationCount]).Select(i => at + i * AnimationRow).ToDictionary(o => (int)Noir2Etendu.U16(module, o), o => (int)Noir2Etendu.U16(module, o + 2));
    }
    static int I32(byte[] d, int at) => (int)Noir2Etendu.U32(d, at);

    // ---- Qui les apprend ---------------------------------------------------------------------------
    /// <param name="mons">Numéro national, forme et fiche de chaque Pokémon.</param>
    public static void Teach(IReadOnlyList<(int Dex, int Form, int File, int Id)> mons, IReadOnlyList<byte[]> records, IList<byte[]> learned, IList<byte[]> eggs)
    {
        bool New(int m) => m >= FirstNew && m < records.Count && records[m][5] > 0; // sans PP : place vide
        foreach (var (dex, form, file, id) in mons)
        {
            if (Official(dex, form) is not { } o) continue; var list = new List<(int Move, int Level)>(); var d = learned[file]; for (int i = 0; i + 4 <= d.Length && Noir2Etendu.U16(d, i) != 0xFFFF; i += 4) list.Add((Noir2Etendu.U16(d, i), Noir2Etendu.U16(d, i + 2)));
            var add = o.Moves.Where(x => New(x.Move) && list.All(l => l.Move != x.Move)).DistinctBy(x => x.Move).ToList();
            if (add.Count > 0)
            {
                foreach (var x in add)
                {
                    // Liste pleine : cède la place une attaque présente deux fois, sinon la plus ancienne des attaques d'origine du niveau 1.
                    if (list.Count >= MaxLearned) { int free = list.FindIndex(l => list.Count(k => k.Move == l.Move) > 1); if (free < 0) free = list.FindIndex(l => l.Level == 1 && l.Move < FirstNew); if (free < 0) continue; list.RemoveAt(free); }
                    int at = list.FindIndex(l => l.Level > x.Level); list.Insert(at < 0 ? list.Count : at, x);
                }
                var made = new byte[list.Count * 4 + 4]; for (int i = 0; i < list.Count; i++) { Noir2Etendu.W16(made, i * 4, list[i].Move); Noir2Etendu.W16(made, i * 4 + 2, list[i].Level); } Noir2Etendu.W32(made, list.Count * 4, 0xFFFFFFFF); learned[file] = made;
            }
            if (form != 0 || id >= eggs.Count) continue; var e = eggs[id]; int had = e.Length < 2 ? 0 : Noir2Etendu.U16(e, 0); if (had == 0) continue; var all = Enumerable.Range(0, had).Select(i => (int)Noir2Etendu.U16(e, 2 + i * 2)).ToList();
            all.AddRange(o.Eggs.Where(m => New(m) && !all.Contains(m)).Distinct().Take(MaxEggs - had)); if (all.Count == had) continue;
            var eggList = new byte[2 + all.Count * 2]; Noir2Etendu.W16(eggList, 0, all.Count); for (int i = 0; i < all.Count; i++) Noir2Etendu.W16(eggList, 2 + i * 2, all[i]); eggs[id] = eggList;
        }
    }

    /// <summary>Attaques par niveau (0 : en évoluant) et d'œuf dans le jeu le plus récent où ce Pokémon existe ; null s'il n'est dans aucun depuis Ultra-Soleil.</summary>
    internal static (List<(int Move, int Level)> Moves, int[] Eggs)? Official(int dex, int form)
    {
        ushort s = (ushort)dex; byte f = (byte)form;
        if (Has(PersonalTable.SV)) return (List(LearnSource9SV.Instance.GetLearnset(s, f)), Array(LearnSource9SV.Instance.GetEggMoves(s, f)));
        if (Has(PersonalTable.LA)) return (List(LearnSource8LA.Instance.GetLearnset(s, f)), []);
        if (Has(PersonalTable.SWSH)) return (List(LearnSource8SWSH.Instance.GetLearnset(s, f)), Array(LearnSource8SWSH.Instance.GetEggMoves(s, f)));
        if (Has(PersonalTable.USUM)) return (List(LearnSource7USUM.Instance.GetLearnset(s, f)), Array(LearnSource7USUM.Instance.GetEggMoves(s, f)));
        return null;
        bool Has(IPersonalTable t) => dex <= t.MaxSpeciesID && t.IsPresentInGame(s, f);
        static int[] Array(ReadOnlySpan<ushort> x) { var r = new int[x.Length]; for (int i = 0; i < r.Length; i++) r[i] = x[i]; return r; }
        static List<(int, int)> List(Learnset l) { var m = l.GetAllMoves(); var r = new List<(int, int)>(); for (int i = 0; i < m.Length; i++) r.Add((m[i], Math.Max(0, (int)l.GetLevelLearnMove(m[i])))); return r; }
    }
}
