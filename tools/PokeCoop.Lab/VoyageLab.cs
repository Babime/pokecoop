using System.IO; using System.Runtime.CompilerServices; using System.Text;
using PokeCoop.Core.Emulation; using PokeCoop.Core.Net; using PokeCoop.Core.Pokemon; using PokeCoop.Core.Roms; using PokeCoop.Pokemon; using PokeCoop.Pokemon.Experience; using PokeCoop.Pokemon.Voyage;

/// <summary>
/// Déplacements de Noir 2 et de Noir dans une seule console, image par image, avec le vrai programme et ses contrôles.
/// usage : lab voyage &lt;rom.nds&gt; [--core desmume] [--sav f] [--state f] [--xp 1] [--work d] --cores dossier --script "ordre arg …; ordre …"
/// ordres : wait n | touche n [pause] [fois] | go zone x z [y] [regard] [forme] | rail zone ligne long côté | home | until phase max | here | shot nom | state nom | load nom | sram nom | duo | repel | pilot | unstuck | hunt n | peace n | reset | sum | poke adr octets
/// </summary>
public static class VoyageLab
{
    [ModuleInitializer]
    internal static void Hook()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToArray(); if (a.Length == 0 || a[0] != "voyage") return;
        Console.OutputEncoding = Encoding.UTF8; Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        int max = Array.IndexOf(a, "--max") is >= 0 and var at ? int.Parse(a[at + 1]) : 75; var seen = -1L;                     // un jeu planté peut bloquer le moteur : on sort quand même
        new Thread(() => { for (int i = 1; ; i++) { Thread.Sleep(1000); if (i >= max || i % 10 == 0 && seen == _f) { Console.WriteLine($"ARRÊT après {i} s, image {_f}{(seen == _f ? " : moteur bloqué" : "")}"); System.Diagnostics.Process.GetCurrentProcess().Kill(); } if (i % 10 == 0) seen = _f; } }) { IsBackground = true }.Start();
        try { Run(a[1..]); } catch (Exception e) { Console.WriteLine(e); }
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    static long _f; static VoyageGen5.Edition _e = null!; static LibretroCore _c = null!; static ITravelGame _g = null!; static Gen5Experience? _xp; static int _share = 50, _cap; static uint[] _had = []; static TravelPhase _phase; static string _where = "", _fight = ""; static IGameTracker? _track; static TrackerSnapshot? _snap; static TravelControl? _travel, _held;
    static void Step(InputState k = default)
    {
        _f++; _xp?.Apply(_c, _share, _cap); _travel?.BeforeFrame(_c, InBattle); _c.Run(k); _snap = _track?.Update(_f) ?? _snap;
        if ((_snap?.Battle is { } bt ? $"{bt.Kind} {bt.Result}" : "-") is var t && t != _fight) { _fight = t; Console.WriteLine($"  {_f} combat : {t} ; libre={_g.Ready(_c)}"); }
        if (_g.Phase(_c) is var p && p != _phase) { _phase = p; Console.WriteLine($"  {_f} phase {p}"); }
        if (_f % 5 == 0 && Where(false) is var w && w != _where) { _where = w; Console.WriteLine($"  {_f} {Where(true)}"); }
    }
    static bool InBattle => _snap?.Battle is { Result: BattleResult.None };
    static byte[] Shared(string path) { using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); var b = new byte[0x80000]; f.ReadExactly(b); return b; }
    static uint Data => _c.U32(_c.U32(_e.GameSystem) + 0x1C);
    static string Where(bool full)
    {
        var p = _c.Bytes(Data + 0x114, 0x44); if (p == null) return "pas de partie"; int I(int o) => BitConverter.ToInt32(p, o);
        var at = $"zone {I(0) & 0xFFFF}"; if (!full) return at;
        var save = _c.U32(Data + 0x15C); return at + (p[0x1B] != 0 ? $" rail {BitConverter.ToUInt16(p, 0x10)} ({p[0x12]}/{p[0x13]}) côté {BitConverter.ToInt16(p, 0x14)} avant {BitConverter.ToUInt16(p, 0x16)}" : $" case {I(4) >> 16},{I(12) >> 16} (x {I(4):X} y {I(8):X} z {I(12):X})")
            + $" angle {BitConverter.ToUInt16(p, 0x18):X} forme {p[0x40]} libre={_g.Ready(_c)} centre {_c.U16(save + 0x70)} corde {_c.U16(_c.U32(Data + 0x16C) + 4)} évènement {_c.U32(_c.U32(_e.GameSystem) + 0x18):X}";
    }
    static byte[] Spot(int zone, bool rail, int look, int form, params int[] at)
    {
        var b = new byte[32]; b[0] = 1; b[1] = (byte)form; b[4] = 1; BitConverter.GetBytes((ushort)zone).CopyTo(b, 8); b[10] = b[11] = 0xFF; b[12] = (byte)look; b[16] = (byte)(rail ? 1 : 0);
        for (int i = 0; i < at.Length; i++) BitConverter.GetBytes(at[i]).CopyTo(b, 20 + i * 4); return b;
    }

    static uint[] Points()
    {
        uint at = _c.U32(Data + 0x194) + 8; return [.. Enumerable.Range(0, (int)Math.Min(_c.U32(at - 4), 6)).Select(i => { var m = _c.Bytes(at + (uint)i * 0xDC, 0xDC)!; return MonCodec.TryDecodeDs(m) ? BitConverter.ToUInt32(m, 0x10) : 0; })];
    }

    static void Run(string[] args)
    {
        var o = new Dictionary<string, string>(); var pos = new List<string>(); for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = args[++i]; else pos.Add(args[i]);
        var rom = Path.GetFullPath(pos[0]); var work = Path.GetFullPath(o.GetValueOrDefault("work") ?? Path.Combine(Path.GetTempPath(), "voyage")); var saves = Path.Combine(work, "saves"); Directory.CreateDirectory(saves);
        var info = CoreCatalog.Get(o.GetValueOrDefault("core") ?? "desmume"); var name = Path.GetFileNameWithoutExtension(rom);
        if (o.TryGetValue("sav", out var sav) && info.Id == "desmume") { File.Delete(Path.Combine(saves, name + ".dsv")); var d = File.ReadAllBytes(sav); File.WriteAllBytes(Path.Combine(saves, name + ".sav"), PokeCoop.Core.Storage.SaveStore.IsDsv(d) ? d[..^122] : d); }
        using var core = _c = new LibretroCore(info, Path.GetFullPath(Path.Combine(o["cores"], info.FileName)), Path.Combine(work, "system"), saves, null); core.Load(rom, GameSystem.NintendoDS);
        if (sav != null && info.Id != "desmume") { var d = File.ReadAllBytes(sav); core.SetSaveRam(PokeCoop.Core.Storage.SaveStore.IsDsv(d) ? d[..^122] : d); }
        _e = VoyageGen5.For(RomFile.Identify(rom)) ?? throw new InvalidDataException("jeu non pris en charge"); _g = VoyageGen5.Create(RomFile.Identify(rom)) ?? throw new InvalidDataException("jeu non pris en charge"); if (o.ContainsKey("xp")) _xp = Gen5Experience.Create(_e.Code);
        if (o.TryGetValue("state", out var st)) Console.WriteLine($"état : {core.LoadState(File.ReadAllBytes(st))}");
        _track = GameTrackers.Create(core, RomFile.Identify(rom)); _travel = new(null, null, _g, _ => null, () => Console.WriteLine($"  {_f} copie de secours")); _travel.Notice += n => Console.WriteLine($"  {_f} message : {n.Text}");
        byte[]? kept = null; if (!o.ContainsKey("pilote")) { _held = _travel; _travel = null; }
        foreach (var line in o["script"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); int N(int i, int d = 0) => i < w.Length ? Convert.ToInt32(w[i], w[i].StartsWith("0x") ? 16 : 10) : d; string File_(string ext) => Path.Combine(work, w[1] + ext);
            void Leave(byte[]? spot) { Console.WriteLine($"  {_f} valable={spot == null || _g.Valid(spot)} libre={_g.Ready(core)} bloqué={_g.Stuck(core) ?? "non"} centre={_g.HasHome(core)} demandé={_g.Go(core, spot)}"); }
            switch (w[0])
            {
                case "wait": for (int i = 0; i < N(1); i++) Step(); break;
                case "go": Leave(Spot(N(1), false, N(5, 2), N(6), (N(2) << 16) + 0x8000, N(4), (N(3) << 16) + 0x8000)); break;
                case "rail": Leave(Spot(N(1), true, N(5, 2), 0, N(2) | 1 << 16 | 3 << 24, N(4) & 0xFFFF | N(3) << 16)); break;
                case "here": kept = _g.Here(core, out var why); Console.WriteLine($"  {_f} ici : {(kept == null ? why ?? "pas libre" : Convert.ToHexString(kept))} ; {Where(true)}"); break;
                case "back": Leave(kept); break;
                case "home": Leave(null); break;
                case "until": { var want = Enum.Parse<TravelPhase>(w[1]); int i = 0; while (_g.Phase(core) != want && i++ < N(2, 1200)) Step(); Console.WriteLine($"  {_f} {(_g.Phase(core) == want ? "atteint" : "PAS ATTEINT")} : {want} en {i} images"); if (want == TravelPhase.Arrived) _g.Clear(core); break; }
                case "free": { int i = 0; while (!_g.Ready(core) && i++ < N(1, 1200)) Step(); Console.WriteLine($"  {_f} libre={_g.Ready(core)} après {i} images : {Where(true)}"); break; }
                case "mash": { int i = 0; while (!_g.Ready(core) && i++ < N(1, 1200)) Step(i % 16 < 6 ? new(PadButtons.B) : default); Console.WriteLine($"  {_f} libre={_g.Ready(core)} après {i} images : {Where(true)}"); break; }
                case "pilot": (_travel, _held) = (_held ?? _travel, null); break;
                case "unstuck": (_travel ??= _held)!.Unstuck(); break;
                case "hunt": { int i = 0; while (!InBattle && i++ < N(1, 3000)) Step(new(i / 30 % 2 == 0 ? PadButtons.Left : PadButtons.Right)); Console.WriteLine($"  {_f} combat={InBattle} après {i} images"); break; }
                case "peace": { int i = 0; while (!_g.Ready(core) && i++ < N(1, 3000)) { if (i % 40 < 6) Step(new(PadButtons.None, true, 128, 180)); else if (i % 40 is > 20 and < 26) Step(new(PadButtons.B)); else Step(); } Console.WriteLine($"  {_f} libre={_g.Ready(core)} après {i} images : {Where(true)}"); break; }
                case "duo": Console.WriteLine($"  {_f} programme du duo posé : {PokeCoop.Pokemon.Duo.DuoRam.Install(core) && core.LoadState(core.SaveState()!)}"); break;
                case "repel": { var rp = new PermanentRepel { Enabled = true }; rp.Sync(core); Console.WriteLine($"  {_f} repousse : {core.U16(0x021A0AF0):X}"); break; }
                case "xp": (_share, _cap) = (N(1), N(2)); break;
                case "info": Console.WriteLine($"  {_f} {_snap?.GameName} {_snap?.Support} {_snap?.SaveLoaded} badges={_snap?.Badges} lieu={_snap?.Position?.ZoneName} champ={_snap?.InOverworld} : {string.Join(", ", _snap?.Party.Select(m => $"{m.SpeciesName} N.{m.Level} {m.Hp}/{m.MaxHp}") ?? [])}"); break;
                case "gains": { var now = Points(); if (_had.Length > 0) Console.WriteLine($"  {_f} gains {string.Join(" ", now.Select((v, i) => $"{i + 1}:{v - _had[i]}"))}"); _had = now; break; } // XP gagnée depuis le « gains » d'avant, le premier ne dit rien
                case "strong": // l'équipe frappe fort, pour finir vite un combat
                    { uint at = _c.U32(Data + 0x194) + 8; for (uint i = 0; i < 6 && i < _c.U32(at - 4); i++) { var m = _c.Bytes(at + i * 0xDC, 0xDC)!; if (!MonCodec.TryDecodeDs(m)) continue; for (int k = 0x8E; k < 0x9C; k += 2) BitConverter.TryWriteBytes(m.AsSpan(k), (ushort)300); _c.Write(at + i * 0xDC, MonCodec.EncodeDs(m)); } break; }
                case "fight": { int i = 0; while (!_g.Ready(core) && i++ < N(1, 9000)) Step(new(_f % 24 >= 4 ? PadButtons.None : _f / 24 % 10 < 6 ? PadButtons.A : PadButtons.B)); Console.WriteLine($"  {_f} combat fini={_g.Ready(core)} après {i} images"); break; }
                case "menu": { int i = 0, seen = 0; while ((seen = MoveMenu.Read(core.Frame, core.Width, core.Height)) == 0 && i++ < 2400) Step(new(i % 60 is > 40 and < 46 ? PadButtons.A : PadButtons.None)); Console.WriteLine($"  {_f} menu={seen} {string.Join(", ", _snap?.Matchup?.Mine.FirstOrDefault()?.Moves.Select(m => $"{m.Name} ×{string.Join('/', m.Against ?? [])}") ?? [])}"); break; }
                case "where": Console.WriteLine($"  {_f} {Where(true)}"); break;
                case "shot": File.WriteAllBytes(File_(".png"), Png.Encode(core.Frame, core.Width, core.Height)); break;
                case "state": File.WriteAllBytes(File_(".state"), core.SaveState()!); break;
                case "load": Console.WriteLine($"  {_f} rechargé : {core.LoadState(File.ReadAllBytes(File_(".state")))}"); break;
                case "ram": File.WriteAllBytes(File_(".ram"), core.Bytes(0x02000000, 0x400000)!); break;
                case "sram": File.WriteAllBytes(File_(".sav"), core.GetSaveRam() is { Length: > 0 } sr ? sr : Shared(Path.Combine(saves, name + ".dsv"))); break;
                case "reset": core.Reset(); break;
                case "sum": Console.WriteLine($"  somme 0x{VoyageGen5.Sum(core, _e):X8}"); break;
                case "poke": core.Write(Convert.ToUInt32(w[1], 16), Convert.FromHexString(w[2])); break;
                case var t when t.StartsWith("T@"): { var xy = t[2..].Split(','); for (int i = 0; i < N(1, 6); i++) Step(new(PadButtons.None, true, byte.Parse(xy[0]), byte.Parse(xy[1]))); for (int i = 0; i < N(2); i++) Step(); break; }
                default: { var k = Enum.Parse<PadButtons>(w[0].Replace('+', ',')); for (int r = 0; r < N(3, 1); r++) { for (int i = 0; i < N(1, 8); i++) Step(new(k)); for (int i = 0; i < N(2); i++) Step(); } break; }
            }
        }
        Console.WriteLine($"  {_f} fin : {Where(true)} ; phase {_g.Phase(core)}");
    }
}
