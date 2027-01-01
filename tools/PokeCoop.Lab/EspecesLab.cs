using System.Text;
using PKHeX.Core;
using PokeCoop.Pokemon;
using GameData = PokeCoop.Pokemon.GameData;
using PokeCoop.Pokemon.TousPokemon;

/// <summary>
/// Contrôle sans émulateur des tables de Noir 2 agrandi, sur toutes les espèces et leurs formes : « lab especes rom --boundless dossier --work dossier [--copie fichier] [--detail oui] [--graine n] ».
/// Un « DÉFAUT » est une donnée que le jeu ne saurait pas lire, une image ou un cri absents, ou une évolution impossible. Les « ÉCART » avec les données officielles
/// (tables de PKHeX) sont seulement comptés : Boundless sert de modèle, et ces différences sont voulues.
/// </summary>
internal static class EspecesLab
{
    const int First = 710, End = 1086, OldEnd = 650, FileCount = 1547, FormRows = 307, FirstPicture = 15065, FirstIcon = 1510, FirstCry = 0x62C, TextShift = 23, Moves = 920;
    const uint FormTable = 0x02204E7C, NationalTable = 0x02206306;
    static readonly int[] Drawn = [0, 2, 4, 5, 6, 7, 8, 9, 11, 13, 14, 15, 16, 17, 18, 19]; // 1, 3, 10 et 12 : images de la femelle, facultatives

    public static int Start(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8; var o = new Dictionary<string, string>(); var pos = new List<string>(); for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = args[++i]; else pos.Add(args[i]);
        var path = o.GetValueOrDefault("copie") ?? JeuLab.Expanded(Path.GetFullPath(pos[0]), o["boundless"], o); using var rom = new RomImage(path); var faults = new List<string>(); var gaps = new SortedDictionary<string, List<string>>();
        void Fault(string text) => faults.Add(text); void Gap(string kind, string text) { if (!gaps.TryGetValue(kind, out var l)) gaps[kind] = l = []; l.Add(text); }
        List<ArraySegment<byte>> Files(string name) => RomImage.Narc(rom.NdsFile(name, 1 << 28) ?? throw new InvalidDataException("ERREUR fichier absent : " + name));
        static int U16(ReadOnlySpan<byte> b, int at) => BitConverter.ToUInt16(b[at..]); static int I32(ReadOnlySpan<byte> b, int at) => BitConverter.ToInt32(b[at..]);

        var texts = Files("a/0/0/2"); List<string> Lines(int i) => Gen5Text.Read(texts[i]);
        var names = Lines(90); var moves = Lines(403); var items = Lines(64); var abilities = Lines(374); var stats = Files("a/0/1/6"); var learn = Files("a/0/1/8"); var evolve = Files(Noir2Etendu.Evolutions); var eggs = Files("a/1/2/4");
        var pictures = Files("a/0/0/4"); var icons = Files("a/0/0/7"); var main = rom.At(rom.U32(0x20), (int)rom.U32(0x2C)).ToArray(); int formAt = Noir2Etendu.Added(main, FormTable), nationalAt = Noir2Etendu.Added(main, NationalTable);

        // ---- Qui est qui -------------------------------------------------------------------------
        var dex = new int[End]; for (int i = 1; i < OldEnd; i++) dex[i] = i; for (int i = First; i < End; i++) dex[i] = U16(main, nationalAt + (i - First) * 2) & 0x3FFF;
        if (!dex.Where(d => d > 0).Order().SequenceEqual(Enumerable.Range(1, 1025))) Fault("numéros nationaux : pas exactement 1 à 1025");
        var species = Enumerable.Range(1, End - 1).Where(i => dex[i] > 0).ToArray(); int Forms(int i) => Math.Max(1, (int)stats[i][32]);
        var mons = new List<(int Id, int Form, int File)>(); var used = new HashSet<int>(species);
        foreach (int i in species)
        {
            mons.Add((i, 0, i)); int at = U16(stats[i], 28);
            for (int f = 1; f < Forms(i) && at > 0; f++) if (at + f - 1 >= FileCount || !used.Add(at + f - 1) || !stats[at + f - 1].AsSpan(0, 1).ContainsAnyExcept((byte)0)) Fault($"{names[i]} forme {f} : fiche {at + f - 1} absente ou partagée"); else mons.Add((i, f, at + f - 1));
        }
        string Name((int Id, int Form, int File) m) => m.Form == 0 ? names[m.Id] : $"{names[m.Id]} forme {m.Form}";
        int Ability(ReadOnlySpan<byte> s, int k) => s[24 + k] | (s[0x39] == 0x42 && s[0x3A] == 0x32 && s[0x3B] == 1 ? s[0x35 + k] << 8 : 0); // neuvième bit ajouté, derrière une marque
        var english = GameData.Strings("en").specieslist; foreach (int i in species) if (names[i].Length is 0 or > 10) Fault($"{i} : nom « {names[i]} »"); else if (GameData.DexFromName(names[i]) != dex[i]) Gap("nom abrégé", $"{english[dex[i]]} = {names[i]}");

        // ---- Fiches, attaques ----------------------------------------------------------------------
        bool Move(int m) => m > 0 && m < Moves && moves[m].Trim('-', ' ').Length > 0; bool Item(int n) => n >= 0 && n < items.Count && (n == 0 || items[n].Trim('?', '-', ' ').Length > 0);
        var known = new Dictionary<int, HashSet<int>>();
        foreach (var m in mons)
        {
            var s = stats[m.File].AsSpan(); if (s.Length != 76) { Fault($"{Name(m)} : fiche illisible"); continue; }
            if (s[..6].Contains((byte)0) || s[6] > 17 || s[7] > 17 || s[21] > 5 || s[22] is 0 or > 15 || s[23] is 0 or > 15) Fault($"{Name(m)} : stats, types, croissance ou groupe d'œuf impossibles");
            for (int k = 0; k < 3; k++) if (Ability(s, k) is var t && (t >= abilities.Count || k == 0 && t == 0 || t > 0 && abilities[t].Trim('-', ' ') == "")) Fault($"{Name(m)} : talent {t} inconnu");
            for (int k = 12; k < 18; k += 2) if (!Item(U16(s, k))) Fault($"{Name(m)} : objet tenu {U16(s, k)} inconnu");
            var l = learn[m.File].AsSpan(); var set = known[m.File] = []; int at = 0, before = 0; while (at + 4 <= l.Length && U16(l, at) != 0xFFFF) { int move = U16(l, at), level = U16(l, at + 2); if (!Move(move)) Fault($"{Name(m)} : attaque {move} inconnue"); if (level > 100 || level < before) /* 0 : apprise en évoluant */ Fault($"{Name(m)} : niveau {level} d'attaque mal placé"); before = level; set.Add(move); at += 4; }
            if (set.Count == 0 || at + 4 > l.Length) Fault($"{Name(m)} : liste d'attaques vide ou sans fin");
        }
        foreach (int i in species) { var e = eggs[i].AsSpan(); int n = e.Length < 2 ? 0 : U16(e, 0); if (2 + n * 2 > e.Length && n > 0) Fault($"{names[i]} : attaques d'œuf illisibles"); else for (int k = 0; k < n; k++) if (!Move(U16(e, 2 + k * 2))) Fault($"{names[i]} : attaque d'œuf {U16(e, 2 + k * 2)} inconnue"); }

        // ---- Attaques récentes ---------------------------------------------------------------------
        var records = Files(Noir2Attaques.Records); var about = Lines(402); var shout = Lines(16); var added = Noir2Attaques.All.ToDictionary(x => x.Id); int recent = 0, learners = 0; var animated = Noir2Attaques.Animated(Files(Noir2Attaques.Animations)[844].ToArray());
        for (int m = Noir2Attaques.FirstNew; m < Moves; m++)
        {
            if (!Move(m)) { if (added.ContainsKey(m)) Fault($"attaque {m} sans nom"); continue; } recent++; var r = records[m].AsSpan(); string who = $"attaque {m} {moves[m]}"; sbyte stage(ReadOnlySpan<byte> b, int k) => (sbyte)b[24 + k];
            if (r.Length != 36) { Fault($"{who} : fiche illisible"); continue; } if (r[0] != MoveInfo.GetType((ushort)m, EntityContext.Gen9)) Fault($"{who} : type {r[0]}"); if (r[5] != MoveInfo.GetPP(EntityContext.Gen9, (ushort)m)) Fault($"{who} : {r[5]} PP");
            if (r[2] > 2 || (r[2] == 0) != (r[3] == 0) || r[4] is 0 or > 101 || (sbyte)r[6] is < -7 or > 5 || r[1] > 13 || r[20] > 13 || r[10] > 100 || r[15] > 100 || r[14] > 6) Fault($"{who} : catégorie, puissance, précision, priorité, effet ou cible impossibles");
            for (int k = 0; k < 3; k++) if (r[21 + k] > 8 || (r[21 + k] == 0) != (stage(r, k) == 0) || Math.Abs((int)stage(r, k)) > 3 || r[27 + k] > 100) Fault($"{who} : changement de stats impossible");
            if (r[1] is 6 or 7 && r[21] == 0 || r[1] is 1 or 4 or 5 && U16(r, 8) == 0 && m != 566 || r[1] == 0 && r[2] > 0 && r[21] != 0) Fault($"{who} : son effet n'a pas de contenu");
            if (string.IsNullOrWhiteSpace(about[m]) || about[m].Split(Gen5Text.NewLine) is var l && (l.Length > 3 || l.Any(x => x.Length > 42))) Fault($"{who} : description absente ou trop longue"); for (int k = 0; k < 3; k++) if (!shout[m * 3 + k].Contains(moves[m]) && added.ContainsKey(m)) Fault($"{who} : message de combat"); if (!animated.TryGetValue(m, out int film) || film is 0 or >= 560) Fault($"{who} : pas d'animation");
        }
        foreach (var m in mons) if (Noir2Attaques.Official(dex[m.Id], m.Form) is { } o9) { var missing = o9.Moves.Select(x => x.Move).Distinct().Where(x => x >= Noir2Attaques.FirstNew && Move(x) && !known[m.File].Contains(x)).ToList(); if (missing.Count > 0) Gap("attaque récente non apprise", $"{Name(m)} : {string.Join(", ", missing.Select(x => moves[x]))}"); learners += known[m.File].Count(added.ContainsKey); if (U16s(learn[m.File]) > Noir2Attaques.MaxLearned) Fault($"{Name(m)} : trop d'attaques"); }
        static int U16s(ReadOnlySpan<byte> b) { int n = 0; while (n * 4 + 4 <= b.Length && U16(b, n * 4) != 0xFFFF) n++; return n; }
        var taught = known.Values.SelectMany(x => x).Concat(species.SelectMany(i => { var e = eggs[i]; int n = e.Count < 2 ? 0 : U16(e, 0); return Enumerable.Range(0, n).Select(k => U16(e, 2 + k * 2)); })).ToHashSet(); foreach (int m in Enumerable.Range(Noir2Attaques.FirstNew, Moves - Noir2Attaques.FirstNew)) if (Move(m) && !taught.Contains(m)) Gap("attaque récente que personne n'apprend seul", moves[m]);
        for (int m = Noir2Attaques.FirstNew; m < Moves; m++) if (!Move(m) && mons.Where(x => x.Form == 0 && Noir2Attaques.Official(dex[x.Id], 0) is { } y && (y.Moves.Any(z => z.Move == m) || y.Eggs.Contains(m))).Select(Name).ToList() is { Count: > 0 } needs) Gap("attaque absente", $"{m} {GameData.Strings("en").movelist[m]} : {string.Join(", ", needs)}");

        // ---- Évolutions ----------------------------------------------------------------------------
        int[] walkers = [731, 881, 886]; (int, int)[] giants = [(25, 15), (52, 3), (133, 1)]; /* formes Gigamax, jamais données par le jeu */ var made = new Dictionary<int, HashSet<int>>(); // les seules espèces dont le jeu compte les pas
        foreach (var m in mons)
        {
            var seen = new Dictionary<(int, int), int>(); var to = made.TryGetValue(m.Id, out var had) ? had : made[m.Id] = [];
            for (int k = 0; k < Noir2Evolutions.Places; k++)
            {
                var r = evolve[m.File].AsSpan(k * 6, 6); int kind = U16(r, 0), v = U16(r, 2), target = U16(r, 4), next = target & Noir2Evolutions.SpeciesMask, form = (target >> Noir2Evolutions.FormShift) - 1; if (kind == 0) continue; string who = $"{Name(m)}, évolution {k + 1}";
                if (next >= End || dex[next] == 0) { Fault($"{who} : espèce {next} inconnue"); continue; } to.Add(next);
                if (form >= 0 ? form >= Forms(next) || kind is not (32 or 33 or 43 or 34 or 35 or 41 or 44 or 45 or Noir2Evolutions.Stone or 39) : m.Form >= Forms(next) && next < First && !giants.Contains((m.Id, m.Form))) Fault($"{who} : {names[next]} n'a pas la forme {(form >= 0 ? form : m.Form)}");
                bool ok = kind switch
                {
                    4 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 23 or 24 or 32 or 33 or 35 or 43 => v is > 0 and <= 100, 34 => (v & 0xFF) is > 0 and <= 100 && v >> 8 <= 17, 45 => (v & 0xFF) is > 0 and <= 100 && v >> 8 <= 1,
                    1 or 2 or 3 or 5 or 7 or 25 or 26 or 27 => true, 16 or 36 or 37 or 39 => v is > 0 and <= 255, 42 => (v & 0xFF) == 17, 38 => walkers.Contains(m.Id) && v > 0, 22 => v < End && dex[v] > 0,
                    21 => known[m.File].Contains(v), 6 or 8 or 17 or 18 or 19 or 20 or 40 or 41 or 44 => v is > 0 and <= Noir2Evolutions.OldItems && Item(v), _ => false,
                };
                if (!ok) Fault($"{who} vers {names[next]} : condition {kind} ({v}) impossible dans Noir 2"); if (!seen.TryAdd((kind == 44 ? 8 : kind, v), next)) Fault($"{who} : même condition qu'une autre");
                if (dex[next] == dex[m.Id]) Fault($"{who} : évolue en elle-même");
            }
        }
        made[Noir2Evolutions.Eevee].Add(134); // huitième évolution, ajoutée par le code du jeu : il n'y a que sept places
        var ids = species.ToDictionary(i => dex[i]); var official = new Dictionary<int, HashSet<int>>();
        foreach (var context in new[] { EntityContext.Gen7, EntityContext.Gen8, EntityContext.Gen8a, EntityContext.Gen9 }) { var tree = EvolutionTree.GetEvolutionTree(context); for (int d = 1; d <= 1025; d++) for (int f = 0; f < 5; f++) try { foreach (var e in tree.Forward.GetForward((ushort)d, (byte)f).Span) if (e.Species is > 0 and <= 1025) (official.TryGetValue(d, out var l) ? l : official[d] = []).Add(e.Species); } catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException) { break; } }
        official[808] = [809]; /* Meltan : seulement dans Pokémon GO */ foreach (int i in species) { var want = official.GetValueOrDefault(dex[i], []); var got = made[i].Select(x => dex[x]).ToHashSet(); foreach (int x in want.Except(got)) Fault($"{names[i]} n'évolue plus en {names[ids[x]]}"); foreach (int x in got.Except(want)) Fault($"{names[i]} évolue en {names[ids[x]]}, qui n'est pas de sa famille"); }

        // ---- Images, icônes, cris, Pokédex -----------------------------------------------------------
        var formRow = new Dictionary<(int, int), byte[]>(); for (int i = 0; i < FormRows; i++) { var r = main.AsSpan(formAt + i * 14, 14).ToArray(); if (!formRow.TryAdd((U16(r, 0), U16(r, 2)), r)) Fault($"image de forme en double : {names[U16(r, 0)]} {U16(r, 2)}"); }
        var sound = rom.NdsFile("swan_sound_data.sdat", 1 << 28)!; int info = I32(sound, 0x18), fat = I32(sound, 0x20), waves = info + I32(sound, info + 8 + 3 * 4);
        // Table des sons resserrée par Boundless : un trou de numéros sauté (début, longueur), puis un fichier par son.
        bool Cry(int n)
        {
            if (n < 0 || n >= I32(sound, waves)) return false; int gap = U16(sound, waves + 4); if (n >= gap && (n -= U16(sound, waves + 6)) < gap) return false; int file = I32(sound, waves + 8 + n * 4) & 0xFFFFFF; if (file >= I32(sound, fat + 8)) return false;
            int at = I32(sound, fat + 12 + file * 16), size = I32(sound, fat + 16 + file * 16); return size > 0x3C && sound.AsSpan(at, 4).SequenceEqual("SWAR"u8);
        }
        void Picture(int at, string who)
        {
            if (at + 20 > pictures.Count) { Fault($"{who} : image absente"); return; }
            foreach (int k in Drawn) { byte[]? f = null; try { f = k is 8 or 17 ? pictures[at + k].ToArray() : Unpacked(pictures[at + k]); /* 8 et 17 ne sont jamais compressées */ } catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { } if (f == null || f.Length < 16) Fault($"{who} : image {k} vide ou illisible"); else if (k is 0 or 2 or 9 or 11 && !f.AsSpan(0, 4).SequenceEqual("RGCN"u8) || k >= 18 && !f.AsSpan(0, 4).SequenceEqual("RLCN"u8)) Fault($"{who} : image {k} d'un autre type"); }
            if (who != "Minior" /* sa carapace a toujours la même couleur */ && pictures[at + 18].AsSpan().SequenceEqual(pictures[at + 19])) Fault($"{who} : la couleur chromatique est la normale");
        }
        void Icon(int at, int colors, string who) { if (at >= icons.Count || icons[at].Count < 0x400 || !icons[at].AsSpan(0, 4).SequenceEqual("RGCN"u8) || colors > 2) Fault($"{who} : icône absente"); }
        foreach (int i in species.Where(i => i >= First)) { int k = i - First; Picture(FirstPicture + k * 20, names[i]); Icon(FirstIcon + k * 2, U16(main, nationalAt + k * 2) >> 14, names[i]); if (!Cry(FirstCry + i)) Fault($"{names[i]} : cri absent"); }
        foreach (int i in species.Where(i => i < OldEnd)) { Picture(i * 20, names[i]); } // leurs cris sont ceux de Noir 2, rangés autrement
        foreach (var ((id, form), r) in formRow) { string who = $"{names[id]} forme {form}"; if (form >= Forms(id)) Fault($"{who} : image d'une forme qui n'existe pas"); Picture(U16(r, 4), who); Icon(U16(r, 6), U16(r, 8), who); if (U16(r, 10) != 0xFFFF && !Cry(U16(r, 10))) Fault($"{who} : cri absent"); }
        foreach (int i in species) for (int f = 1; f < Forms(i); f++) if (!formRow.ContainsKey((i, f)) && (i >= First || U16(stats[i], 30) == 0) && dex[i] is not (201 or 493)) Gap("forme sans image à elle", $"{names[i]} {f}");
        foreach (var (n, what) in new[] { (442, "description"), (451, "taille"), (471, "poids"), (464, "catégorie") }) { var l = Lines(n); foreach (int i in species) { int at = i >= First && n != 464 ? i + TextShift : i; if (at >= l.Count || string.IsNullOrWhiteSpace(l[at])) Fault($"{names[i]} : {what} du Pokédex absente"); } }

        // ---- Écarts avec l'officiel : pour information ------------------------------------------------
        PersonalInfo? Official(int d, int f) { foreach (IPersonalTable t in new IPersonalTable[] { PersonalTable.SV, PersonalTable.SWSH, PersonalTable.LA, PersonalTable.USUM }) if (d <= t.MaxSpeciesID && t.IsPresentInGame((ushort)d, (byte)f)) return t.GetFormEntry((ushort)d, (byte)f); return null; }
        static byte[] Six(PersonalInfo p) => [(byte)p.HP, (byte)p.ATK, (byte)p.DEF, (byte)p.SPE, (byte)p.SPA, (byte)p.SPD];
        foreach (int i in species)
        {
            if (Official(dex[i], 0) is { } p) { var s = stats[i].AsSpan(); if (!s[..6].SequenceEqual(Six(p))) Gap("stats", $"{names[i]} {string.Join('/', s[..6].ToArray())} au lieu de {string.Join('/', Six(p))}"); if (s[6] != p.Type1 || s[7] != p.Type2) Gap("types", $"{names[i]} {GameData.Type(s[6])}/{GameData.Type(s[7])} au lieu de {GameData.Type(p.Type1)}/{GameData.Type(p.Type2)}"); }
            for (int f = 1; f < 32; f++) if (Official(dex[i], f) is { } q && dex[i] != 493 /* types donnés par le code du jeu */ && !FormInfo.IsBattleOnlyForm((ushort)dex[i], (byte)f, 9) && !mons.Any(m => m.Id == i && stats[m.File].AsSpan(0, 6).SequenceEqual(Six(q)) && stats[m.File][6] == q.Type1 && stats[m.File][7] == q.Type2)) Gap("forme officielle absente ou changée", $"{names[i]} {f} {string.Join('/', Six(q))}");
        }
        // ---- Répartition : relue dans la copie, sans passer par ce qui l'a écrite ---------------------------
        if (o.ContainsKey("graine"))
        {
            var wild = Files(Noir2Placement.Encounters); var where = new HashSet<(int, int)>(); int spots = 0; void Met(int id, int form, string at) { if (id >= End || dex[id] == 0 || form >= Forms(id)) Fault($"{at} : Pokémon {id} forme {form} impossible"); else where.Add((id, form)); }
            for (int f = 0; f < wild.Count; f++) for (int at = 8; at + 4 <= wild[f].Count; at += at % 232 == 228 ? 12 : 4) if (U16(wild[f], at) is var w && w != 0) { spots++; Met(w & 0x7FF, w >> 11, $"rencontres {f}"); if (wild[f][at + 2] is 0 or > 100) Fault($"rencontres {f} : niveau {wild[f][at + 2]}"); }
            int free = where.Count; var hollows = Files(Noir2Placement.Hollows); for (int f = 0; f < hollows.Count; f++) for (int k = 0; k < 3; k++) for (int i = 0; i < 4; i++) Met(U16(hollows[f], 78 + k * 26 + i * 2), hollows[f][78 + k * 26 + 20 + i], $"clairière {f}");
            var who = Files(Noir2Placement.Trainers); var teams = Files(Noir2Placement.Teams); var classes = Lines(383); int fighters = 0;
            for (int t = 0; t < who.Count; t++)
            {
                int flags = who[t][0], size = 8 + (flags & 2) + (flags & 1) * 8; var team = new List<string>();
                for (int i = 0; i < who[t][3]; i++)
                {
                    int at = i * size, id = U16(teams[t], at + 4), form = U16(teams[t], at + 6); fighters++; Met(id, form, $"dresseur {t}"); team.Add($"{names[id]}{(form > 0 ? "/" + form : "")} N.{teams[t][at + 2]}");
                    if ((flags & 1) != 0) { var four = Enumerable.Range(0, 4).Select(k => U16(teams[t], at + size - 8 + k * 2)).ToArray(); if (four[0] == 0 || four.Any(m => m != 0 && !Move(m))) Fault($"dresseur {t} : attaques {string.Join(' ', four)}"); team[^1] += $" ({string.Join(", ", four.Where(m => m != 0).Select(m => moves[m]))})"; }
                }
                if (o.ContainsKey("detail") && team.Count > 0) Console.WriteLine($"DRESSEUR {t} {classes[who[t][1]]} : {string.Join(", ", team)}");
            }
            var script = Files(Noir2Placement.Scripts)[854]; int[] starters = [U16(script, 0x58B), U16(script, 0x5C0), U16(script, 0x5E2)]; foreach (int i in starters) Met(i, 0, "starters"); var lost = species.Where(i => !where.Contains((i, 0))).ToList(); if (lost.Count > 0) Fault("sans place : " + string.Join(", ", lost.Select(i => names[i])));
            Console.WriteLine($"STARTERS {string.Join(", ", starters.Select(i => names[i]))}"); Console.WriteLine($"RÉPARTITION : {where.Count(x => x.Item2 == 0)} espèces et {where.Count(x => x.Item2 > 0)} formes ; {free} dans {spots} places sauvages, {fighters} Pokémon de dresseurs");
            if (o.ContainsKey("detail")) for (int f = 0; f < wild.Count; f++) for (int g = 0; g < 7; g++) { int[] first = [0, 12, 24, 36, 41, 46, 51, 56]; var l = Enumerable.Range(first[g], first[g + 1] - first[g]).Select(i => 8 + i * 4).Where(at => U16(wild[f], at) != 0).Select(at => $"{names[U16(wild[f], at) & 0x7FF]} {wild[f][at + 2]}").Distinct().ToList(); if (l.Count > 0) Console.WriteLine($"SAUVAGES {f}.{g} : {string.Join(", ", l)}"); }
            // Les zones du Pokédex refaites avec les rencontres d'origine doivent redonner celles de Noir 2.
            using var first2 = new RomImage(Path.GetFullPath(pos[0])); var seen = RomImage.Narc(first2.NdsFile(Noir2Placement.Areas, 1 << 28)!); var again = seen.Select(x => x.ToArray()).ToList(); Noir2Placement.WriteAreas([.. RomImage.Narc(first2.NdsFile(Noir2Placement.Encounters)!).Select(x => x.ToArray())], again);
            int wrong = Enumerable.Range(0, seen.Count).Count(i => !seen[i].AsSpan().SequenceEqual(again[i])); if (wrong > 0) Fault($"zones du Pokédex : {wrong} fiches de Noir 2 ne se retrouvent pas, la première est {Enumerable.Range(0, seen.Count).First(i => !seen[i].AsSpan().SequenceEqual(again[i]))}");
        }
        // ---- Ce que PokeCoop en lit ------------------------------------------------------------------
        if (Noir2Numeros.Of(path) is not { } numbers || Noir2Regles.Read(rom, numbers, "IREO") is not { } rules) Fault("PokeCoop ne reconnaît pas la copie, ou ses types");
        else
        {
            int next = 0, forms = 0; foreach (int i in species)
            {
                if (numbers.Dex(i) != dex[i] || numbers.Id(dex[i]) != i || numbers.Forms(i) != Forms(i) || numbers.Icon(dex[i]).File >= icons.Count) Fault($"{names[i]} : numéro, formes ou icône mal lus par PokeCoop");
                if (rules.Next((ushort)dex[i]) is not { } to) Fault($"{names[i]} : évolutions mal lues par PokeCoop"); else { next += to.Count; foreach (var e in to) if (e.How == "") Fault($"{names[i]} : condition d'évolution sans texte"); }
                if (rules.Stats((ushort)dex[i]) == null) if (Forms(i) > 1) forms++; else Gap("stats tues dans la fiche de l'adversaire", names[i]);
            }
            Console.WriteLine($"POKECOOP : {species.Length} espèces lues, {next} évolutions en clair, {forms} fiches sans stats à cause de leurs formes");
        }

        foreach (var (kind, l) in gaps) Console.WriteLine($"ÉCART {kind} : {l.Count}{(o.ContainsKey("detail") ? "\n   " + string.Join("\n   ", l) : "")}");
        foreach (var f in faults.Take(60)) Console.WriteLine("DÉFAUT " + f);
        Console.WriteLine($"CONTRÔLE : {species.Length} espèces, {mons.Count - species.Length} formes avec leur fiche, {made.Sum(x => x.Value.Count)} évolutions, {recent} attaques récentes, {learners} fois apprises parmi les ajoutées, {faults.Count} défauts"); return faults.Count > 0 ? 1 : 0;
    }

    /// <summary>Fichier d'image, compressé (LZ77 des DS, types 0x10 et 0x11) ou non.</summary>
    static byte[] Unpacked(ReadOnlySpan<byte> d)
    {
        if (d.Length < 5 || d[0] is not (0x10 or 0x11)) return d.ToArray(); var r = new byte[d[1] | d[2] << 8 | d[3] << 16]; int s = 4, o = 0;
        while (o < r.Length)
        {
            int flags = d[s++];
            for (int i = 0; i < 8 && o < r.Length; i++, flags <<= 1)
            {
                if ((flags & 0x80) == 0) { r[o++] = d[s++]; continue; }
                int b = d[s++], n = b >> 4; if (d[0] == 0x10) n += 3; else if (n == 0) { n = ((b & 15) << 4 | d[s] >> 4) + 0x11; b = d[s++]; } else if (n == 1) { n = ((b & 15) << 12 | d[s] << 4 | d[s + 1] >> 4) + 0x111; b = d[s + 1]; s += 2; } else n++;
                int back = ((b & 15) << 8 | d[s++]) + 1; if (back > o) throw new ArgumentException("renvoi avant le début"); while (n-- > 0 && o < r.Length) { r[o] = r[o - back]; o++; }
            }
        }
        return r;
    }
}
