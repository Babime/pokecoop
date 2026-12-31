using System.IO; using System.Runtime.CompilerServices; using System.Text;
using PokeCoop.Core.Emulation; using PokeCoop.Core.Roms; using PokeCoop.Pokemon; using PokeCoop.Pokemon.Duo; using PokeCoop.Pokemon.Experience; using PokeCoop.Core.Pokemon; using PokeCoop.Pokemon.Voyage;

/// <summary>
/// Combat à deux de Noir 2 ou de Noir entre deux moteurs DS, image par image ; la latence est comptée en images.
/// usage : lab duo5 &lt;rom.nds&gt; --sav a.sav[,b.sav] --cores dossier [--core desmume] [--work d] [--lag 6] [--program essai.bin] [--partie "badges lieu"] --script "a A 6 40; …"
/// --boundless dossier : joue la copie de Noir 2 avec les Pokémon de tous les jeux, comme « lab jeu ».
/// --partie : la sauvegarde est refaite avec l'équipe de test (voir Partie.cs) ; « _ » vaut un espace. --program : programme d'essai de tools/duo-nds/compiler.ps1 -Essai, avec les ordres « trainer », « goto » et « talk ».
/// Sans programme d'essai : « install; boot; a go octets; allow; a Up 6; a A; a finish … » joue contre un vrai dresseur.
/// </summary>
public static class Duo5Lab
{
    [ModuleInitializer]
    internal static void Hook()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToArray(); if (a.Length == 0 || a[0] != "duo5") return;
        Console.OutputEncoding = Encoding.UTF8; Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        int max = Array.IndexOf(a, "--max") is >= 0 and var at ? int.Parse(a[at + 1]) : 90; var seen = -1L;                     // un jeu planté peut bloquer le moteur : on sort quand même
        new Thread(() => { for (int i = 0; ; i++) { Thread.Sleep(1000); if (i >= max || i % 10 == 9 && seen == _f) { Console.WriteLine($"ARRÊT après {i + 1} s, image {_f}{(seen == _f ? " : moteur bloqué" : "")}"); System.Diagnostics.Process.GetCurrentProcess().Kill(); } if (i % 10 == 9) seen = _f; } }) { IsBackground = true }.Start();
        int code; try { code = Run(a[1..]); } catch (Exception e) { Console.WriteLine(e); code = 2; }
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    sealed class Side(string tag, LibretroCore core)
    {
        public readonly string Tag = tag; public readonly LibretroCore Core = core; public readonly Queue<(InputState K, int N)> Keys = new(); (InputState K, int N) _cur;
        public readonly Queue<(long At, byte[] B)> Inbox = new(); public DuoAllow Allow; public int Sent; public Func<Side, InputState>? Auto; public bool Install; public IGameTracker? Track; public string Seen = ""; public readonly Queue<byte[]> Past = new();
        public InputState Next() { if (_cur.N <= 0) { if (!Keys.TryDequeue(out _cur)) return Auto?.Invoke(this) ?? default; } _cur.N--; return _cur.K; }
        public readonly Gen5Experience Xp = (_numbers == null ? Gen5Experience.Create(_game.Code)! : Gen5Experience.Create(Gen5Experience.Black2All)); public (int Share, int Cap)? Rules; public bool XpReady = true;
        public bool Idle => Keys.Count == 0 && _cur.N <= 0;
    }

    /// <summary>Où lire la partie, pour vérifier ce qu'il reste après un combat.</summary>
    /// <param name="Money">Argent, dans la sauvegarde ; les badges suivent.</param>
    /// <param name="Flags">Drapeaux de l'histoire, dans la fiche des évènements. Trainer : celui du dresseur 0.</param>
    sealed record Game(string Code, DuoRam.Edition Duo, uint Money, uint Flags, int Trainer);
    static readonly Game[] Games = [new("IREO", DuoRam.Black2, 0x21100, 0x35E, 0x5F0), new("IRBF", DuoRam.Black, 0x21200, 0x27C, 0x58C)];
    static Game _game = Games[0]; static PokeCoop.Pokemon.TousPokemon.Noir2Numeros? _numbers; static int _bad;
    static readonly List<Side> _s = []; static bool _film; static string _rom = ""; static int _cutAt = -1, _ring; static long _f; static int _lag; static bool _cut, _quiet = true; static string _work = "";
    static void Step(int n = 1)
    {
        while (n-- > 0)
        {
            _f++;
            foreach (var s in _s)
            {
                var o = _s[1 - _s.IndexOf(s)]; var c = s.Core;
                if (s.Install && !DuoRam.Placed(c) && DuoRam.Install(c)) { var st = c.SaveState(); Console.WriteLine($"  {_f} [{s.Tag}] programme posé, état repris : {st != null && c.LoadState(st)}"); }
                if (DuoRam.Present(c) && !_cut)
                {
                    var al = s.Allow; if (al != 0 && DuoRam.Present(o.Core) && DuoRam.Ready(o.Core)) al |= DuoAllow.PartnerNear; DuoRam.Allow(c, al, 60, 300);
                    while (s.Inbox.TryPeek(out var m) && m.At <= _f && DuoRam.Give(c, m.B)) s.Inbox.Dequeue();
                }
                if (s.Rules is { } xp && s.Xp.Apply(c, xp.Share, xp.Cap) is var ok && ok != s.XpReady) { s.XpReady = ok; Console.WriteLine($"  {_f} [{s.Tag}] expérience : {(ok ? "prête" : "indisponible")}"); }
                c.Run(s.Next());
                if (s.Track?.Update(_f) is { } sn) { var t = $"{(sn.Battle is { } bt ? $"{bt.Kind}{(bt.IsDouble ? " à deux" : "")} {bt.Result} contre {string.Join("+", bt.Foes.Select(x => x.SpeciesName))}" : "-")} ; carte={sn.InOverworld} ; équipe={string.Join("+", sn.Party.Select(x => x.SpeciesName))}"; if (t != s.Seen) { s.Seen = t; Console.WriteLine($"  {_f} [{s.Tag}] suivi : {t}"); if (sn.Party.Count == 0 && sn.Battle != null) { Shot(s, "vide"); File.WriteAllBytes(Path.Combine(_work, $"vide-{s.Tag}.bin"), c.Bytes(0x02000000, 0x400000)!); } } }
                if (_ring > 0 && _f % _ring == 0) { s.Past.Enqueue(c.SaveState()!); if (s.Past.Count > 12) s.Past.Dequeue(); }
                if (DuoRam.Present(c)) foreach (var b in DuoRam.Take(c)) { s.Sent++; if (!DuoGen5.WellFormed(b, _game.Duo)) { _bad++; Console.WriteLine($"  {_f} [{s.Tag}] MESSAGE REFUSÉ par PokeCoop : {(Duo5Type)b[0]} {b[4]} ({b.Length})"); } if (!_quiet) Log(s, b); if (!_cut) o.Inbox.Enqueue((_f + _lag, b)); }
            }
        }
    }
    static void Log(Side s, byte[] b) => Console.WriteLine($"  {_f} [{s.Tag}] {(Duo5Type)b[0]} {b[4]} n°{b[5]} {Convert.ToHexString(b.AsSpan(8, Math.Min(24, b.Length - 8)))} ({b.Length})");
    static void Shot(Side s, string n) => File.WriteAllBytes(Path.Combine(_work, $"{n}-{s.Tag}.png"), Png.Encode(s.Core.Frame, s.Core.Width, s.Core.Height));
    static string Info(Side s) { var c = s.Core; return $"  {_f} [{s.Tag}] duo={DuoRam.Present(c)} état={DuoRam.State(c)}/{DuoRam.Role(c)} libre={DuoRam.Ready(c)} perdu={c.U8(DuoRam.At(c) + 7)} issue={c.U8(DuoRam.At(c) + 15)} images={c.U32(DuoRam.At(c) + 32)} envoyés={s.Sent}"; }

    // Lecture directe de la partie, pour vérifier ce qu'il reste après un combat.
    static uint Data(Side s) => s.Core.U32(s.Core.U32(DuoRam.At(s.Core) + 28) + 0x1C);
    static uint PartyAt(Side s) => s.Core.U32(Data(s) + 0x194);
    static uint SaveAt(Side s) => s.Core.U32(s.Core.U32(s.Core.U32(Data(s)) + 0x10) + 0x34);
    static uint Money(Side s) => s.Core.U32(SaveAt(s) + _game.Money);
    static bool Beaten(Side s, int trainer) { int f = trainer + _game.Trainer; return (s.Core.U8(s.Core.U32(Data(s) + 0x1AC) + _game.Flags + (uint)f / 8) >> f % 8 & 1) != 0; }
    /// <summary>Un Pokémon déchiffré. Le jeu le déchiffre lui-même par moments : on attend qu'il ait fini.</summary>
    static byte[] Plain(Side s, uint at) { for (int i = 0; i < 1500; i++) { var m = s.Core.Bytes(at, 0xDC)!; if (MonCodec.ReadDs(m, 5, true, _numbers) != null && MonCodec.TryDecodeDs(m)) return m; Step(); } throw new InvalidDataException("Pokémon illisible"); }
    static List<PartyMon?> Party(Side s) { for (int i = 0; ; i++) { var l = PartyNow(s); if (i > 1500 || !l.Contains(null)) return l; Step(); } }
    static List<PartyMon?> PartyNow(Side s) { uint at = PartyAt(s); return Enumerable.Range(0, (int)Math.Min(s.Core.U32(at + 4), 6)).Select(i => MonCodec.ReadDs(s.Core.Bytes(at + 8 + (uint)i * 0xDC, 0xDC), 5, true, _numbers)).ToList(); }
    static string PartyText(Side s) => $"  {_f} [{s.Tag}] {Money(s)} P : " + string.Join(", ", Party(s).Select(p => p == null ? "ILLISIBLE" : $"{p.SpeciesName} n.{p.Level} {p.Hp}/{p.MaxHp}{(p.Status is { Length: > 0 } x ? " " + x : "")}"));
    /// <summary>Force : PV et caractéristiques des trois premiers, pour choisir l'issue d'un combat.</summary>
    static void Strength(Side s, int hp, int stat, int count)
    {
        uint at = PartyAt(s) + 8;
        for (int i = 0, n = Math.Min(count, (int)s.Core.U32(at - 4)); i < n; i++, at += 0xDC)
        {
            var m = Plain(s, at);
            BitConverter.GetBytes((ushort)hp).CopyTo(m, 0x8E); BitConverter.GetBytes((ushort)Math.Max(hp, 1)).CopyTo(m, 0x90); for (int k = 0; k < 5; k++) BitConverter.GetBytes((ushort)stat).CopyTo(m, 0x92 + k * 2);
            s.Core.Write(at, MonCodec.EncodeDs(m));
        }
    }
    static Func<Side, InputState> Random(int seed, int wild) { var p = Duo5Player.Player(seed, wild); return s => p(DuoRam.State(s.Core), DuoRam.Ready(s.Core)); }
    /// <summary>Un combat du début au retour des deux jeux sur la carte.</summary>
    static void Fight(int a, int b, int style, int seed, int wild, int max, bool start = true)
    {
        foreach (var s in _s) Console.WriteLine(PartyText(s)); var before = _s.Select(s => (Mons: Party(s), Cash: Money(s))).ToList(); int[] ids = b != 0 ? [a, b] : [a];
        if (start) _s[0].Core.Write(DuoRam.At(_s[0].Core) + 80, [.. BitConverter.GetBytes((ushort)a), .. BitConverter.GetBytes((ushort)b), .. BitConverter.GetBytes((ushort)style)]); Step(5); long t = _f; var seen = new DuoPhase[2];
        for (int i = 0; i < 2; i++) _s[i].Auto = Random(seed + i, wild); Step(120);
        for (int free = 0; free < 60; free = _s.All(s => DuoRam.State(s.Core) == DuoPhase.Free && DuoRam.Ready(s.Core)) ? free + 1 : 0)
        {
            Step(); if (_cutAt >= 0 && _f - t > _cutAt) { _cut = true; } if (_f - t > max) { if (_film) return; throw new TimeoutException("combat trop long"); }
            for (int i = 0; i < 2; i++) if (DuoRam.State(_s[i].Core) is var p && p != seen[i]) { seen[i] = p; Console.WriteLine($"  {_f} [{_s[i].Tag}] {p} issue={_s[i].Core.U8(DuoRam.At(_s[i].Core) + 15)}"); }
        }
        for (int i = 0; i < 2; i++)
        {
            var s = _s[i]; s.Auto = null; var now = Party(s); var old = before[i].Mons;
            Console.WriteLine(PartyText(s) + $" ; gagné {(long)Money(s) - before[i].Cash} P ; battu : {string.Join(",", ids.Select(x => Beaten(s, x)))}");
            if (now.Count != old.Count || now.Any(m => m == null) || now.Zip(old).Any(z => z.First!.Key != z.Second!.Key)) throw new InvalidDataException("équipe changée");
        }
    }

    static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(); var pos = new List<string>();
        for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : ""; else pos.Add(args[i]);
        var rom = Path.GetFullPath(pos[0]); if (o.TryGetValue("boundless", out var other)) rom = JeuLab.Expanded(rom, other, o); _rom = rom; var id = RomFile.Identify(rom).GameCode; _game = Games.FirstOrDefault(g => g.Code == id) ?? throw new InvalidDataException($"ERREUR jeu sans combat à deux : {id}");
        if (other != null) { _numbers = PokeCoop.Pokemon.TousPokemon.Noir2Numeros.Of(rom); _game = _game with { Duo = PokeCoop.Pokemon.Jeux.Noir2Tous.Edition(rom)! }; }
        if (o.TryGetValue("program", out var pr)) _game.Duo.Program = File.ReadAllBytes(pr);
        var cores = Path.GetFullPath(o.GetValueOrDefault("cores") ?? "moteurs"); _lag = int.Parse(o.GetValueOrDefault("lag") ?? "3");
        _work = Path.GetFullPath(o.GetValueOrDefault("work") ?? "duolab"); Directory.CreateDirectory(_work); var info = CoreCatalog.Get(o.GetValueOrDefault("core") ?? "desmume"); var savs = o["sav"].Split(','); int code = 0;
        for (int i = 0; i < 2; i++)
        {
            var tag = i == 0 ? "a" : "b"; var dir = Path.Combine(_work, info.Id + tag); Directory.CreateDirectory(dir); var dll = Path.Combine(dir, info.FileName); File.Copy(Path.Combine(cores, info.FileName), dll, true);
            var sav = File.ReadAllBytes(savs[Math.Min(i, savs.Length - 1)]); if (o.TryGetValue("partie", out var start) && start.Replace('_', ' ').Split(' ', 2) is [var medals, var where]) (sav, _) = Partie.Make(PokeCoop.Core.Storage.SaveStore.IsDsv(sav) ? sav[..^122] : sav, rom, where, int.Parse(medals)); var own = Path.Combine(dir, "moteur", Path.GetFileNameWithoutExtension(rom)); Directory.CreateDirectory(Path.Combine(dir, "moteur"));
            if (info.Id == "desmume") { File.Delete(own + ".dsv"); File.WriteAllBytes(own + ".sav", sav); }                        // DeSmuME tient lui-même son fichier
            var c = new LibretroCore(info, dll, Path.Combine(dir, "systeme"), Path.Combine(dir, "moteur"), new Dictionary<string, string> { ["desmume_frameskip"] = o.GetValueOrDefault("skip") ?? "6", ["melonds_jit_enable"] = o.GetValueOrDefault("jit") ?? "enabled" }); c.Load(rom, GameSystem.NintendoDS); if (info.Id != "desmume") c.SetSaveRam(sav); _s.Add(new(tag, c));
        }
        var text = File.Exists(o["script"]) ? File.ReadAllText(o["script"]) : o["script"]; var t0 = Environment.TickCount64;
        foreach (var l in text.Split('\n', ';').Select(x => x.Split('#')[0].Trim()).Where(x => x != ""))
            try { Exec(l); } catch (Exception e) { code = 1; Console.WriteLine($"ÉCHEC à « {l} » : {e.Message}"); foreach (var s in _s) { Console.WriteLine(Info(s)); Shot(s, "echec"); } break; }
        if (_bad > 0) code = 1; // PokeCoop aurait arrêté ce message : le combat aurait échoué chez les joueurs
        Console.WriteLine($"{(code == 0 ? "RÉUSSI" : "RATÉ")} : {_f} images en {(Environment.TickCount64 - t0) / 1000.0:F1} s"); return code;
    }

    static void Exec(string line)
    {
        var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); var ps = _s; if (w[0] is "a" or "b" or "ab") { ps = _s.Where(p => w[0].Contains(p.Tag)).ToList(); w = w[1..]; }
        int N(int i, int d) => w.Length > i ? int.Parse(w[i]) : d; uint H(int i) => Convert.ToUInt32(w[i], 16);
        switch (w[0])
        {
            case "play": for (int i = 0; i < 2; i++) _s[i].Auto = Random(N(1, 1) + i, N(2, 10)); break; // play graine % : les deux joueurs automatiques
            case "ring": _ring = N(1, 20); break; // garde les 12 derniers états, un toutes les n images
            case "past": foreach (var p in ps) { int i = 0; foreach (var m in p.Past) File.WriteAllBytes(Path.Combine(_work, $"{w[1]}{i++:D2}-{p.Tag}.state"), m); } break; // past nom : les écrit
            case "main": // adresse de l'équipe suivie, comparée à celle du jeu
                foreach (var p in ps)
                {
                    const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance; object o = p.Track!;
                    if (o.GetType().GetField("_main", all) == null) o = o.GetType().GetFields(all).Select(x => x.GetValue(o)).First(x => x is IGameTracker)!;
                    Console.WriteLine($"  {_f} [{p.Tag}] équipe suivie à {o.GetType().GetField("_main", all)!.GetValue(o):X}, vraie à {PartyAt(p):X}");
                }
                break;
            case "wait": Step(N(1, 60)); break;
            case "shot": foreach (var p in ps) Shot(p, w[1]); break;
            case "film": for (int i = 0; i < N(2, 10); i++) { Step(N(3, 120)); foreach (var p in ps) Shot(p, $"{w[1]}{i:D2}"); } break;
            case "sheet": // sheet nom colonnes images : planche, une ligne par joueur
                {
                    int cols = N(2, 8), W = 256, H2 = 384; var img = new int[cols * W * ps.Count * H2];
                    for (int i = 0; i < cols; i++) { Step(N(3, 60)); for (int q = 0; q < ps.Count; q++) for (int y = 0; y < H2; y++) ps[q].Core.Frame.AsSpan(y * W, W).CopyTo(img.AsSpan((q * H2 + y) * cols * W + i * W)); }
                    File.WriteAllBytes(Path.Combine(_work, w[1] + ".png"), Png.Encode(img, cols * W, ps.Count * H2)); break;
                }
            case "info": foreach (var p in ps) Console.WriteLine(Info(p)); break;
            case "boot": // l'intro et « Continuer », jusqu'à la carte libre (il faut « install » avant)
                { var calm = ps.ToDictionary(p => p, _ => 0); foreach (var p in ps) p.Auto = s => _f < 120 || calm[s] > 0 ? default : new(_f % 40 >= 5 ? PadButtons.None : _f / 40 % 3 == 0 ? PadButtons.Start : PadButtons.A);
                  Until(ps, N(1, 6000), p => (calm[p] = DuoRam.Present(p.Core) && DuoRam.Ready(p.Core) ? calm[p] + 1 : 0) > 40, "PAS ATTEINT : la carte"); foreach (var p in ps) p.Auto = null; Console.WriteLine($"  {_f} sur la carte"); break; }
            case "go": // go octets : voyage de PokeCoop vers cet endroit (voir VoyageGen5)
                foreach (var p in ps)
                {
                    var travel = VoyageGen5.Create(RomFile.Identify(_rom))!; var to = Convert.FromHexString(w[1]); if (!travel.Valid(to) || travel.Stuck(p.Core) is not null || !travel.Go(p.Core, to)) throw new InvalidDataException($"pas parti : valable={travel.Valid(to)} bloqué={travel.Stuck(p.Core)}");
                    Until([p], 1500, _ => travel.Phase(p.Core) == TravelPhase.Arrived, "pas arrivé"); travel.Clear(p.Core); for (int i = 0, calm = 0; i < 240 && calm < 40; i++) { Step(); calm = DuoRam.Ready(p.Core) ? calm + 1 : 0; } Console.WriteLine($"  {_f} [{p.Tag}] arrivé"); // pas toujours libre : un dresseur peut déjà nous avoir vus
                }
                break;
            case "install": foreach (var p in ps) p.Install = N(1, 1) != 0; break;
            case "sums": foreach (var p in ps) Console.WriteLine($"  [{p.Tag}] {DuoRam.Sums(p.Core)}"); break;
            case "peek": foreach (var p in ps) Console.WriteLine($"  [{p.Tag}] {w[1]}: {Convert.ToHexString(p.Core.Bytes(H(1), N(2, 16))!)}"); break;
            case "poke": foreach (var p in ps) p.Core.Write(H(1), Convert.FromHexString(w[2])); break;
            case "dump": foreach (var p in ps) File.WriteAllBytes(Path.Combine(_work, $"{w[1]}-{p.Tag}.bin"), p.Core.Bytes(0x02000000, 0x400000)!); break;
            case "trainer": foreach (var p in ps) p.Core.Write(DuoRam.At(p.Core) + 80, [.. BitConverter.GetBytes((ushort)N(1, 1)), .. BitConverter.GetBytes((ushort)N(2, 0)), .. BitConverter.GetBytes((ushort)N(3, 0))]); break; // trainer A [B] [genre] (programme d'essai)
            case "film?": _film = true; break; // s'arrêter au milieu d'un combat sans échouer
            case "cutat": _cutAt = N(1, 600); break; // coupe la liaison après n images de combat
            case "strip": // strip fichier : remet le code d'origine relevé par « orig » et vide la zone (états d'une ancienne version)
                { var src = File.ReadAllBytes(w[1]); foreach (var p in ps) { p.Core.Write(0x023D0000, new byte[0x8000]); for (uint i = 0; i < 10; i++) p.Core.Write(BitConverter.ToUInt32(_game.Duo.Program, 16 + (int)i * 16 + 4), src.AsSpan((int)i * 12, 12)); } break; }
            case "orig": File.WriteAllBytes(w[1], [.. Enumerable.Range(0, 10).SelectMany(i => ps[0].Core.Bytes(BitConverter.ToUInt32(_game.Duo.Program, 16 + i * 16 + 4), 12)!)]); break;
            case "track": foreach (var p in ps) p.Track = GameTrackers.Create(p.Core, RomFile.Identify(_rom)); break;
            case "goto": foreach (var p in ps) p.Core.Write(DuoRam.At(p.Core) + 80, [.. BitConverter.GetBytes((ushort)N(1, 1)), .. BitConverter.GetBytes((ushort)(N(2, 0) << 8 | N(3, 0))), 99, 0, (byte)N(5, 0), (byte)N(4, 0)]); break; // goto lieu x z [sens 0-3] [hauteur] (programme d'essai)
            case "talk": foreach (var p in ps) p.Core.Write(DuoRam.At(p.Core) + 80, [(byte)N(1, 1), 0, 0, 0, 98, 0]); break; // talk script : parle au personnage de ce script (programme d'essai)
            case "flag": foreach (var p in ps) { uint at = p.Core.U32(Data(p) + 0x1AC) + _game.Flags + (uint)N(1, 0) / 8; byte v = p.Core.U8(at), bit = (byte)(1 << N(1, 0) % 8); Console.WriteLine($"  [{p.Tag}] drapeau {N(1, 0)} = {(v & bit) != 0} à {at:X8}"); if (w.Length > 2) p.Core.W8(at, (byte)(N(2, 0) != 0 ? v | bit : v & ~bit)); } break;
            case "xp": foreach (var p in ps) p.Rules = N(1, 0) < 0 ? null : (N(1, 0), N(2, 0)); break; // xp part plafond ; xp -1 : sans le programme
            case "monset": // monset place décalage octets : champ d'un Pokémon déchiffré (A : objet, 38 : œuf)
                foreach (var p in ps) { uint at = PartyAt(p) + 8 + (uint)N(1, 0) * 0xDC; var m = Plain(p, at); Convert.FromHexString(w[3]).CopyTo(m, (int)H(2)); p.Core.Write(at, MonCodec.EncodeDs(m)); } break;
            case "solo": // solo A [max] : combat ordinaire contre un dresseur, en appuyant sur A et B, jusqu'au retour sur la carte (programme d'essai)
                {
                    Exec($"ab trainer {N(1, 171)}"); Step(200); foreach (var p in _s) p.Auto = s => DuoRam.Ready(s.Core) ? default : new(_f % 24 >= 4 ? PadButtons.None : _f / 24 % 10 < 6 ? PadButtons.A : PadButtons.B); // plusieurs B de suite : ne pas changer de Pokémon
                    var back = new HashSet<Side>(); for (int i = 0; back.Count < 2; i++) { if (i > N(2, 6000)) throw new TimeoutException("combat trop long"); Step(); foreach (var p in _s) if (DuoRam.Ready(p.Core) && back.Add(p)) Exec($"{p.Tag} exp"); }
                    foreach (var p in _s) p.Auto = null; break;
                }
            case "saveblock": foreach (var p in ps) { Console.WriteLine($"  [{p.Tag}] {w[1]}: {Convert.ToHexString(p.Core.Bytes(SaveAt(p) + H(1), 16)!)}"); if (w.Length > 2) p.Core.Write(SaveAt(p) + H(1), Convert.FromHexString(w[2])); } break; // saveblock décalage [octets] : lit, puis écrit (18BD8 : poche soins du sac)
            case "xpinfo": foreach (var p in ps) Console.WriteLine($"  {_f} [{p.Tag}] badges={p.Xp.ReadBadges(p.Core)} réglage={p.Core.U32(Gen5Experience.Place + 4):X8} combat={p.Core.U32(0x021AEF38):X8}/{p.Core.U32(0x021AF070):X8} équipe={p.Core.U32(0x021A2526):X8}/{p.Core.U32(0x021A2A68):X8}"); break;
            case "exp": // expérience de toute l'équipe, et EV totaux
                foreach (var p in ps) { uint at = PartyAt(p); Console.WriteLine($"  {_f} [{p.Tag}] " + string.Join(", ", Enumerable.Range(0, (int)Math.Min(p.Core.U32(at + 4), 6)).Select(i => { var m = Plain(p, at + 8 + (uint)i * 0xDC); return $"n°{BitConverter.ToUInt16(m, 8)} n.{m[0x8C]} {BitConverter.ToUInt32(m, 0x10)} XP {BitConverter.ToUInt16(m, 0x8E)} PV {m.AsSpan(0x18, 6).ToArray().Sum(x => x)} EV"; }))); } break;
            case "badges": foreach (var p in ps) { uint at = SaveAt(p) + _game.Money + 4; Console.WriteLine($"  [{p.Tag}] badges {p.Core.U8(at):X2}"); if (w.Length > 1) p.Core.W8(at, (byte)N(1, 0)); } break;
            case "var": foreach (var p in ps) { uint at = p.Core.U32(Data(p) + 0x1AC) + (H(1) - 0x4000) * 2; Console.WriteLine($"  [{p.Tag}] variable {w[1]} = {p.Core.U16(at)}"); if (w.Length > 2) p.Core.W16(at, (ushort)N(2, 0)); } break;
            case "party": foreach (var p in ps) Console.WriteLine(PartyText(p)); break;
            case "force": foreach (var p in ps) Strength(p, N(1, 300), N(2, 200), N(3, 3)); break; // force pv caractéristiques [combien]
            case "mon": // mon place espèce expérience niveau : change un Pokémon de l'équipe (pour voir une évolution)
                foreach (var p in ps)
                {
                    uint at = PartyAt(p) + 8 + (uint)N(1, 0) * 0xDC; var m = Plain(p, at);
                    BitConverter.GetBytes((ushort)(_numbers?.Id(N(2, 504)) ?? N(2, 504))).CopyTo(m, 8); // numéro national
                     BitConverter.GetBytes(N(3, 7990)).CopyTo(m, 0x10); m[0x8C] = (byte)N(4, 19); p.Core.Write(at, MonCodec.EncodeDs(m));
                }
                break;
            case "fight": Fight(N(1, 171), N(2, 0), N(3, 0), N(4, 1), N(5, 25), N(6, 30000)); break; // fight A [B] [genre] [graine] [% au hasard] [max]
            case "finish": Fight(N(1, 171), 0, 0, N(2, 1), N(3, 0), N(4, 24000), false); break; // finish A [graine] [%] [max] : va au bout du combat lancé autrement (talk)
            case "lag": _lag = N(1, 3); break;
            case "cut": _cut = N(1, 1) != 0; break;
            case "log": _quiet = N(1, 1) == 0; break;
            case "allow": foreach (var p in ps) p.Allow = (DuoAllow)N(1, 3); break;
            case "save": foreach (var p in ps) File.WriteAllBytes(Path.Combine(_work, $"{w[1]}-{p.Tag}.state"), p.Core.SaveState()!); break;
            case "load": foreach (var p in ps) if (!p.Core.LoadState(File.ReadAllBytes(w[1].Contains('.') ? w[1] : Path.Combine(_work, $"{w[1]}-{p.Tag}.state")))) throw new InvalidDataException("état refusé"); break;
            case "state": for (int i = 0; !ps.All(p => (int)DuoRam.State(p.Core) == N(1, 0)); i++) { if (i > N(2, 1800)) throw new TimeoutException("trop long"); Step(); } break; // state n max
            case "auto": foreach (var p in ps) p.Auto = N(1, 1) == 0 ? null : s => new(_f % 24 < 4 ? PadButtons.A : PadButtons.None); break;
            case "T": foreach (var p in ps) { p.Keys.Enqueue((new(PadButtons.None, true, (byte)N(1, 0), (byte)N(2, 0)), N(3, 6))); p.Keys.Enqueue((default, N(4, 30))); } Sync(ps); break; // T x y [tenu] [attente]
            default: var k = Enum.Parse<PadButtons>(w[0].Replace('+', ',')); foreach (var p in ps) for (int i = 0; i < N(3, 1); i++) { p.Keys.Enqueue((new(k), N(1, 6))); p.Keys.Enqueue((default, N(2, 18))); } Sync(ps); break;
        }
    }
    static void Until(List<Side> ps, int max, Func<Side, bool> done, string late) { for (int i = 0; ; i++) { bool all = true; foreach (var p in ps) all &= done(p); if (all) return; if (i > max) throw new TimeoutException(late); Step(); } }
    static void Sync(List<Side> ps) { for (int i = 0; ps.Any(p => !p.Idle); i++) { if (i > 20000) throw new TimeoutException(); Step(); } }
}
