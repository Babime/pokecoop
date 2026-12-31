using System.IO; using System.Runtime.CompilerServices; using System.Text;
using PokeCoop.Core.Emulation; using PokeCoop.Core.Net; using PokeCoop.Core.Pokemon; using PokeCoop.Core.Roms; using PokeCoop.Pokemon; using PokeCoop.Pokemon.Categories; using PokeCoop.Pokemon.Experience; using PokeCoop.Pokemon.Gba; using PokeCoop.Pokemon.Voyage;

/// <summary>
/// Émeraude (anglaise ou française) dans une seule console, avec tous les programmes de PokeCoop : déplacements, Repousse, MultiXP et plafond.
/// usage : lab terrain &lt;rom.gba&gt; [--core mgba|gpsp] [--sav f] [--state f] [--work d] [--quiet 1] --cores dossier --script "ordre arg …; ordre …"
/// ordres : wait n | touche n [pause] [fois] | go groupe carte x y [regard] [niveau] | here | back | home | until phase max | free max | unstuck | repel 0/1 |
///          xp part plafond | hunt max | mash touche max | fight max | party | where | shot nom | state nom | load nom | sram nom | poke adresse octets | peek adresse n | candy (5 Super Bonbons) | bag | info |
///          mon place espèce niveau attaque… | trainer n° | badges nombre | warp groupe carte x y (sans contrôle) |
///          categories 0/1 | combattant place attaque défense attaqueSpé défenseSpé pv attaques (0 : moi, 1 : l'adversaire ; ses quatre attaques) | tour (joue la première attaque et dit les PV perdus par chacun)
/// </summary>
public static class TerrainLab
{
    [ModuleInitializer]
    internal static void Hook()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToArray(); if (a.Length == 0 || a[0] != "terrain") return;
        Console.OutputEncoding = Encoding.UTF8; Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        try { Run(a[1..]); } catch (Exception e) { Console.WriteLine(e); }
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    static long _f; static LibretroCore _c = null!; static ITravelGame _g = null!; static Gen3Experience? _xp; static int _share, _cap; static bool _split; static TravelPhase _phase; static string _where = "", _fight = ""; static IGameTracker _track = null!; static TrackerSnapshot? _snap; static TravelControl _travel = null!;
    static void Step(InputState k = default)
    {
        _f++; _xp?.Apply(_c, _share, _cap); EmeraldSplit.Instance.Apply(_c, _split); if (_travel.Busy) _travel.BeforeFrame(_c, InBattle); _c.Run(k); _snap = _track.Update(_f);
        if ((_snap.Battle is { } bt ? $"{bt.Kind} {bt.Result} contre {string.Join(", ", bt.Foes.Select(p => $"{p.SpeciesName} N.{p.Level}"))}" : "-") is var t && t != _fight) { _fight = t; Console.WriteLine($"  {_f} combat : {t}"); }
        if (_g.Phase(_c) is var p && p != _phase) { _phase = p; Console.WriteLine($"  {_f} phase {p}"); }
        if (Map is var w && w != _where) { _where = w; Console.WriteLine($"  {_f} {Where}"); }
    }
    static bool InBattle => _snap?.Battle is { Result: BattleResult.None };
    static uint Save => _c.U32(0x03005D8C);
    static string Map => $"carte {_c.U8(Save + 4)}.{_c.U8(Save + 5)}";
    static string Where { get { uint me = 0x02037350 + _c.U8(0x02037595) * 0x24u; return $"{Map} case {_c.S16(Save)},{_c.S16(Save + 2)} regard {_c.U8(me + 0x18) & 15} niveau {_c.U8(me + 0x0B):X2} allure {_c.U8(0x02037590):X2} soin {_c.U8(Save + 0x1C)}.{_c.U8(Save + 0x1D)} corde {_c.U8(Save + 0x24)}.{_c.U8(Save + 0x25)} libre={_g.Ready(_c)}"; } }
    static byte[] Spot(int group, int map, int x, int y, int look, int level) { var b = new byte[12]; b[0] = 1; b[1] = (byte)look; b[2] = (byte)group; b[3] = (byte)map; b[4] = (byte)level; BitConverter.GetBytes((short)x).CopyTo(b, 6); BitConverter.GetBytes((short)y).CopyTo(b, 8); return b; }

    /// <summary>La case demandée, ou la case libre la plus proche.</summary>
    static byte[] Near(int group, int map, int x, int y, int look, int level)
    {
        for (int d = 0; d < 60; d++) for (int dy = -d; dy <= d; dy++) for (int dx = -d; dx <= d; dx++) if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == d && Spot(group, map, x + dx, y + dy, look, level) is var b && _g.Valid(b)) return b;
        return Spot(group, map, x, y, look, level);
    }

    static void Run(string[] args)
    {
        var o = new Dictionary<string, string>(); var pos = new List<string>(); for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = args[++i]; else pos.Add(args[i]);
        var rom = Path.GetFullPath(pos[0]); var work = Path.GetFullPath(o.GetValueOrDefault("work") ?? Path.Combine(Path.GetTempPath(), "terrain")); Directory.CreateDirectory(Path.Combine(work, "saves"));
        var info = CoreCatalog.Get(o.GetValueOrDefault("core") ?? "mgba");
        using var core = _c = new LibretroCore(info, Path.GetFullPath(Path.Combine(o["cores"], info.FileName)), Path.Combine(work, "system"), Path.Combine(work, "saves"), null);
        core.Load(rom, GameSystem.GameBoyAdvance, r => EmeraldRom.Install(r, !o.ContainsKey("quiet"), out _xp)); Console.WriteLine($"copie préparée : {core.Prepared} ; expérience : {_xp != null}");
        if (o.TryGetValue("sav", out var sav)) Console.WriteLine($"sauvegarde : {core.SetSaveRam(File.ReadAllBytes(sav)[..Math.Min((int)new FileInfo(sav).Length, 0x20000)])}");
        var id = RomFile.Identify(rom); _g = TravelGames.Create(id) ?? throw new InvalidDataException("jeu non pris en charge"); _track = GameTrackers.Create(core, id);
        _travel = new(null, null, _g, _ => null, () => Console.WriteLine($"  {_f} copie de secours")); _travel.Notice += n => Console.WriteLine($"  {_f} message : {n.Text}");
        if (o.TryGetValue("state", out var st)) Console.WriteLine($"état : {core.LoadState(File.ReadAllBytes(st))}"); byte[]? kept = null;
        foreach (var line in o["script"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); int N(int i, int d = 0) => i < w.Length ? int.Parse(w[i]) : d; string File_(string ext) => Path.Combine(work, w[1] + ext);
            void Leave(byte[]? spot) => Console.WriteLine($"  {_f} valable={spot == null || _g.Valid(spot)} libre={_g.Ready(core)} bloqué={_g.Stuck(core) ?? "non"} centre={_g.HasHome(core)} demandé={_g.Go(core, spot)}");
            switch (w[0])
            {
                case "wait": for (int i = 0; i < N(1); i++) Step(); break;
                case "go": Leave(Near(N(1), N(2), N(3), N(4), N(5, 1), N(6))); break;
                case "here": kept = _g.Here(core, out var why); Console.WriteLine($"  {_f} ici : {(kept == null ? why ?? "pas libre" : Convert.ToHexString(kept))} ; {Where}"); break;
                case "back": Leave(kept!); break;
                case "home": Leave(null); break;
                case "unstuck": _travel.Unstuck(); break;
                case "until": { var want = Enum.Parse<TravelPhase>(w[1]); int i = 0; while (_g.Phase(core) != want && i++ < N(2, 1200)) Step(); Console.WriteLine($"  {_f} {(_g.Phase(core) == want ? "atteint" : "PAS ATTEINT")} : {want} en {i} images"); if (want == TravelPhase.Arrived) _g.Clear(core); break; }
                case "free": { int i = 0; while (!_g.Ready(core) && i++ < N(1, 1200)) Step(); Console.WriteLine($"  {_f} après {i} images : {Where}"); break; }
                case "mash": { var k = Enum.Parse<PadButtons>(w[1]); int i = 0; while (!_g.Ready(core) && i++ < N(2, 3000)) Step(i % 16 < 6 ? new(k) : default); Console.WriteLine($"  {_f} après {i} images : {Where}"); break; }
                case "hunt": { int i = 0; while (!InBattle && i++ < N(1, 3000)) Step(new(i / 40 % 2 == 0 ? PadButtons.Left : PadButtons.Right)); Console.WriteLine($"  {_f} combat={InBattle} après {i} images"); break; }
                case "fight": { int i = 0; while (InBattle && i++ < N(1, 6000)) Step(i % 16 < 6 ? new(PadButtons.A) : default); Console.WriteLine($"  {_f} combat={InBattle} après {i} images"); break; }
                case "repel": { var rp = new PermanentRepel { Enabled = N(1) != 0 }; rp.Sync(core); Console.WriteLine($"  {_f} repousse : {core.U8(0x0203FF48)}"); break; }
                case "mon": Give(N(1), N(2), N(3), [.. w[4..].Select(int.Parse)]); break;
                case "menu": { int i = 0; bool seen; while (!(seen = MoveMenu.ReadGba(core.Frame, core.Width, core.Height)) && i++ < 2400) Step(new(i % 60 is > 40 and < 46 ? PadButtons.A : PadButtons.None)); Console.WriteLine($"  {_f} menu={seen} {string.Join(", ", _snap?.Matchup?.Mine.FirstOrDefault()?.Moves.Select(m => $"{m.Name} ×{string.Join('/', m.Against ?? [])}") ?? [])}"); break; }
                case "categories": _split = N(1) != 0; Step(); Console.WriteLine($"  {_f} catégories : {EmeraldSplit.Instance.Active(core)}"); break;
                case "combattant":
                {
                    uint at = 0x02024084 + (uint)N(1) * 0x58; void Put(uint o, int v) => core.Write(at + o, BitConverter.GetBytes((ushort)v)); Put(2, N(2)); Put(4, N(3)); Put(8, N(4)); Put(10, N(5)); Put(0x28, N(6)); Put(0x2C, N(6));
                    for (uint i = 0; i < 4; i++) { Put(12 + i * 2, N(7)); core.Write(at + 0x24 + i, [20]); } core.Write(at + 0x20, [0, 0, 0]); break; // ni talent, ni type qui protège
                }
                case "tour":
                {
                    int Hp(uint n) => core.U16(0x02024084 + n * 0x58 + 0x28); int me = Hp(0), foe = Hp(1); for (int i = 0; i < 1100; i++) Step(new(i < 90 ? i % 30 is > 10 and < 16 ? PadButtons.A : PadButtons.None : i % 16 < 5 ? PadButtons.B : PadButtons.None));
                    Console.WriteLine($"  {_f} TOUR : adversaire -{foe - Hp(1)}, moi -{me - Hp(0)}"); break;
                }
                case "warp": DuoLab.Warp(core, N(1), N(2), N(3), N(4)); break;
                case "trainer": DuoLab.Trainer(core, N(1), 0, 3); break;
                case "badges": { uint at = Save + 0x1270 + (0x867 >> 3); int v = core.U8(at) | core.U8(at + 1) << 8, m = ((1 << N(1)) - 1) << 7; v = v & ~(0xFF << 7) | m; core.Write(at, [(byte)v, (byte)(v >> 8)]); break; }
                case "info": Console.WriteLine($"  {_f} {_snap?.GameName} {_snap?.Support} {_snap?.SaveLoaded} {_snap?.TrainerName} badges={_snap?.Badges} argent={_snap?.Money} lieu={_snap?.Position?.ZoneName} champ={_snap?.InOverworld} libre={_snap?.FieldOverlayClear}"); break;
                case "xp": (_share, _cap) = (N(1), N(2)); break;
                case "party": Console.WriteLine($"  {_f} " + string.Join(" | ", _snap!.Party.Select(p => $"{p.SpeciesName} N.{p.Level} {p.Hp}/{p.MaxHp} exp {Exp(p)} bonheur {p.Friendship}"))); break;
                case "candy": { uint key = core.U16(core.U32(0x03005D90) + 0xAC); core.Write(Save + 0x560, [68, 0, (byte)(5 ^ key), (byte)(key >> 8)]); break; }
                case "bag": Console.WriteLine($"  {_f} premier objet {core.U16(Save + 0x560)} x{core.U16(Save + 0x562) ^ core.U16(core.U32(0x03005D90) + 0xAC)}"); break;
                case "where": Console.WriteLine($"  {_f} {Where}"); break;
                case "shot": File.WriteAllBytes(File_(".png"), Png.Encode(core.Frame, core.Width, core.Height)); break;
                case "state": File.WriteAllBytes(File_(".state"), core.SaveState()!); break;
                case "load": Console.WriteLine($"  {_f} rechargé : {core.LoadState(File.ReadAllBytes(File_(".state")))}"); break;
                case "sram": File.WriteAllBytes(File_(".sav"), core.GetSaveRam()!); break;
                case "poke": core.Write(Convert.ToUInt32(w[1], 16), Convert.FromHexString(w[2])); break;
                case "peek": Console.WriteLine($"  {w[1]} : {Convert.ToHexString(core.Bytes(Convert.ToUInt32(w[1], 16), N(2, 4)) ?? [])}"); break;
                default: { var k = Enum.Parse<PadButtons>(w[0].Replace('+', ',')); for (int r = 0; r < N(3, 1); r++) { for (int i = 0; i < N(1, 8); i++) Step(new(k)); for (int i = 0; i < N(2); i++) Step(); } break; }
            }
        }
        Console.WriteLine($"  {_f} fin : {Where} ; phase {_g.Phase(core)}");
    }
    /// <summary>Un Pokémon d'essai. Prendre une espèce qui demande niveau³ points d'XP (Pikachu, Raichu, Rattatac…).</summary>
    static void Give(int slot, int species, int level, int[] moves)
    {
        var m = new byte[100]; void Put(int at, int v) => BitConverter.TryWriteBytes(m.AsSpan(at), (ushort)v);
        BitConverter.TryWriteBytes(m.AsSpan(0), 0x51A3C000u + (uint)(slot + 1) * 7919); _c.Bytes(_c.U32(0x03005D90) + 10, 4)!.CopyTo(m, 4); new byte[] { 0xBB, 0xBC, 0xBD, (byte)(0xBB + slot), 0xFF }.CopyTo(m, 8); m[0x12] = 3; m[0x13] = 2; _c.Bytes(_c.U32(0x03005D90), 7)!.CopyTo(m, 0x14);
        Put(0x20, species); BitConverter.TryWriteBytes(m.AsSpan(0x24), level * level * level); m[0x29] = 70; for (int i = 0; i < moves.Length && i < 4; i++) { Put(0x2C + i * 2, moves[i]); m[0x34 + i] = 20; }
        m[0x45] = 16; m[0x54] = (byte)level; m[0x55] = 0xFF; int stat = level * 2 + 10; for (int o = 0x56; o < 0x64; o += 2) Put(o, stat);
        _c.Write(0x020244EC + (uint)slot * 100, MonCodec.EncodeGen3(m)); if (_c.U8(0x020244E9) <= slot) _c.Write(0x020244E9, [(byte)(slot + 1)]);
    }
    static uint Exp(PartyMon p)
    {
        for (uint i = 0; i < 6; i++) { var raw = _c.Bytes(0x020244EC + i * 100, 100)!; if (BitConverter.ToUInt32(raw) == p.Key) { var d = new byte[48]; if (MonCodec.TryDecodeGen3(raw, d, out _)) return BitConverter.ToUInt32(d, 4); } }
        return 0;
    }
}
