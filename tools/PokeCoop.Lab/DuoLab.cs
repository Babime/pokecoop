using System.IO; using System.Runtime.CompilerServices; using System.Text;
using PokeCoop.Core.Emulation; using PokeCoop.Core.Roms; using PokeCoop.Pokemon.Duo; using PokeCoop.Core.Pokemon; using PokeCoop.Pokemon.Experience; using PokeCoop.Pokemon.Gba;

/// <summary>
/// Combat à deux entre deux moteurs, image par image et sans attente réelle ; la latence est comptée en images.
/// usage : lab duo &lt;rom.gba&gt; --sav a.sav[,b.sav] --cores dossier [--core gpsp] [--work d] [--lag 6] [--xp part:plafond,part:plafond] --script f.txt|"a A 6 40; …"
/// </summary>
public static class DuoLab
{
    [ModuleInitializer]
    internal static void Hook()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToArray(); if (a.Length == 0 || a[0] != "duo") return;
        Console.OutputEncoding = Encoding.UTF8; int code; try { code = Run(a[1..]); } catch (Exception e) { Console.WriteLine(e); code = 2; }
        Environment.Exit(code);
    }

    sealed class Side(string tag, LibretroCore core)
    {
        public readonly string Tag = tag; public readonly LibretroCore Core = core; public readonly Queue<(PadButtons K, int N)> Keys = new(); (PadButtons K, int N) _cur;
        public readonly Queue<(long At, byte[] B)> Inbox = new(); public DuoAllow Allow = DuoAllow.None; public int Sent, Got; public Gen3Experience? Xp; public int Share, Cap; public Func<Side, PadButtons>? Auto;
        public InputState Next() { if (_cur.N <= 0) { if (!Keys.TryDequeue(out _cur)) return new(Auto?.Invoke(this) ?? PadButtons.None); } _cur.N--; return new(_cur.K); }
        public bool Idle => Keys.Count == 0 && _cur.N <= 0;
        public uint U32(uint a) => Core.U32(a);
        public uint Cb2 => U32(0x030022C4);
    }

    static List<Side> _s = []; static long _f; static int _lag; static bool _cut, _quiet = true; static string _work = "";
    static void Step(int n = 1)
    {
        while (n-- > 0)
        {
            _f++;
            foreach (var s in _s)
            {
                var o = _s[1 - _s.IndexOf(s)]; var c = s.Core;
                if (DuoMailbox.Present(c))
                {
                    if (!_cut) { var al = s.Allow; if (al != 0 && DuoMailbox.Present(o.Core) && DuoMailbox.Ready(o.Core)) al |= DuoAllow.PartnerNear; DuoMailbox.Allow(c, al, 60, 300); while (s.Inbox.TryPeek(out var m) && m.At <= _f && DuoMailbox.Give(c, m.B)) { s.Inbox.Dequeue(); s.Got++; } }
                }
                s.Xp?.Apply(c, s.Share, s.Cap); c.Run(s.Next());
                if (DuoMailbox.Present(c)) foreach (var b in DuoMailbox.Take(c)) { s.Sent++; if (!DuoGame.WellFormed(b)) { _bad++; Console.WriteLine($"  !! message refusé {Convert.ToHexString(b.AsSpan(0, Math.Min(40, b.Length)))}"); } if (!_quiet) Log(s, b); if (!_cut) o.Inbox.Enqueue((_f + _lag, b)); }
            }
        }
    }
    static void Log(Side s, byte[] b) => Console.WriteLine($"  {_f} [{s.Tag}] {(DuoType)b[0]} n°{b[11]} c{b[2]} attend={b[3]:X} pause={b[6]} {Convert.ToHexString(b.AsSpan(12, Math.Min(16, b.Length - 12)))} ({b.Length})");
    static void Shot(Side s, string n) => File.WriteAllBytes(Path.Combine(_work, $"{n}-{s.Tag}.png"), Png.Encode(s.Core.Frame, s.Core.Width, s.Core.Height));

    static string Info(Side s)
    {
        var c = s.Core; var sb = c.U32(0x03005D8C); var p = sb >> 24 == 2 ? c.Bytes(sb, 6)! : new byte[6];
        return $"  {_f} [{s.Tag}] cb2={s.Cb2:X8} carte {p[4]}.{p[5]} ({BitConverter.ToInt16(p)},{BitConverter.ToInt16(p, 2)}) duo={DuoMailbox.Present(c)} état={DuoMailbox.State(c)}/{DuoMailbox.Role(c)} libre={DuoMailbox.Ready(c)} perdu={c.U8(0x0203D00D)} images={c.U32(0x0203D038)} type={c.U32(0x02022FEC):X} exec={c.U32(0x02024068):X} moteur={c.U32(0x03005D04):X8} script={c.U32(0x02024214):X8} issue={c.U8(0x0202433A)} env/reçu {s.Sent}/{s.Got} attente {s.Inbox.Count}";
    }
    static void Party(Side s, uint at = 0x020244EC) { for (uint i = 0; i < 6; i++) { var m = s.Core.Bytes(at + i * 100, 100)!; if (BitConverter.ToUInt32(m) == 0 && m[0x54] == 0) continue; Console.WriteLine($"  [{s.Tag}] {i}: espèce {BitConverter.ToUInt16(Decoded(m, 0), 32)} pid={BitConverter.ToUInt32(m):X8} N{m[0x54]} {BitConverter.ToUInt16(m, 0x56)}/{BitConverter.ToUInt16(m, 0x58)} statut {BitConverter.ToUInt32(m, 0x50):X}"); } }

    static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(); var pos = new List<string>();
        for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : ""; else pos.Add(args[i]);
        var rom = Path.GetFullPath(pos[0]); var cores = Path.GetFullPath(o.GetValueOrDefault("cores") ?? Environment.GetEnvironmentVariable("POKECOOP_CORES") ?? "moteurs"); _lag = int.Parse(o.GetValueOrDefault("lag") ?? "3");
        _work = Path.GetFullPath(o.GetValueOrDefault("work") ?? "duolab"); Directory.CreateDirectory(_work); var info = CoreCatalog.Get(o.GetValueOrDefault("core") ?? "gpsp"); var savs = o["sav"].Split(','); int code = 0;
        for (int i = 0; i < 2; i++)
        {
            var tag = i == 0 ? "a" : "b"; var dir = Path.Combine(_work, info.Id + tag); Directory.CreateDirectory(dir); var dll = Path.Combine(dir, info.FileName); File.Copy(Path.Combine(cores, info.FileName), dll, true);
            var c = new LibretroCore(info, dll, Path.Combine(dir, "systeme"), Path.Combine(dir, "moteur")); Gen3Experience? xp = null; c.Load(rom, GameSystem.GameBoyAdvance, o.ContainsKey("nu") || i == 1 && o.ContainsKey("temoin") ? null : r => EmeraldRom.Prepare(r, true, out xp)); c.SetSaveRam(File.ReadAllBytes(savs[Math.Min(i, savs.Length - 1)])); var set = o.GetValueOrDefault("xp")?.Split(',')[i].Split(':').Select(int.Parse).ToArray() ?? [0, 0]; _s.Add(new(tag, c) { Xp = xp, Share = set[0], Cap = set[1] });
            if (i == 0) Console.WriteLine($"{c.LibraryName} {c.LibraryVersion}, ROM préparée : {c.Prepared}");
        }
        _rom = File.ReadAllBytes(rom); English = _rom[0xAF] == 'E'; var text = File.Exists(o["script"]) ? File.ReadAllText(o["script"]) : o["script"]; var t0 = Environment.TickCount64;
        foreach (var l in text.Split('\n', ';').Select(x => x.Split('#')[0].Trim()).Where(x => x != ""))
            try { Exec(l); } catch (Exception e) { code = 1; Console.WriteLine($"ÉCHEC à « {l} » : {e.Message}"); foreach (var s in _s) Console.WriteLine(Info(s)); for (int i = 0; i < 8; i++) { foreach (var s in _s) Shot(s, "echec" + i); Step(90); } break; }
        Console.WriteLine($"{(code == 0 ? "RÉUSSI" : "RATÉ")} : {_f} images en {(Environment.TickCount64 - t0) / 1000.0:F1} s"); foreach (var s in _s) s.Core.Dispose(); if (_bad > 0) Console.WriteLine($"{_bad} combat(s) raté(s)"); return _bad > 0 ? 1 : code;
    }

    /// <summary>Le seul réglage du banc qui change d'une langue à l'autre : ces adresses de la cartouche. La mémoire vive est la même.</summary>
    internal static bool English;
    internal static uint PartyMenu => English ? 0x081B01B0u : 0x081AFDECu; static uint Commands => English ? 0x081DB67Cu : 0x081DB39Cu; static uint CommandsEnd => English ? 0x081DBA08u : 0x081DB728u;
    static int Trainers => English ? 0x310030 : 0x317B60; static int Scripts => English ? 0x1DBA08 : 0x1DB000;
    const uint PartyAt = 0x020244EC, Script = 0x0203FF80; static int _cutAt;
    /// <summary>Lance le combat de script contre un ou deux dresseurs donnés, là où l'on est.</summary>
    internal static void Trainer(LibretroCore c, int a, int b, int mode)
    {
        uint defeat = Script + 0x50, end = 0;
        if (mode < 0) // la commande « trainerbattle » de ce champion dans la cartouche : [5C][mode][n°][perso][intro][défaite](refus)[suite]
        {
            int i = Scripts; uint P(int at) => BitConverter.ToUInt32(_rom, at);
            for (; ; i++) if (_rom[i] == 0x5C && _rom[i + 1] == 3 && _rom[i + 2] == (a & 255) && _rom[i + 3] == a >> 8 && P(i + 6) >> 24 == 8) { Console.WriteLine($"  dresseur {a} : mode 3 en {i:X}, {_rom[Trainers + a * 40 + 32]} Pokémon"); Go(c, 0x08000000u + (uint)i); return; } else if (_rom[i] == 0x5C && _rom[i + 1] is 1 or 2 or 6 or 8 && _rom[i + 2] == (a & 255) && _rom[i + 3] == a >> 8 && P(i + 6) >> 24 == 8 && P(i + 10) >> 24 == 8 && P(i + 14) >> 24 == 8) break;
            mode = _rom[i + 1]; defeat = P(i + 10); end = P(i + (mode >= 6 ? 18 : 14)); Console.WriteLine($"  dresseur {a} : mode {mode}, suite {end:X8}, {_rom[Trainers + a * 40 + 32]} Pokémon, classe {_rom[Trainers + 1 + a * 40]:X}");
        }
        c.Write(Script + 0x50, [0xC9, 0xC5, 0xAB, 0xFF]); c.Write(Script, end != 0 ? [0x5D, 0x5E] : [0x5D, 0x6C, 2]); c.Write(0x02038BC8, new byte[0x30]);
        void W2(uint at, int v) => c.Write(at, BitConverter.GetBytes((ushort)v)); void W4(uint at, uint v) => c.Write(at, BitConverter.GetBytes(v));
        W2(0x02038BC8, mode); W2(0x02038BCA, a); W2(0x02038BCC, b); W4(0x02038BDC, defeat); W4(0x02038BEC, end); W4(0x02038BE0, b == 0 ? 0 : Script + 0x50); c.Write(0x030060A8, [(byte)(b == 0 ? 1 : 2)]);
        Go(c, Script);
    }
    internal static void Warp(LibretroCore c, int g, int n, int x, int y) { c.Write(Script, [0x69, 0x39, (byte)g, (byte)n, 0xFF, (byte)x, 0, (byte)y, 0, 0x27, 0x6C, 2]); Go(c, Script); }
    static void Go(LibretroCore c, uint script)
    {
        c.Write(0x03000E40 + 0x5C, BitConverter.GetBytes(Commands)); c.Write(0x03000E40 + 0x60, BitConverter.GetBytes(CommandsEnd)); c.Write(0x03000E40 + 8, BitConverter.GetBytes(script)); c.Write(0x03000E40, [0, 1]); c.Write(0x03000E38, [0]); c.Write(0x03000F2C, [1]);
    }

    static byte[] Plain(byte[] m) { uint k = BitConverter.ToUInt32(m) ^ BitConverter.ToUInt32(m, 4); var p = (byte[])m.Clone(); for (int i = 32; i < 80; i += 4) BitConverter.TryWriteBytes(p.AsSpan(i), BitConverter.ToUInt32(m, i) ^ k); return p; }
    static ushort Sum(byte[] plain) { int s = 0; for (int i = 32; i < 80; i += 2) s += BitConverter.ToUInt16(plain, i); return (ushort)s; }
    internal static bool Healthy(byte[] m) => BitConverter.ToUInt32(m) == 0 && m[0x54] == 0 || Sum(Plain(m)) == BitConverter.ToUInt16(m, 28) && (m[0x13] & 1) == 0 && BitConverter.ToUInt16(m, 0x56) <= BitConverter.ToUInt16(m, 0x58);
    static int Growth(uint pid) => (int)(pid % 24) switch { < 6 => 0, 6 or 7 or 12 or 13 or 18 or 19 => 1, 8 or 10 or 14 or 16 or 20 or 22 => 2, _ => 3 };
    static void Exp(LibretroCore c, int slot, int points)
    {
        uint at = PartyAt + (uint)slot * 100; var p = Plain(c.Bytes(at, 100)!); BitConverter.TryWriteBytes(p.AsSpan(32 + Growth(BitConverter.ToUInt32(p)) * 12 + 4), points);
        BitConverter.TryWriteBytes(p.AsSpan(28), Sum(p)); c.Write(at, Plain(p));
    }
    static byte[] Decoded(byte[] party, int i) { var m = party.AsSpan(i * 100, 100).ToArray(); var p = Plain(m); var r = (byte[])p.Clone(); int n = (int)(BitConverter.ToUInt32(m) % 24); var left = new List<int> { 0, 1, 2, 3 }; for (int k = 0, f = 6; k < 4; k++) { int x = left[n / f]; left.RemoveAt(n / f); n %= f; if (k < 3) f /= 3 - k; p.AsSpan(32 + k * 12, 12).CopyTo(r.AsSpan(32 + x * 12)); } return r; } // blocs dans l'ordre : croissance 20, attaques 2C, EV 38, divers 44
    static uint Points(byte[] m) => BitConverter.ToUInt32(Plain(m), 32 + Growth(BitConverter.ToUInt32(m)) * 12 + 4);
    static byte[][] Team(Side s) => Enumerable.Range(0, 6).Select(i => s.Core.Bytes(PartyAt + (uint)i * 100, 100)!).ToArray();
    internal static bool Flag(LibretroCore c, int f) => (c.U8(c.U32(0x03005D8C) + 0x1270 + (uint)(f >> 3)) >> (f & 7) & 1) != 0;
    static void SetFlag(LibretroCore c, int f, bool on) { uint at = c.U32(0x03005D8C) + 0x1270 + (uint)(f >> 3); int b = c.U8(at), m = 1 << (f & 7); c.Write(at, [(byte)(on ? b | m : b & ~m)]); }
    static byte[] Story(LibretroCore c) => c.Bytes(c.U32(0x03005D8C) + 0x1270, 0x12C + 0x200)!;
    static string Changes(byte[] a, byte[] b)
    {
        var l = new List<string>(); for (int i = 0; i < 0x960; i++) { bool x = (a[i >> 3] >> (i & 7) & 1) != 0, y = (b[i >> 3] >> (i & 7) & 1) != 0; if (x != y) l.Add($"{(y ? "+" : "-")}{i:X}"); }
        for (int i = 0x12C; i < a.Length; i += 2) if (a[i] != b[i] || a[i + 1] != b[i + 1]) l.Add($"v{0x4000 + (i - 0x12C) / 2:X}={b[i] | b[i + 1] << 8}"); return string.Join(" ", l);
    }
    static byte[] _rom = [];
    internal static uint Money(LibretroCore c) => c.U32(c.U32(0x03005D8C) + 0x490) ^ c.U32(c.U32(0x03005D90) + 0xAC);

    /// <summary>Joue un combat au hasard jusqu'au retour des deux jeux sur la carte, puis vérifie équipes, argent et dresseur battu.</summary>
    static void Fight(Side s, int a, int b, int mode, int seed, int max)
    {
        var o = _s[1 - _s.IndexOf(s)]; var rnd = new Dictionary<Side, Random> { [s] = new(seed), [o] = new(seed + 1000) }; var key = _s.ToDictionary(x => x, _ => PadButtons.None);
        var team = _s.ToDictionary(x => x, Team); var money = _s.ToDictionary(x => x, x => Money(x.Core)); var had = _s.ToDictionary(x => x, x => Flag(x.Core, 0x500 + a)); var story = _s.ToDictionary(x => x, x => Story(x.Core)); var seen = new HashSet<Side>(); var past = new Queue<byte[][]>(); var images = new Dictionary<Side, uint>(); var free = 0; int sent = 0; long t0 = _f, last = _f; bool cut = _cutAt != 0; int left = _cutAt;
        byte[]? guest = null, there = null; foreach (var x in _s) x.Auto = q =>
        {
            if (DuoMailbox.State(q.Core) == DuoPhase.Free && (q.Cb2 & ~1u) != 0x08038420) return _f % 16 >= 4 || DuoMailbox.Ready(q.Core) ? PadButtons.None : seen.Contains(q) ? PadButtons.B : mode == -2 ? PadButtons.A : PadButtons.None;
            if (_f % 12 == 0) { int r = rnd[q].Next(100); key[q] = _items && (q.Cb2 & ~1u) != PartyMenu && (q.Cb2 & ~1u) != 0x08038420 && DuoMailbox.State(q.Core) == DuoPhase.Battle ? r < 65 ? PadButtons.A : r < 95 ? PadButtons.Down : PadButtons.B : (q.Cb2 & ~1u) == PartyMenu ? r < 40 ? PadButtons.A : r < 58 ? PadButtons.Down : r < 72 ? PadButtons.Right : PadButtons.B : (q.Cb2 & ~1u) != 0x08038420 && r < 50 ? PadButtons.B : r < 68 ? PadButtons.A : r < 72 ? PadButtons.B : r < 76 ? PadButtons.Down : r < (_items ? 87 : 80) ? PadButtons.Right : r < 89 ? PadButtons.Up : r < 98 ? PadButtons.Left : r < 99 ? PadButtons.Select : PadButtons.Start; }
            return _f % 12 >= 4 ? PadButtons.None : _calm && DuoMailbox.State(q.Core) == DuoPhase.Ending ? PadButtons.A : key[q];
        };
        if (mode != -2) Trainer(s.Core, a, b, mode); bool bad = false; void Fail(string m) { bad = true; Console.WriteLine($"  !! {m}"); }
        while (free < 60)
        {
            if (_f - t0 > max) throw new TimeoutException($"combat {a}/{b} graine {seed} sans fin"); Step(); int all = s.Sent + o.Sent; if (all != sent) { sent = all; last = _f; } else if (seen.Count == 2 && !_cut && _f - last > 6000) throw new TimeoutException($"combat {a}/{b} graine {seed} BLOQUÉ");
            // Un jeu qui redémarre remet son compteur d'images à zéro : on garde les derniers instants pour comprendre.
            if (_f % 30 == 0) { past.Enqueue([.. _s.Select(x => x.Core.SaveState()!)]); if (past.Count > 8) past.Dequeue(); }
            foreach (var x in _s) { uint calls = x.Core.U32(0x0203D038); if (calls < images.GetValueOrDefault(x)) { int k = 0; foreach (var pair in past) { foreach (var (st, y) in pair.Zip(_s)) File.WriteAllBytes(Path.Combine(_work, $"avant{k}-{y.Tag}.state"), st); k++; } throw new InvalidOperationException($"[{x.Tag}] a redémarré"); } images[x] = calls; }
            foreach (var x in _s) if (DuoMailbox.State(x.Core) == DuoPhase.Battle) seen.Add(x);
            if (seen.Count == 2 && left > 0 && --left == 0) _cut = true;
            byte[]? Ally(Side x, byte[]? old) => x.Core.U8(0x0203D007) == 1 && x.Core.Bytes(PartyAt + 300, 300) is { } p && Enumerable.Range(0, 3).All(i => Healthy(p.AsSpan(i * 100, 100).ToArray())) ? p : old; // jamais au milieu d'une écriture du jeu
            guest = Ally(o, guest); there = Ally(s, there);
            free = _s.All(x => DuoMailbox.State(x.Core) == DuoPhase.Free && DuoMailbox.Ready(x.Core)) && _f - t0 > 60 ? free + 1 : 0;
        }
        var ch = _s.Select(x => Changes(story[x], Story(x.Core))).ToArray(); if (mode == -1) { Console.WriteLine($"  a : {ch[0]}\n  b : {ch[1]}"); if (!cut && ch[0] != ch[1]) Fail("histoires différentes"); }
        foreach (var x in _s) x.Auto = null; int won = s.Core.U8(0x0203D00F), wo = o.Core.U8(0x0203D00F); if (cut) { _cut = false; _cutAt = 0; }
        foreach (var x in _s)
        {
            var now = Team(x); for (int i = 0; i < 6; i++) { if (!Healthy(now[i])) Fail($"[{x.Tag}] Pokémon {i} abîmé {Convert.ToHexString(now[i])}"); if (BitConverter.ToUInt32(now[i]) != BitConverter.ToUInt32(team[x][i])) Fail($"[{x.Tag}] Pokémon {i} déplacé"); if (x == o && cut && !now[i].SequenceEqual(team[x][i])) Console.WriteLine($"  [{x.Tag}] Pokémon {i} changé malgré la coupure"); }
            bool f = Flag(x.Core, 0x500 + a); if (!cut && won == 1 && !f) Fail($"[{x.Tag}] dresseur non battu"); if (won != 1 && f != had[x]) Fail($"[{x.Tag}] dresseur battu sans victoire"); if (!cut && won == 1 && Money(x.Core) <= money[x]) Fail($"[{x.Tag}] pas d'argent");
        }
        if (!cut && seen.Count == 2 && won != wo) Fail($"issues différentes {won}/{wo}"); if (seen.Count == 1) Fail("un seul en combat");
        if (!cut && won == 1 && guest != null && there != null) for (int i = 0; i < 3; i++) { byte[] g = Decoded(guest, i), t = Decoded(there, i); var d = Enumerable.Range(0, 100).Where(k => g[k] != t[k]).ToList(); if (d.Count > 0) Fail($"allié, Pokémon {i} : {string.Join(" ", d.Take(12).Select(k => $"{k:X}={g[k]:X2}/{t[k]:X2}"))}"); }
        if (_items) foreach (var x in _s) Console.WriteLine($"  [{x.Tag}] objets utilisés : {string.Join(" ", Counts(x.Core).Select((n, i) => (n, i)).Where(y => y.n != 20).Select(y => $"{Supplies[y.i]}×{20 - y.n}"))}");
        foreach (var x in _s) Console.WriteLine($"  [{x.Tag}] XP gagnée : {string.Join(" ", Team(x).Select((m, i) => (long)Points(m) - Points(team[x][i])))}");
        Console.WriteLine($"  combat {a}/{b} mode {mode} graine {seed} : {(seen.Count == 2 ? "à deux" : "SOLO")} issue {won}/{wo}, {_f - t0} images, argent {string.Join(" ", _s.Select(x => (int)(Money(x.Core) - money[x])))}, niveaux {string.Join(" | ", _s.Select(x => string.Join(" ", Team(x).Select(m => $"{m[0x54]}:{BitConverter.ToUInt16(m, 0x56)}"))))}{(bad ? "  RATÉ" : "")}"); if (bad) _bad++;
    }
    static int _bad; static bool _calm, _items;
    static readonly byte[] Supplies = [13, 23, 24, 19, 34, 36, 73, 74, 75, 76, 77, 78, 79, 80]; // Potion, Total Soin, Rappel, Guérison, Huile, Élixir, Défense Spéc., Muscle+, les objets X, Poképoupée
    /// <summary>Le compte de chaque objet de la poche : objet et quantité, celle-ci chiffrée par la clé de la partie.</summary>
    static int[] Counts(LibretroCore c) => [.. Supplies.Select((_, i) => c.U16(c.U32(0x03005D8C) + 0x562 + (uint)i * 4) ^ c.U16(c.U32(0x03005D90) + 0xAC))];
    static void Fill(LibretroCore c) { int k = c.U16(c.U32(0x03005D90) + 0xAC); var b = new byte[120]; for (int i = 0; i < 30; i++) { b[i * 4] = i < Supplies.Length ? Supplies[i] : (byte)0; BitConverter.TryWriteBytes(b.AsSpan(i * 4 + 2), (ushort)((i < Supplies.Length ? 20 : 0) ^ k)); } c.Write(c.U32(0x03005D8C) + 0x560, b); }

    static void Exec(string line)
    {
        var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); var ps = _s; if (w[0] is "a" or "b" or "ab") { ps = _s.Where(p => w[0].Contains(p.Tag)).ToList(); w = w[1..]; }
        int N(int i, int d) => w.Length > i ? int.Parse(w[i]) : d; uint H(int i) => Convert.ToUInt32(w[i], 16);
        switch (w[0])
        {
            case "wait": Step(N(1, 60)); break;
            case "sync": for (int i = 0; ps.Any(p => !p.Idle); i++) { if (i > 20000) throw new TimeoutException(); Step(); } break;
            case "shot": foreach (var p in ps) Shot(p, w[1]); break;
            case "film": for (int i = 0; i < N(2, 10); i++) { Step(N(3, 120)); foreach (var p in ps) Shot(p, $"{w[1]}{i:D2}"); } break;
            case "info": foreach (var p in ps) Console.WriteLine(Info(p)); break;
            case "health": foreach (var p in ps) { int bad = 0; for (int i = 0; i < N(1, 200); i++) { Step(); if (Team(p).Any(m => !Healthy(m))) bad++; } Console.WriteLine($"  [{p.Tag}] images avec un Pokémon ouvert : {bad}"); } break;
            case "party": foreach (var p in ps) Party(p); break;
            case "enemy": foreach (var p in ps) Party(p, 0x02024744); break;
            case "peek": foreach (var p in ps) Console.WriteLine($"  [{p.Tag}] {w[1]}: {Convert.ToHexString(p.Core.Bytes(H(1), N(2, 16))!)}"); break;
            case "poke": foreach (var p in ps) p.Core.Write(H(1), Convert.FromHexString(w[2])); break;
            case "trainer": foreach (var p in ps) Trainer(p.Core, N(1, 1), N(2, 0), N(3, 3)); break; // trainer A [B] [mode]
            case "swap": foreach (var p in ps) { uint x = PartyAt + (uint)N(1, 0) * 100, y = PartyAt + (uint)N(2, 1) * 100; var t = p.Core.Bytes(x, 100)!; var u = p.Core.Bytes(y, 100)!; p.Core.Write(x, u); p.Core.Write(y, t); } break;
            case "hp": foreach (var p in ps) for (int i = N(2, 0); i <= N(3, 5); i++) p.Core.Write(PartyAt + (uint)i * 100 + 0x56, BitConverter.GetBytes((ushort)N(1, 1))); break; // hp valeur [de] [à]
            case "exp": foreach (var p in ps) Exp(p.Core, N(1, 0), N(2, 1)); break; // exp place points
            case "fight": Fight(ps[0], N(1, 11), N(2, 0), N(3, 3), N(4, 1), N(5, 60000)); break; // fight A B mode graine max
            case "leader": Fight(ps[0], N(1, 265), 0, -1, N(2, 1), N(3, 60000)); break; // champion et suite d'histoire de la cartouche : leader id graine max
            case "seen": Fight(ps[0], N(1, 11), N(2, 0), -2, N(3, 1), N(4, 60000)); break; // seen A B graine max : le dresseur de la carte vient de voir le joueur
            case "flag": foreach (var p in ps) SetFlag(p.Core, Convert.ToInt32(w[1], 16), N(2, 1) != 0); break; // flag hexa 0|1
            case "cutat": _cutAt = N(1, 0); break; // coupe la liaison n images après le début du prochain combat
            case "warp": foreach (var p in ps) Warp(p.Core, N(1, 0), N(2, 0), N(3, 0), N(4, 0)); break; // warp groupe carte x y
            case "npcs": // dresseurs de la carte
                foreach (var p in ps)
                {
                    uint R8(uint a) => _rom[a & 0xFFFFFF]; uint R2(uint a) => R8(a) | R8(a + 1) << 8; uint R4(uint a) => R2(a) | R2(a + 2) << 16; uint ev = p.U32(0x02037318 + 4); uint n = R8(ev); uint at = R4(ev + 4); Console.WriteLine($"  [{p.Tag}] {n} personnages");
                    for (uint i = 0; i < n; i++, at += 24) if (R2(at + 12) is var kind and not 0) { uint sc = R4(at + 16); int id = (int)R2(sc + 2); Console.WriteLine($"    ({R2(at + 4)},{R2(at + 6)}) mouvement {R8(at + 9):X} portée {R2(at + 14)} [{R8(sc):X} {R8(sc + 1)}] dresseur {id} battu {Flag(p.Core, 0x500 + id)}"); }
                }
                break;
            case "supplies": foreach (var p in ps) Fill(p.Core); _items = true; break; // remplit la poche Objets, et ouvre plus souvent le sac
            case "calm": _calm = N(1, 1) != 0; break; // après la victoire, seulement A : une évolution n'est pas refusée
            case "beaten": foreach (var p in ps) Console.WriteLine($"  [{p.Tag}] dresseur {N(1, 0)} battu : {Flag(p.Core, 0x500 + N(1, 0))}, argent {Money(p.Core)}"); break;
            case "same": // same graine images : mêmes touches au hasard des deux côtés, puis comparaison (avec --temoin, b est le jeu d'origine)
                {
                    var rnd = new Random(N(1, 1)); var press = PadButtons.None; int apart = 0; for (int i = 0; i < N(2, 3600); i++) { if (i % 12 == 0) { int x = rnd.Next(100); press = x < 55 ? PadButtons.A : x < 75 ? PadButtons.B : (PadButtons)(1 << 4 + x % 4); } foreach (var p in _s) { var kk = i % 12 < 4 ? press : PadButtons.None; p.Auto = _ => kk; } Step(); if (apart == 0 && _s[0].U32(0x03005D80) != _s[1].U32(0x03005D80)) apart = i + 1; }
                    foreach (var p in _s) p.Auto = null; bool eq = Team(_s[0]).Zip(Team(_s[1])).All(z => z.First.SequenceEqual(z.Second)) && Money(_s[0].Core) == Money(_s[1].Core) && Story(_s[0].Core).SequenceEqual(Story(_s[1].Core)) && _s[0].Cb2 == _s[1].Cb2 && _s[0].Core.Frame.AsSpan().SequenceEqual(_s[1].Core.Frame);
                    Console.WriteLine($"  mêmes touches pendant {N(2, 3600)} images : {(eq ? "IDENTIQUES" : "DIFFÉRENTS")}, hasard {(apart == 0 ? "identique" : "décalé à " + apart)}"); foreach (var p in _s) Console.WriteLine(Info(p)); break;
                }
            case "lag": _lag = N(1, 3); break;
            case "cut": _cut = N(1, 1) != 0; break;
            case "log": _quiet = N(1, 1) == 0; break;
            case "allow": foreach (var p in ps) p.Allow = (DuoAllow)N(1, 3); break;
            case "save": foreach (var p in ps) File.WriteAllBytes(Path.Combine(_work, $"{w[1]}-{p.Tag}.state"), p.Core.SaveState()!); break;
            case "load": foreach (var p in ps) if (!p.Core.LoadState(File.ReadAllBytes(Path.Combine(_work, $"{w[1]}-{p.Tag}.state")))) throw new InvalidDataException("état refusé"); break;
            case "sram": foreach (var p in ps) File.WriteAllBytes(Path.Combine(_work, $"{w[1]}-{p.Tag}.sav"), p.Core.GetSaveRam()!); break;
            case "until": // until cb2 ADR max | until peek ADR HEX max | until state N max
                {
                    int max = N(w[1] == "peek" ? 4 : 3, 1800);
                    bool Ok(Side p) => w[1] switch { "cb2" => (p.Cb2 & ~1u) == (H(2) & ~1u), "not" => (p.Cb2 & ~1u) != (H(2) & ~1u), "peek" => Convert.ToHexString(p.Core.Bytes(H(2), w[3].Length / 2)!) == w[3], "state" => (int)DuoMailbox.State(p.Core) == N(2, 0), _ => throw new ArgumentException(w[1]) };
                    for (int i = 0; !ps.All(Ok); i++) { if (i > max) throw new TimeoutException("trop long"); Step(); }
                    break;
                }
            case "auto": foreach (var p in ps) p.Auto = N(1, 1) == 0 ? null : s => _f % 24 < 4 ? PadButtons.A : PadButtons.None; break;
            default: var k = Enum.Parse<PadButtons>(w[0].Replace('+', ',')); foreach (var p in ps) for (int i = 0; i < N(3, 1); i++) { p.Keys.Enqueue((k, N(1, 6))); p.Keys.Enqueue((PadButtons.None, N(2, 18))); } Exec((ps.Count == 2 ? "ab" : ps[0].Tag) + " sync"); break;
        }
    }
}
