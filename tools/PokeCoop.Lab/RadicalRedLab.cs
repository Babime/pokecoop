using System.Runtime.CompilerServices;
using System.Text;
using PokeCoop.Bank;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon;
using PokeCoop.Pokemon.Jeux;

/// <summary>lab rr mgba|gpsp rom.gba --work dossier --sav copie.sav [--route 1] --script "boot; info; hunt 1500; wait 400; A 6 30; info"</summary>
public static class RadicalRedLab
{
    [ModuleInitializer]
    internal static void Hook()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (a.FirstOrDefault() != "rr") return;
        Console.OutputEncoding = Encoding.UTF8;
        try { Run(a); }
        catch (Exception e) { Console.WriteLine(e); Environment.Exit(1); }
        Environment.Exit(0);
    }

    static void Run(string[] args)
    {
        var options = new Dictionary<string, string>();
        for (int i = 3; i < args.Length; i += 2) options.Add(args[i], args[i + 1]);
        var work = Path.GetFullPath(options["--work"]);
        // Un dossier par essai : deux moteurs peuvent tourner en même temps.
        var saves = Directory.CreateDirectory(Path.Combine(work, "saves", args[1] + options.GetValueOrDefault("--id"))).FullName;
        var info = CoreCatalog.Get(args[1]);
        var rom = RomFile.Identify(Path.GetFullPath(args[2]));
        var game = GameSupports.For(rom) as RadicalRed ?? throw new InvalidDataException();
        using var c = new LibretroCore(info, Path.Combine(Environment.GetEnvironmentVariable("POKECOOP_CORES")!, info.FileName),
            Path.Combine(work, "system"), saves, null);
        c.Load(rom.Path, rom.System, r => game.Prepare(r, true));
        var sav = File.ReadAllBytes(options["--sav"]);
        if (options.ContainsKey("--route"))
            sav = TradeLab.Prepare(sav, "TEST", 0x12345678, [
                new(25, "PIKA", 0x23355541, [85, 33, 45, 98], 28),
                new(35, "FAIRY", 0x53992437, [1], 28),
                new(1200, "BUG", 0x9898EE11, [33], 26)], (3, 19, 14, 26));
        if (!c.SetSaveRam(sav[..0x20000])) throw new InvalidDataException();
        var tracker = GameTrackers.Create(c, rom);
        TrackerSnapshot? s = null;
        BattleResult? last = null;
        var repel = new PermanentRepel(game);
        int share = 0, cap = 0;
        var xp = game.Experience(c.Prepared);
        var travel = game.Travel(rom)!;
        byte[]? spot = null;
        using var image = new RomImage(rom.Path);
        Console.WriteLine($"préparé={c.Prepared}");
        void Step(PadButtons k = PadButtons.None)
        {
            xp?.Apply(c, share, cap);
            repel.Sync(c);
            c.Run(new(k));
            s = tracker.Update(c.FrameCount);
            if (s.Battle?.Result == last) return;
            last = s.Battle?.Result;
            Console.WriteLine($"{c.FrameCount} {s.Battle?.Kind} {last} {s.Battle?.Foes.FirstOrDefault()?.SpeciesName}");
        }
        void Keys(PadButtons k, int count, int gap = 0, int repeat = 1)
        {
            for (int r = 0; r < repeat; r++)
            {
                for (int i = 0; i < count; i++) Step(k);
                for (int i = 0; i < gap; i++) Step();
            }
        }
        foreach (var line in options["--script"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int N(int n, int d = 0) => n < w.Length ? int.Parse(w[n]) : d;
            string FileName(string ext) => Path.Combine(work, w[1] + ext);
            switch (w[0])
            {
                case "boot":
                    Keys(PadButtons.None, 180); Keys(PadButtons.Start, 6, 40, 6); Keys(PadButtons.A, 6, 40, 4); Keys(PadButtons.None, 240);
                    if (options.ContainsKey("--route"))
                    {
                        // Le laboratoire câble donne des niveaux 20, au-dessus du premier plafond.
                        for (uint j = 0; j < 3; j++)
                        {
                            uint at = 0x02024284 + j * 100;
                            c.Write(at + 0x24, BitConverter.GetBytes(j == 1 ? 800 : 1000));
                            c.Write(at + 0x54, [10]);
                        }
                        c.Write(c.U32(0x0203989C), [1, 0, 5, 0]); // Master Balls
                        c.Write(c.U32(0x0203988C), [68, 0, 5, 0]); // Super Bonbons
                        Step();
                    }
                    break;
                case "info":
                    Console.WriteLine($"menu={game.Moves.Read(c.Frame, c.Width, c.Height, 4)}");
                    if (s?.Matchup is { } matchup)
                        foreach (var move in matchup.Mine.SelectMany(m => m.Moves))
                            Console.WriteLine($"{move.Name} {move.Type} {string.Join('/', move.Against ?? [])}");
                    Console.WriteLine($"{c.FrameCount} {s} avatar={tracker.CaptureAvatar()?.Width}");
                    for (int j = 0; j < s!.Party.Count; j++)
                    {
                        var mon = s.Party[j];
                        Console.WriteLine($"{mon.Species} #{mon.NationalDex} {mon.SpeciesName} {string.Join('/', mon.Types)} N.{mon.Level} PV={mon.Hp} XP={c.U32(0x020242A8 + (uint)j * 100)}");
                    }
                    break;
                case "hunt":
                    for (int i = 0; i < N(1, 2000) && s?.Battle == null; i++) Step(i / 42 % 2 == 0 ? PadButtons.Left : PadButtons.Right);
                    break;
                case "menu": // A de temps en temps, jusqu'à voir le menu d'attaque
                    for (int i = 0; i < 2400 && game.Moves.Read(c.Frame, c.Width, c.Height, 4) == 0; i++) Step(i % 60 is > 40 and < 46 ? PadButtons.A : PadButtons.None);
                    break;
                case "here":
                    spot = travel.Here(c, out var why);
                    Console.WriteLine($"ici={Convert.ToHexString(spot ?? [])} {why} libre={travel.Ready(c)} maison={travel.HasHome(c)} phase={travel.Phase(c)}");
                    break;
                case "go": Console.WriteLine(travel.Go(c, [1, 1, (byte)N(1), (byte)N(2), 0, 0, (byte)N(3), 0, (byte)N(4), 0])); break;
                case "home": Console.WriteLine(travel.Go(c, null)); break;
                case "back": Console.WriteLine(spot != null && travel.Go(c, spot)); break;
                case "clear": Console.WriteLine(travel.Phase(c)); travel.Clear(c); break;
                case "wild":
                    foreach (var g in game.Wild(rom.Path, line[5..], "", false)?.Groups ?? [])
                        Console.WriteLine($"{g.Method} : {string.Join(" ; ", g.Mons.Select(m => $"{m.Species} {m.MinLevel}-{m.MaxLevel} {(m.UpTo ? "<=" : "")}{m.Rate}% {m.Seasons}"))}");
                    break;
                case "save": File.WriteAllBytes(FileName(".sav"), c.GetSaveRam()!); break;
                case "insert": // une autre sauvegarde, puis redémarrage
                    c.SetSaveRam(File.ReadAllBytes(FileName(".sav"))[..0x20000]); c.Reset(); break;
                case "bank": // bank copie.sav -1.2>0.5 … : boîte.case, B devant pour la banque
                {
                    var file = FileName(".sav"); var dir = Path.Combine(work, "banque" + args[1]);
                    var session = SaveSession.Open(file, null, rom.Path); var bank = new PokemonBank(dir); var tx = new BankTransaction(bank, session);
                    Console.WriteLine($"{session.Game} {session.TrainerName} {session.PlayTime} lecture seule={session.ReadOnlyReason}");
                    SlotRef At(string t) { bool b = t[0] == 'B'; var n = (b ? t[1..] : t).Split('.').Select(int.Parse).ToArray(); return b ? SlotRef.Bank(n[0], n[1]) : new(session.Id, n[0], n[1]); }
                    foreach (var move in w[2..]) { var m = move.Split('>'); var res = tx.Swap(At(m[0]), At(m[1])); Console.WriteLine($"{move} {res.Success} {res.Error}"); }
                    var done = tx.Commit(); Console.WriteLine($"écrit={done.Success} {done.Error}");
                    foreach (var m in session.Party.Concat(session.Boxes.SelectMany(b => b.Slots)).Where(m => m != null))
                        Console.WriteLine($"{m!.SpeciesName} « {m.Nickname} » N.{m.Level} {m.Gender} {m.Ability} {m.Nature} {string.Join('/', m.Types)} [{string.Join(", ", m.Moves)}] {m.HeldItemName} IV={string.Join('/', m.IVs)}");
                    break;
                }
                case "boxes": // les boîtes que le jeu a en mémoire
                    for (int b = 0; b < 25; b++)
                        for (int k = 0; k < 30; k++)
                        {
                            uint at = image.U32(0x1148930 + 4 * b) + 58u * (uint)k;
                            if (c.U16(at + 0x1C) != 0) Console.WriteLine($"boîte {b} case {k} {Convert.ToHexString(c.Bytes(at, 58)!)}");
                        }
                    break;
                case "xp": share = N(1); cap = N(2); break;
                case "repel": repel.Enabled = N(1) != 0; break;
                case "wait": Keys(PadButtons.None, N(1)); break;
                case "shot": File.WriteAllBytes(FileName(".png"), Png.Encode(c.Frame, c.Width, c.Height)); break;
                case "state": File.WriteAllBytes(FileName(".st"), repel.CleanSaveState(c)!); break;
                case "load": if (!c.LoadState(File.ReadAllBytes(FileName(".st")))) throw new InvalidDataException(); break;
                case "poke": c.Write(Convert.ToUInt32(w[1], 16), Convert.FromHexString(w[2])); break;
                case "peek": Console.WriteLine($"{w[1]} {Convert.ToHexString(c.Bytes(Convert.ToUInt32(w[1], 16), N(2, 4))!)}"); break;
                default: Keys(Enum.Parse<PadButtons>(w[0]), N(1, 6), N(2), N(3, 1)); break;
            }
        }
    }
}
