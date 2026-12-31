using System.Runtime.CompilerServices;
using System.Text;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Core.Storage;
using PokeCoop.Pokemon;
using PokeCoop.Pokemon.Categories;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Gba;
using PokeCoop.Pokemon.Jeux;
using PokeCoop.Pokemon.TousPokemon;
using PokeCoop.Pokemon.Voyage;

/// <summary>
/// Le banc commun à tous les jeux : il branche les mécaniques comme PlaySession et ne connaît aucune adresse. Un nouveau jeu n'a donc pas besoin du sien.
/// usage : lab jeu rom [--core x] [--sav f] [--work d] --cores dossier --script "ordre arg …; ordre …"
/// --partie "badges lieu [x,y]" : refait d'abord la sauvegarde avec l'équipe de test, à cet endroit (voir Partie.cs) ; « _ » vaut un espace. Pour un dialogue ou un dresseur précis. « badges - » laisse le joueur où il est.
/// La sauvegarde doit être dans les hautes herbes : le banc n'a pas de coordonnées, il part de là et y revient.
/// ordres : fiche (ce que PokeCoop sait faire ici) | boot (jusqu'à la carte) | info | here | home | back | go octets | place (même case que « here » ?) |
///          repel 0/1 | categories 0/1 (physique ou spéciale selon l'attaque) | vers x,y (à pied : de côté d'abord, puis de haut en bas) | hunt max | wild (l'adversaire est-il dans la liste du lieu ?) | icones [nom] (celles des Pokémon du lieu) | effets (efficacité connue, sans toucher à rien) | menu | ami [dx,dy] (où se dessine un ami à tant de cases du joueur : le milieu de ses pieds ; caché sous une interface du jeu) | strong | xp part plafond (plafond « haut » : le niveau le plus haut de l'équipe ; « défi » : celui du jeu pour les badges de la partie, comme en défi) |
///          points (retient l'XP) | fight max | gains (juge l'XP gagnée depuis « points ») | free | wait n | touche n [pause] [fois] | T@x,y n | shot nom | state nom | load nom | sram nom | partie nom badges lieu [x,y] (fabrique une partie de test depuis la sauvegarde du jeu, voir Partie.cs) | peek adresse n | poke adresse octets
/// </summary>
internal static class JeuLab
{
    [ModuleInitializer]
    internal static void Hook()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToArray(); if (a.FirstOrDefault() != "jeu") return;
        Console.OutputEncoding = Encoding.UTF8; Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        try { Run(a[1..]); } catch (Exception e) { Console.WriteLine(e); }
        System.Diagnostics.Process.GetCurrentProcess().Kill(); // un moteur planté peut bloquer la sortie normale
    }

    /// <summary>--boundless dossier : joue la copie de Noir 2 agrandie, faite dans le dossier de travail avec la ROM Boundless trouvée là. --sauvages "lieu niveau Nom,Nom" y met ces espèces. --fiches "66:173:150+33,25:182" impose au n° 66 le talent 173 et les attaques 150 et 33, au n° 25 le talent 182 (jusqu'à trois, séparés par « + »). --graine 42 répartit toutes les espèces ; --melange fichier part d'une Noir 2 déjà mélangée.</summary>
    internal static string Expanded(string rom, string folder, Dictionary<string, string> o)
    {
        var from = Directory.EnumerateFiles(folder, "*.nds").FirstOrDefault(p => { using var f = File.OpenRead(p); var h = new byte[16]; return f.Read(h) == 16 && Encoding.ASCII.GetString(h, 12, 4) == "IMWE"; }) ?? throw new FileNotFoundException("ERREUR : pas de ROM Boundless Black 2 dans " + folder);
        var work = Path.GetFullPath(o["work"]); Directory.CreateDirectory(work); var made = Path.Combine(work, "etendu.nds");
        var wild = o.TryGetValue("sauvages", out var w) && w.Replace('_', ' ').Split(' ', 3) is [var zone, var level, var names] ? new Noir2Etendu.WildSwap(int.Parse(zone), int.Parse(level), names.Split(',')) : null;
        var trials = o.GetValueOrDefault("fiches")?.Split(',').Select(x => x.Split(':')).Select(x => new Noir2Etendu.Trial(int.Parse(x[0]), [.. x[1].Split('+').Select(int.Parse)], x.Length > 2 ? [.. x[2].Split('+').Select(int.Parse)] : [])).ToArray();
        var missing = Noir2Etendu.Build(rom, from, made, wild == null ? null : [wild], trials, o.GetValueOrDefault("melange"), o.TryGetValue("graine", out var seed) ? new Repartition(long.Parse(seed)) : null);
        if (seed != null) Console.WriteLine($"SANS PLACE {missing.Count} : {string.Join(", ", missing)}"); return made;
    }

    static void Run(string[] args)
    {
        var o = new Dictionary<string, string>(); var pos = new List<string>(); for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = args[++i]; else pos.Add(args[i]);
        var path = Path.GetFullPath(pos[0]); if (o.TryGetValue("boundless", out var other)) path = Expanded(path, other, o);
        var id = RomFile.Identify(path); bool ds = id.System == GameSystem.NintendoDS;
        var work = Path.GetFullPath(o.GetValueOrDefault("work") ?? Path.Combine(Path.GetTempPath(), "pokecoop-jeu")); var saves = Path.Combine(work, "saves"); Directory.CreateDirectory(saves);
        var info = CoreCatalog.Get(o.GetValueOrDefault("core") ?? (ds ? "desmume" : "mgba")); var name = Path.GetFileNameWithoutExtension(path);
        byte[]? sav = null; if (o.TryGetValue("sav", out var file)) { sav = File.ReadAllBytes(file); if (SaveStore.IsDsv(sav)) sav = sav[..^122]; else if (!ds) sav = sav[..Math.Min(sav.Length, 0x20000)]; }
        if (sav != null && o.TryGetValue("partie", out var start) && start.Replace('_', ' ').Split(' ', 2) is [var medals, var where]) (sav, _) = Partie.Make(sav, path, where, int.Parse(medals));
        // DeSmuME lit la sauvegarde à côté du jeu ; les autres la reçoivent en mémoire.
        if (sav != null && info.Id == "desmume") { File.Delete(Path.Combine(saves, name + ".dsv")); File.WriteAllBytes(Path.Combine(saves, name + ".sav"), sav); }

        var support = GameSupports.For(id); IGameExperience? xp = null; IMoveSplit? split = null; bool modern = false;
        using var c = new LibretroCore(info, Path.GetFullPath(Path.Combine(o["cores"], info.FileName)), Path.Combine(work, "system"), saves, null);
        c.Load(path, id.System, rom => { var copy = support != null ? support.Prepare(rom, true, out xp) : EmeraldRom.Prepare(rom, true, out xp); split = MoveSplits.For(support, copy); return copy; }); if (support == null) xp ??= Gen5Experience.Create(id.GameCode);
        if (sav != null && info.Id != "desmume" && !c.SetSaveRam(sav)) throw new InvalidDataException("Sauvegarde refusée.");
        var noTravel = TravelGames.UnavailableReason(id, false); var travel = noTravel == null ? TravelGames.Create(id) : null;
        var noRepel = PermanentRepel.UnavailableReason(id, info, false, false); var repel = noRepel == null ? new PermanentRepel(support) : null;
        var tracker = GameTrackers.Create(c, id); var s = tracker.Update(0);

        long f = 0; int share = 0, cap = 0; string fight = "-"; TravelPhase phase = 0; byte[]? spot = null; MapPosition? from = null; int clear = 0; (uint Key, uint Exp, int Level, bool Out)[] had = []; uint party = 0, sheet = 0; int blow = 0; bool xpReady = true;
        void Say(string text) => Console.WriteLine($"{f} {text}");
        bool InBattle() => s.Battle is { Result: BattleResult.None };
        bool Ready() => s is { SaveLoaded: true, InOverworld: true } && !InBattle() && (travel?.Ready(c) ?? s.FieldOverlayClear);
        void Step(InputState k = default)
        {
            f++; repel?.Sync(c); xpReady = xp?.Apply(c, share, cap) ?? true; split?.Apply(c, modern); c.Run(k); s = tracker.Update(f); clear = s.FieldOverlayClear ? clear + 1 : 0;
            if ((s.Battle is { } b ? $"{b.Kind} {b.Result} contre {string.Join(", ", b.Foes.Select(p => $"{p.SpeciesName} N.{p.Level}"))}" : "-") is var t && t != fight) { fight = t; Say("combat : " + t); }
            if (travel != null && travel.Phase(c) is var p2 && p2 != phase) { phase = p2; Say($"phase {p2}"); }
        }
        int Until(Func<bool> done, int max, Func<int, PadButtons> keys) { int i = 0; for (; i < max && !done(); i++) Step(new(keys(i))); return i; }
        static PadButtons Tap(int i, PadButtons k, int every = 24) => i % every < 5 ? k : PadButtons.None;
        // Libre pendant une demi-seconde : les bandeaux et les portes laissent la main une image ou deux.
        bool Free(int max = 3000) { int calm = 0; Until(() => (calm = Ready() ? calm + 1 : 0) > 30, max, i => calm > 0 ? PadButtons.None : Tap(i, PadButtons.B)); return calm > 30; }
        int Buttons() { int n = s.Matchup?.Mine.FirstOrDefault()?.Moves.Count ?? 0; if (n == 0) return 0; if (support != null) return support.Moves?.Read(c.Frame, c.Width, c.Height, n) ?? 0; return ds ? c.Width == MoveMenu.Width && c.Height == MoveMenu.Height ? MoveMenu.Read(c.Frame, c.Width, c.Height) : 0 : MoveMenu.ReadGba(c.Frame, c.Width, c.Height) ? (1 << n) - 1 : 0; }
        byte[] Saved()
        {
            if (c.GetSaveRam() is { Length: > 0 } ram) return ram; using var f = new FileStream(Path.Combine(saves, name + ".dsv"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite); // DeSmuME garde son fichier ouvert
            var b = new byte[SaveStore.DsvFooter < f.Length ? f.Length - SaveStore.DsvFooter : f.Length]; f.ReadExactly(b); return b; // 512 Ko, ou 1 Mo pour Noir 2 agrandi
        }
        void Leave(byte[]? to)
        {
            if (travel == null) throw new InvalidOperationException("ERREUR déplacements : " + (noTravel ?? "cartes illisibles")); var stuck = travel.Stuck(c);
            if (to != null && !travel.Valid(to) || stuck != null || to == null && !travel.HasHome(c) || !travel.Go(c, to)) { Say($"PAS PARTI : valable={to == null || travel.Valid(to)} bloqué={stuck ?? "non"} centre={travel.HasHome(c)}"); return; }
            Until(() => travel.Phase(c) == TravelPhase.Arrived, 1500, _ => PadButtons.None); bool there = travel.Phase(c) == TravelPhase.Arrived; travel.Clear(c); Say(there && Free() ? $"ARRIVÉ : {s.Position?.ZoneName}" : $"PAS ARRIVÉ : phase {phase}");
        }

        // ---- L'équipe en mémoire, retrouvée par les identifiants que donne le suivi : aucune adresse à connaître ----
        int size = ds ? s.Generation == 4 ? MonCodec.Gen4Size : MonCodec.Gen5Size : 100, unit = ds ? 0x8C : 0x54;
        (uint Exp, int Level)? Mon(uint at, uint key)
        {
            if (c.Bytes(at, size) is not { } m || BitConverter.ToUInt32(m) != key) return null;
            if (ds) return MonCodec.TryDecodeDs(m) ? (BitConverter.ToUInt32(m, 0x10), m[unit]) : null;
            var d = new byte[48]; return MonCodec.TryDecodeGen3(m, d, out _) ? (BitConverter.ToUInt32(d, 4), m[unit]) : (BitConverter.ToUInt32(m, 0x24), m[unit]); // certaines ROM modifiées ne chiffrent plus rien
        }
        (uint Key, uint Exp, int Level, bool Out)[]? At(uint at)
        {
            var l = s.Party.Select((p, i) => (p, m: Mon(at + (uint)(i * size), p.Key))).ToList(); return l.All(x => x.m is { } m && m.Level == x.p.Level) ? [.. l.Select(x => (x.p.Key, x.m!.Value.Exp, x.p.Level, x.p.Hp == 0 || x.p.Egg))] : null;
        }
        (uint Key, uint Exp, int Level, bool Out)[] Points()
        {
            if (s.Party.Count == 0) throw new InvalidDataException("ERREUR équipe vide");
            for (int again = 0; again < 60; again++, Step())
            {
                if ((tracker as SafeTracker)?.Inner is DsTracker { PartyAt: > 0 and var main }) foreach (uint skip in (ReadOnlySpan<uint>)[0, 8]) if (At(main + skip) is { } real) { party = main + skip; return real; } // la vraie, jamais une vieille copie
                if (party != 0 && At(party) is { } same) return same;
                foreach (var r in c.Regions.Where(r => r.Start is 0x02000000 or 0x03000000)) if (c.Bytes(r.Start, r.Length) is { } ram) for (int i = 0; i + size * s.Party.Count <= ram.Length; i += 4) if (BitConverter.ToUInt32(ram, i) == s.Party[0].Key && At(r.Start + (uint)i) is { } found) { party = r.Start + (uint)i; return found; }
            }
            throw new InvalidDataException("ERREUR équipe introuvable en mémoire");
        }
        void Judge()
        {
            var now = Points(); var wrong = new List<string>(); int top = had.Max(m => m.Level); long lead = 0;
            for (int i = 0; i < now.Length; i++)
            {
                var old = had.FirstOrDefault(m => m.Key == now[i].Key); if (old.Key == 0) { wrong.Add($"{i + 1} : pas dans l'équipe avant"); continue; }
                long won = now[i].Exp - (long)old.Exp; if (i == 0) lead = won; bool shut = old.Out || old.Level >= 100 || cap > 0 && old.Level >= cap;
                Say($"  {i + 1} {s.Party[i].SpeciesName} N.{old.Level}→{now[i].Level} XP {old.Exp} +{won}{(old.Out ? " K.O. ou œuf" : shut ? " à la limite" : "")}");
                if (shut ? won != 0 : i == 0 || share > 0 ? won <= 0 : won != 0) wrong.Add($"{i + 1} : {won} XP");
                // Le niveau et l'origine changent un peu la part : on n'attend que l'ordre de grandeur. Un gain coupé par la limite ne se compare pas.
                else if (!shut && i > 0 && lead > 0 && (cap == 0 || had[0].Level < cap && now[0].Level < cap && now[i].Level < cap) && share > 0 && (won < lead * share / 300.0 - 1 || won > lead * share / 100.0 * 2 + 1)) wrong.Add($"{i + 1} : {won} XP, loin de {share} % de {lead}");
                if (cap > 0 && old.Level < cap && now[i].Level > cap) wrong.Add($"{i + 1} : au-dessus de {cap}");
            }
            if (!xpReady) wrong.Add("réglage refusé : le code du jeu n'est pas celui attendu");
            if (now.All(m => had.Any(h => h.Key == m.Key && h.Exp == m.Exp))) wrong.Add("personne n'a rien gagné"); if (now.Length < 2) wrong.Add("il faut au moins deux Pokémon");
            Say(wrong.Count == 0 ? $"XP JUSTE : part {share} %, limite {cap}" : $"XP FAUSSE : part {share} %, limite {cap} ; {string.Join(" ; ", wrong)}");
        }

        foreach (var line in o["script"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); int N(int i, int d = 0) => i < w.Length ? int.Parse(w[i]) : d; string Out(string ext) => Path.Combine(work, Path.GetFileName(w[1]) + ext);
            switch (w[0])
            {
                case "fiche": Console.WriteLine($"FICHE {s.GameName} suivi={s.Support} voyage={noTravel ?? (travel == null ? "cartes illisibles" : "oui")} repousse={noRepel ?? "oui"} duo={(PokeCoop.Pokemon.Duo.DuoGame.Create(id, true) == null ? "non" : "oui")} xp={(xp == null ? "non" : "oui")} limites={(LevelCaps.Knows(xp?.GameName ?? s.GameName) ? "oui" : "non")} menu={(support?.Moves != null || support == null && MoveMenu.Known(id.GameCode) ? "oui" : "non")} catégories={(split == null ? "non" : "oui")}"); break;
                case "categories": modern = N(1) != 0; if (split == null) throw new InvalidOperationException("ERREUR catégories : ce jeu ne les a pas"); break;
                case "boot": // l'intro, le menu « Continuer », puis les résumés que certains jeux affichent
                    Until(() => s is { SaveLoaded: true, InOverworld: true }, N(1, 6000), i => i < 120 ? PadButtons.None : Tap(i, i / 40 % 3 == 0 ? PadButtons.Start : PadButtons.A, 40)); bool ok = Free();
                    Say(ok ? $"SUR LA CARTE : {s.Position?.ZoneName}" : $"PAS ATTEINT : la carte (partie={s.SaveLoaded} carte={s.InOverworld})"); break;
                case "info": Say($"SUIVI {s.GameName} {s.Support} partie={s.SaveLoaded} dresseur={s.TrainerName} badges={s.Badges} argent={s.Money} lieu={s.Position?.ZoneName} case={s.Position?.X},{s.Position?.Y} champ={s.InOverworld} libre={Ready()} avatar={tracker.CaptureAvatar() != null} : {string.Join(", ", s.Party.Select(m => $"{m.SpeciesName} N.{m.Level} {m.Hp}/{m.MaxHp}"))}"); break;
                case "here": Free(); from = s.Position; spot = travel?.Here(c, out var why) ?? throw new InvalidOperationException("ERREUR ici : " + noTravel); Say($"ICI {Convert.ToHexString(spot)} {from?.ZoneName} {from?.X},{from?.Y}"); break;
                case "home": Leave(null); break;
                case "back": Leave(spot ?? throw new InvalidOperationException("ERREUR « back » sans « here »")); break;
                case "go": Leave(Convert.FromHexString(w[1])); break;
                case "place": Say($"{(from is { } a && s.Position is { } b && (a.MapGroup, a.MapId, a.X, a.Y) == (b.MapGroup, b.MapId, b.X, b.Y) ? "MÊME CASE" : "AUTRE CASE")} {s.Position?.ZoneName} {s.Position?.X},{s.Position?.Y}"); break;
                case "repel": (repel ?? throw new InvalidOperationException("ERREUR repousse : " + noRepel)).Enabled = N(1) != 0; break;
                case "vers":
                {
                    var to = w[1].Split(',').Select(int.Parse).ToArray(); int n = Until(() => InBattle() || s.Position is { } p && p.X == to[0] && p.Y == to[1], N(2, 900), _ => s.Position is not { } p || Math.Abs(p.X - to[0]) is > 0 and < 1 || p.X == to[0] && Math.Abs(p.Y - to[1]) < 1 ? PadButtons.None /* un pas commencé se finit seul */
                        : p.X != to[0] ? p.X < to[0] ? PadButtons.Right : PadButtons.Left : p.Y < to[1] ? PadButtons.Down : PadButtons.Up);
                    Say($"{(s.Position is { } q && q.X == to[0] && q.Y == to[1] ? "ARRIVÉ À PIED" : "ARRÊTÉ")} {s.Position?.ZoneName} {s.Position?.X},{s.Position?.Y} après {n} images"); break;
                }
                case "hunt": // une case de chaque côté du point de départ, pour ne jamais sortir des hautes herbes ; de haut en bas si un mur empêche de bouger
                {
                    if (!Free(1200) || s.Position is not { } home) { Say("PAS LIBRE pour chercher un combat"); break; }
                    bool tall = false; int way = -1, still = 0, steps = 0; var last = home; float Off(MapPosition p) => tall ? p.Y - home.Y : p.X - home.X;
                    int n = Until(InBattle, N(1, 3000), _ =>
                    {
                        var p = s.Position ?? last; bool moved = (p.X, p.Y) != (last.X, last.Y); if (moved && (MathF.Floor(p.X), MathF.Floor(p.Y)) != (MathF.Floor(last.X), MathF.Floor(last.Y))) steps++; still = moved ? 0 : still + 1; last = p;
                        if (Off(p) * way >= 1) (way, still) = (-way, 0);                                                            // la case voisine est atteinte : demi-tour
                        else if (still > 40) { if (Off(p) == 0 && way > 0) tall = !tall; (way, still) = (-way, 0); }                  // un mur
                        return (way, tall) switch { (< 0, false) => PadButtons.Left, (_, false) => PadButtons.Right, (< 0, true) => PadButtons.Up, _ => PadButtons.Down };
                    });
                    Say(InBattle() ? $"RENCONTRE après {n} images" : steps * 60 < n ? $"PAS BOUGÉ : {steps} pas en {n} images" : $"PERSONNE après {n} images, {steps} pas"); break;
                }
                case "wild":
                {
                    if (s.Position is not { } p) throw new InvalidDataException("ERREUR lieu inconnu"); Until(() => s.Battle?.Foes.Count > 0, 600, _ => PadButtons.None);
                    var zone = WildZones.Read(path, id.GameCode, p.ZoneName, o.ContainsKey("mixed"), $"route:{p.ZoneId}"); var all = zone?.Groups.SelectMany(g => g.Mons).ToList() ?? []; var foe = s.Battle?.Foes.FirstOrDefault();
                    Say($"{(foe != null && all.Any(m => m.Species == foe.SpeciesName) ? "DANS LA LISTE" : "PAS DANS LA LISTE")} {p.ZoneName} : {foe?.SpeciesName} N.{foe?.Level} ; {string.Join(", ", all.Select(m => m.Species).Distinct())}"); break;
                }
                case "icones": // celles des Pokémon du lieu, comme le tableau de PokeCoop ; « icones nom » les garde en image
                {
                    var read = support != null ? support.Icons(c, path) : ds ? SpeciesIcon.ReadGen5(c, path) : dex => SpeciesIcon.ReadGba(path, dex);
                    var here = WildZones.Read(path, id.GameCode, s.Position?.ZoneName ?? "", o.ContainsKey("mixed"), $"route:{s.Position?.ZoneId}")?.Groups.SelectMany(g => g.Mons).DistinctBy(m => m.Dex).ToList() ?? [];
                    var seen = here.Select(m => read?.Invoke(m.Dex)).ToList(); var missing = here.Where((_, i) => seen[i] is not { Width: 32, Height: 32 } image || image.Pixels.Where(p => p != 0).Distinct().Count() < 3).Select(m => m.Species).ToList();
                    if (w.Length > 1) { var strip = new int[here.Count * 32 * 32]; for (int i = 0; i < seen.Count; i++) for (int y = 0; y < 32 && seen[i] != null; y++) Array.Copy(seen[i]!.Pixels, y * 32, strip, y * here.Count * 32 + i * 32, 32); File.WriteAllBytes(Out(".png"), Png.Encode(strip, here.Count * 32, 32)); }
                    Say(here.Count == 0 ? "ICÔNES : aucun Pokémon connu ici" : missing.Count > 0 ? $"ICÔNES ILLISIBLES : {string.Join(", ", missing)}" : $"ICÔNES LUES {here.Count} : {string.Join(", ", here.Select(m => m.Species))}"); break;
                }
                case "effets":
                {
                    Until(() => s.Matchup is { Mine.Count: > 0, Foes.Count: > 0 }, N(1, 1500), _ => PadButtons.None); var mine = s.Matchup?.Mine.FirstOrDefault();
                    Say($"{(mine == null ? "EFFETS INCONNUS" : "EFFETS")} {mine?.SpeciesName} contre {s.Matchup?.Foes.FirstOrDefault()?.SpeciesName} : {string.Join(", ", mine?.Moves.Select(m => $"{m.Name} ×{string.Join('/', m.Against ?? [])}") ?? [])}"); break;
                }
                case "adverse": // la fiche de l'adversaire, comme PokeCoop la montre
                {
                    Until(() => s.Matchup is { Foes.Count: > 0 }, 1500, _ => PadButtons.None); var foe = s.Matchup?.Foes.FirstOrDefault();
                    Say($"ADVERSE {foe?.SpeciesName} n°{foe?.Dex} {string.Join('/', foe?.Types ?? [])} stats {string.Join(' ', foe?.BaseStats ?? [])} évolue {string.Join(", ", foe?.Evolutions?.Select(e => $"{e.SpeciesName} ({e.How})") ?? [])} craint {string.Join(", ", foe?.Taken?.Where(e => e.Times > 1).Select(e => $"{e.Type} ×{e.Times}") ?? [])}"); break;
                }
                case "menu":
                {
                    int seen = 0; Until(() => (seen = Buttons()) != 0, 3000, i => i % 60 is > 40 and < 46 ? PadButtons.A : PadButtons.None);
                    Say($"{(seen != 0 ? "MENU VU" : "MENU PAS VU")} {seen} : {string.Join(", ", s.Matchup?.Mine.FirstOrDefault()?.Moves.Select(m => $"{m.Name}{m.Physical switch { true => " PHYSIQUE", false => " SPÉCIALE", _ => "" }} ×{string.Join('/', m.Against ?? [])}") ?? [])}"); break;
                }
                case "ami": // comme CoopSession : trois images de carte libre, puis la place que donne le suivi
                {
                    for (int i = 0; i < 4; i++) Step(); var d = (w.ElementAtOrDefault(1) ?? "0,0").Split(',').Select(int.Parse).ToArray(); const int wide = 16, high = 32;
                    var told = clear < 3 ? "AMI CACHÉ" : s.Position is { } p && tracker.TryProject(p with { X = p.X + d[0], Y = p.Y + d[1] }, wide, high, out var x, out var y) ? $"AMI VU {MathF.Round(x + wide / 2f)},{MathF.Round(y + high)}" : "AMI HORS DE L'ÉCRAN";
                    Say($"{told} : {d[0]},{d[1]} depuis {s.Position?.X},{s.Position?.Y}"); break;
                }
                case "strong": // l'équipe frappe fort et tient bon, pour finir vite un combat
                    Points(); for (int i = 0; i < s.Party.Count; i++)
                    {
                        if (s.Party[i].Hp == 0) continue; uint at = party + (uint)(i * size); var m = c.Bytes(at, size)!; if (ds && !MonCodec.TryDecodeDs(m)) continue;
                        for (int k = unit + 2; k < unit + 16; k += 2) BitConverter.TryWriteBytes(m.AsSpan(k), (ushort)300); c.Write(at, ds ? MonCodec.EncodeDs(m) : m);
                    }
                    Step(); break;
                case "xp": if (w.Length > 2 && w[2] == "haut" && s.Party.Select(p => p.Level).Distinct().Count() < 2) throw new InvalidDataException("ERREUR limite : il faut une équipe de niveaux différents"); share = N(1); if (xp == null) throw new InvalidOperationException("ERREUR XP : ce jeu ne sait pas partager l'expérience");
                    cap = w.ElementAtOrDefault(2) switch { "haut" => s.Party.Max(p => p.Level), "défi" => LevelCaps.For(LevelCaps.Auto, xp.GameName, xp.ReadBadges(c)), _ => N(2) }; break;
                case "points": had = Points(); Say($"XP {string.Join(" | ", had.Select((m, i) => $"{s.Party[i].SpeciesName} N.{m.Level} {m.Exp}"))}"); break;
                case "fight": // A d'abord ; B aussi si le combat traîne, pour sortir d'une question
                { int n = Until(() => !InBattle() && Ready(), N(1, 12000), i => Tap(i, i < 3000 || i / 24 % 10 < 6 ? PadButtons.A : PadButtons.B)); Say($"{(Ready() ? "COMBAT FINI" : "COMBAT PAS FINI")} après {n} images"); break; }
                case "gains": Judge(); break;
                case "free": Say($"libre={Free(N(1, 3000))}"); break;
                case "wait": for (int i = 0; i < N(1); i++) Step(); break;
                case "shot": File.WriteAllBytes(Out(".png"), Png.Encode(c.Frame, c.Width, c.Height)); break;
                case "state": File.WriteAllBytes(Out(".state"), (repel != null ? repel.CleanSaveState(c) : c.SaveState())!); break;
                case "load": if (!c.LoadState(File.ReadAllBytes(Out(".state")))) throw new InvalidDataException("ERREUR état refusé"); tracker = GameTrackers.Create(c, id); s = tracker.Update(f); break; // le suivi croirait encore au combat d'avant
                case "sram": File.WriteAllBytes(Out(".sav"), Saved()); break;
                case "banque": // la banque doit refuser cette partie, avec sa ROM comme sans, et ne rien changer au fichier
                    foreach (var own in new[] { path, null })
                    {
                        var kept = Path.Combine(work, "banque.sav"); File.WriteAllBytes(kept, sav!); File.SetLastWriteTimeUtc(kept, DateTime.UnixEpoch);
                        try { PokeCoop.Bank.SaveSession.Open(kept, romPath: own); Say("BANQUE OUVERTE"); }
                        catch (PokeCoop.Bank.BankException e) { Say($"BANQUE REFUSÉE {(own == null ? "sans" : "avec")} la ROM, fichier {(File.ReadAllBytes(kept).AsSpan().SequenceEqual(sav) && File.GetLastWriteTimeUtc(kept) == DateTime.UnixEpoch ? "intact" : "CHANGÉ")} : {e.Message}"); }
                    }
                    break;
                case "partie": { var (made, note) = Partie.Make(Saved(), path, string.Join(' ', w[3..]), N(2)); File.WriteAllBytes(Out(".sav"), made); Say($"PARTIE : {note}"); break; }
                case "verser": foreach (var (at, data) in Partie.Pour(File.ReadAllBytes(o["verser"]), (at, n) => c.Bytes(at, n))) if (!c.Write(at, data)) throw new InvalidOperationException("ERREUR écriture refusée"); party = 0; Step(); break;
                case "apprend": // « apprend place attaque… » : les attaques d'un Pokémon DS de l'équipe, trois au plus pour « coup », dont le deuxième appui tombe sur la quatrième
                {
                    Points(); uint at = party + (uint)(N(1) * size); var m = c.Bytes(at, size)!; if (!ds || !MonCodec.TryDecodeDs(m)) throw new InvalidOperationException("ERREUR apprend : Pokémon illisible");
                    for (int k = 0; k < 4; k++) { BitConverter.TryWriteBytes(m.AsSpan(0x28 + k * 2), (ushort)N(2 + k)); m[0x30 + k] = (byte)(N(2 + k) > 0 ? 10 : 0); }
                    c.Write(at, MonCodec.EncodeDs(m)); Step(); break;
                }
                case "talent": // « talent place n » : d'un Pokémon DS de l'équipe ; Noir 2 agrandi range le neuvième bit plus loin, derrière une marque
                {
                    Points(); uint at = party + (uint)(N(1) * size); var m = c.Bytes(at, size)!; if (!ds || !MonCodec.TryDecodeDs(m)) throw new InvalidOperationException("ERREUR talent : Pokémon illisible");
                    m[0x15] = (byte)N(2); bool more = N(2) > 255; m[0x43] = (byte)(N(2) >> 8); (m[0x44], m[0x45], m[0x46], m[0x47]) = more ? ((byte)0x42, (byte)0x32, (byte)0x41, (byte)1) : default; c.Write(at, MonCodec.EncodeDs(m)); Step(); break;
                }
                case "forme": // « forme place » : numéro interne et forme d'un Pokémon DS de l'équipe
                {
                    Points(); var m = c.Bytes(party + (uint)(N(1) * size), size)!; if (!ds || !MonCodec.TryDecodeDs(m)) throw new InvalidOperationException("ERREUR forme : Pokémon illisible");
                    Say($"FORME {BitConverter.ToUInt16(m, 8)} {m[0x40] >> 3} N.{m[0x8C]} {BitConverter.ToUInt16(m, 0x90)} PV"); break;
                }
                case "coup": // « coup n fois » : l'attaque n du premier Pokémon, et les PV perdus en face, comparés à la première attaque essayée. On garde le plus petit coup qui a touché : ni critique, ni raté
                {
                    // La fiche de combat (génération 5) : adresse du Pokémon, espèce en 0xC, PV au plus, PV, niveau en 0x18.
                    int Hp()
                    {
                        if (s.Battle?.Foes.FirstOrDefault() is not { } foe) return 0;
                        bool Is(ReadOnlySpan<byte> b) => BitConverter.ToUInt32(b) is >= 0x02000000 and < 0x02400000 && BitConverter.ToUInt16(b[0xC..]) == foe.Species && BitConverter.ToUInt16(b[0xE..]) == foe.MaxHp && BitConverter.ToUInt16(b[0x10..]) <= foe.MaxHp && b[0x18] == foe.Level;
                        if (sheet == 0 || c.Bytes(sheet, 0x1C) is not { } known || !Is(known)) { sheet = 0; var ram = c.Bytes(0x02000000, 0x400000)!; for (int i = 0; i + 0x1C <= ram.Length; i += 4) if (Is(ram.AsSpan(i))) { sheet = 0x02000000 + (uint)i; break; } }
                        return sheet == 0 ? throw new InvalidOperationException("ERREUR coup : fiche du Pokémon d'en face introuvable") : BitConverter.ToUInt16(c.Bytes(sheet + 0x10, 2)!);
                    }
                    int n = N(1) - 1, least = 0; void Touch(int x, int y) { for (int i = 0; i < 90; i++) Step(i < 6 ? new(PadButtons.None, true, (byte)x, (byte)y) : default); }
                    for (int r = 0; r < N(2, 1); r++)
                    {
                        if (!InBattle()) throw new InvalidOperationException("ERREUR coup : pas de combat"); int before = Hp();
                        Touch(128, 80); Touch(128, 80); /* le premier appui est parfois ignoré ; le second tombe entre les attaques */ Touch(n % 2 == 0 ? 64 : 192, n < 2 ? 40 : 90); Until(() => !InBattle() || Hp() != before, 420, _ => PadButtons.None);
                        int lost = before - Hp(); if (lost > 0 && (least == 0 || lost < least)) least = lost; Until(() => !InBattle(), 900, _ => PadButtons.None);
                    }
                    if (blow == 0) blow = least; Say($"COUP {n + 1} : {least} PV, {(blow == 0 ? 0 : least * 100 / blow)} % du premier"); break;
                }
                case "fuite": // quitter un combat sauvage de la génération 5 par le bouton du bas, autant de fois qu'il faut (le jeu ignore un appui pendant ses messages)
                    for (int k = 0; k < 30 && InBattle(); k++) for (int i = 0; i < 180; i++) Step(i < 6 ? new(PadButtons.None, true, 128, 170) : i is >= 90 and < 96 ? new(PadButtons.B) : default);
                    if (InBattle()) throw new InvalidOperationException("ERREUR fuite : toujours en combat"); Free(); break;
                case "voit": // les deux fiches de combat (génération 5) : talent, PV, crans d'attaque, défense, att. spé, déf. spé, vitesse, précision, esquive (0 : rien), puis les états actifs (1 paralysie, 2 sommeil, 3 gel, 4 brûlure, 5 poison, 6 confusion, 8 piégé, 15 anti-soin…)
                    foreach (var (who, m) in new[] { ("MOI", s.Party.Select(p => (p.Species, p.Level)).FirstOrDefault()), ("FACE", (s.Battle?.Foes ?? []).Select(p => (p.Species, p.Level)).FirstOrDefault()) })
                    {
                        var ram = c.Bytes(0x02000000, 0x400000)!; int at = -1; for (int i = 0; i + 0x144 <= ram.Length && at < 0; i += 4) if (BitConverter.ToUInt32(ram, i) is >= 0x02000000 and < 0x02400000 && BitConverter.ToUInt16(ram, i + 0xC) == m.Species && ram[i + 0x18] == m.Level && BitConverter.ToUInt16(ram, i + 0x10) <= BitConverter.ToUInt16(ram, i + 0xE) && ram.AsSpan(i + 0xFC, 7).IndexOfAnyExceptInRange((byte)0, (byte)12) < 0 && ram[i + 0xFC] + ram[i + 0x101] > 0) at = i; // le numéro interne d'une espèce récente n'est pas celui que donne le suivi : ces essais prennent des espèces d'avant la 650e
                        Say(at < 0 ? $"{who} introuvable" : $"{who} talent {BitConverter.ToUInt16(ram, at + 0x13C)} PV {BitConverter.ToUInt16(ram, at + 0x10)}/{BitConverter.ToUInt16(ram, at + 0xE)} crans {string.Join(' ', ram.AsSpan(at + 0xFC, 7).ToArray().Select(x => x - 6))} états [{string.Join(' ', Enumerable.Range(1, 35).Where(k => (ram[at + 0x1C + k * 4] & 7) != 0))}]");
                    }
                    break;
                case "relance": // éteindre et rallumer : seul ce que le jeu a sauvegardé reste
                    c.Reset(); tracker = GameTrackers.Create(c, id); s = tracker.Update(f); party = 0; for (int i = 0; i < 60; i++) Step(); if (s.SaveLoaded) throw new InvalidOperationException("ERREUR relance : la partie est encore en mémoire"); break;
                case "peek": Say($"{w[1]} {Convert.ToHexString(c.Bytes(Convert.ToUInt32(w[1], 16), N(2, 4)) ?? [])}"); break;
                case "poke": if (!c.Write(Convert.ToUInt32(w[1], 16), Convert.FromHexString(w[2]))) throw new InvalidOperationException("ERREUR écriture refusée"); break;
                default:
                {
                    var k = w[0].StartsWith("T@") && w[0][2..].Split(',') is var xy ? new InputState(PadButtons.None, true, byte.Parse(xy[0]), byte.Parse(xy[1])) : new InputState(Enum.Parse<PadButtons>(w[0].Replace('+', ',')));
                    for (int r = 0; r < N(3, 1); r++) { for (int i = 0; i < N(1, 6); i++) Step(k); for (int i = 0; i < N(2); i++) Step(); } break;
                }
            }
        }
        Say($"FIN {s.Position?.ZoneName}");
    }
}
