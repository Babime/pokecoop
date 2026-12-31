using System.Runtime.CompilerServices;
using System.Text;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Jeux;

/// <summary>Exécute un scénario sur Rouge Feu ou Vert Feuille. Toutes les sorties vont dans --work.</summary>
internal static class KantoLab
{
    [ModuleInitializer]
    internal static void Hook()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (args is not [("kanto" or "kanto-sommes") and var command, _, ..]) return;
        Console.OutputEncoding = Encoding.UTF8;
        if (command == "kanto-sommes") { Sums(args[1..]); Environment.Exit(0); }
        try { Run(args[1], args[2..]); Environment.Exit(0); }
        catch (Exception e) { Console.Error.WriteLine(e); Environment.Exit(1); }
    }

    /// <summary>Sommes à reporter dans KantoRom.cs après une compilation.</summary>
    static void Sums(string[] roms)
    {
        foreach (var path in roms)
        {
            var rom = File.ReadAllBytes(path);
            var code = KantoRom.CodeOf(rom)!;
            foreach (var program in KantoRom.Programs)
                Console.WriteLine($"{code} {program.Name} 0x{KantoRom.Fingerprint(rom, program.Load(code)):X8} attendu 0x{program.Expected(code):X8}");
        }
    }

    static void Run(string path, string[] args)
    {
        var options = args.Chunk(2).ToDictionary(pair => pair[0], pair => pair[1]);
        var work = Path.GetFullPath(options["--work"]);
        Directory.CreateDirectory(Path.Combine(work, "saves"));
        var info = CoreCatalog.Get(options.GetValueOrDefault("--core", "mgba"));
        var cores = options.GetValueOrDefault("--cores") ?? Environment.GetEnvironmentVariable("POKECOOP_CORES") ?? "cores";
        var rom = RomFile.Identify(path);
        var support = GameSupports.For(rom) as KantoGba ?? throw new InvalidDataException("Cartouche non reconnue.");
        using var core = new LibretroCore(info, Path.GetFullPath(Path.Combine(cores, info.FileName)), Path.Combine(work, "system"), Path.Combine(work, "saves"), null);
        IGameExperience? experience = null;
        bool active = !options.ContainsKey("--quiet");
        core.Load(path, GameSystem.GameBoyAdvance, bytes => support.Prepare(bytes, active, out experience));
        if (options.TryGetValue("--sav", out var save) && !core.SetSaveRam(File.ReadAllBytes(save)))
            throw new InvalidDataException("Sauvegarde refusée.");
        if (options.TryGetValue("--state", out var state) && !core.LoadState(File.ReadAllBytes(state)))
            throw new InvalidDataException("État refusé.");

        var tracker = GameTrackers.Create(core, rom);
        TrackerSnapshot snapshot = tracker.Update(core.FrameCount);
        string? battle = null;
        var repel = new PermanentRepel(support);
        var travel = support.Travel(rom);
        var kit = new KantoKit(core, File.ReadAllBytes(path));
        int share = 0, cap = 0;
        ChallengeEngine? challenge = null;
        byte[]? spot = null;
        void Leave(byte[]? to) => Console.WriteLine($"{core.FrameCount} départ valable={to == null || travel!.Valid(to)} libre={travel!.Ready(core)} bloqué={travel.Stuck(core) ?? "non"} centre={travel.HasHome(core)} demandé={travel.Go(core, to)}");
        void Step(PadButtons buttons)
        {
            repel.Sync(core);
            if (active && experience != null)
                experience.Apply(core, share, challenge?.LevelCapFor(support.Name, experience.ReadBadges(core)) ?? cap);
            else experience?.Silence(core);
            core.Run(new(buttons));
            snapshot = tracker.Update(core.FrameCount);
            challenge?.Observe(snapshot, [], []);
            var next = snapshot.Battle is { } b ? $"{b.Kind} {b.Result} {string.Join(", ", b.Foes.Select(mon => mon.SpeciesName))}" : null;
            if (next != battle) Console.WriteLine($"{core.FrameCount} combat {next ?? "terminé"}");
            battle = next;
        }

        foreach (var line in options["--script"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int Number(int index, int fallback = 0) => index < words.Length ? int.Parse(words[index]) : fallback;
            uint Address() => Convert.ToUInt32(words[1], 16);
            string Output(string extension) => Path.Combine(work, Path.GetFileName(words[1]) + extension);
            switch (words[0])
            {
                case "info":
                    Console.WriteLine($"{support.Name} {snapshot.Support} {snapshot.SaveLoaded} {snapshot.TrainerName} badges={snapshot.Badges} argent={snapshot.Money} balls={snapshot.BallCount}");
                    Console.WriteLine($"{snapshot.Position} champ={snapshot.InOverworld} libre={snapshot.FieldOverlayClear} avatar={tracker.CaptureAvatar() != null}");
                    Console.WriteLine(string.Join(", ", snapshot.Party.Select(p => $"{p.SpeciesName} N.{p.Level} PV={p.Hp}/{p.MaxHp}")));
                    break;
                case "peek":
                    Console.WriteLine($"{words[1]} {Convert.ToHexString(core.Bytes(Address(), Number(2, 4)) ?? [])}");
                    break;
                case "poke":
                    if (!core.Write(Address(), Convert.FromHexString(words[2]))) throw new InvalidOperationException("Écriture refusée.");
                    break;
                case "xp": (share, cap) = (Number(1), Number(2)); break;
                case "challenge":
                    challenge = new();
                    challenge.Start("test", new(Enum.Parse<ChallengeMode>(words[1]), StartAtFirstBalls: false, LevelCaps: LevelCaps.Auto));
                    break;
                case "challenge-info":
                    if (challenge == null || experience == null) throw new InvalidOperationException("Défi indisponible.");
                    Console.WriteLine($"{challenge.Rules.Mode} badges={experience.ReadBadges(core)} limite={challenge.LevelCapFor(support.Name, experience.ReadBadges(core))}");
                    foreach (var entry in challenge.Entries) Console.WriteLine($"{entry.SlotName} {entry.Outcome}");
                    break;
                case "party": Console.WriteLine($"{core.FrameCount} {kit.Describe()}"); break;
                case "mon": // place espèce niveau objet attaque…
                    kit.Give(Number(1), kit.Make(Number(2), Number(3), words[5..].Select(int.Parse).ToArray(), Number(4), (uint)(Number(1) + 1)));
                    break;
                case "hp": kit.Hp(Number(1), Number(2)); break;
                case "points": kit.SetExp(Number(1), (uint)Number(2)); break;
                case "badges": kit.Badges(Number(1)); break;
                case "item": kit.Item(Number(1), Number(2), Number(3)); break;
                case "masterballs": kit.MasterBalls(Number(1)); break;
                case "bag": Console.WriteLine($"{core.FrameCount} sac {kit.Bag()}"); break;
                case "encounters":
                    var position = snapshot.Position ?? throw new InvalidOperationException("Carte indisponible.");
                    var encounters = WildZones.Read(path, rom.GameCode, position.ZoneName, options.ContainsKey("--mixed"), $"route:{position.ZoneId}");
                    if (encounters is not { Exact: true }) throw new InvalidDataException("Rencontres exactes indisponibles.");
                    var icons = support.Icons(core, path);
                    foreach (var group in encounters.Groups)
                    {
                        Console.WriteLine($"{group.Method} : {string.Join(", ", group.Mons.Select(m => $"{m.Species} N.{m.MinLevel}-{m.MaxLevel} {m.Rate}%"))}");
                        foreach (var mon in group.Mons)
                            if (icons(mon.Dex) is not { Width: 32, Height: 32 } icon || !icon.Pixels.Any(pixel => pixel != 0))
                                throw new InvalidDataException($"Icône illisible : {mon.Dex}");
                    }
                    break;
                case "trainer": kit.Fight(Number(1)); break;
                case "wild": kit.Wild(Number(1), Number(2)); break;
                case "set": kit.SetBattleStyle(); break;
                case "fight": // A jusqu'à la fin du combat, puis retour sur la carte
                    int turns = 0;
                    while (!(snapshot.Battle is { Result: PokeCoop.Core.Pokemon.BattleResult.None }) && turns++ < 900) Step(PadButtons.None);
                    for (turns = 0; !(snapshot.FieldOverlayClear && snapshot.Battle is not { Result: PokeCoop.Core.Pokemon.BattleResult.None }) && turns < Number(1, 20000); turns++) Step(turns % 16 < 5 ? PadButtons.A : PadButtons.None);
                    Console.WriteLine($"{core.FrameCount} fin du combat après {turns} images, argent {kit.Money}");
                    break;
                case "go": // groupe carte x y [regard] [niveau]
                    var asked = new byte[12];
                    (asked[0], asked[1], asked[2], asked[3], asked[4]) = (1, (byte)Number(5, 1), (byte)Number(1), (byte)Number(2), (byte)Number(6));
                    BitConverter.GetBytes((short)Number(3)).CopyTo(asked, 6);
                    BitConverter.GetBytes((short)Number(4)).CopyTo(asked, 8);
                    Leave(asked);
                    break;
                case "here":
                    spot = travel!.Here(core, out var problem);
                    Console.WriteLine($"{core.FrameCount} ici {(spot == null ? problem ?? "pas libre" : Convert.ToHexString(spot))}");
                    break;
                case "back": Leave(spot); break;
                case "home": Leave(null); break;
                case "arrive":
                    int waited = 0;
                    while (travel!.Phase(core) != TravelPhase.Arrived && waited++ < 1200) Step(PadButtons.None);
                    Console.WriteLine($"{core.FrameCount} phase {travel.Phase(core)} après {waited} images");
                    travel.Clear(core);
                    goto case "info";
                case "load":
                    Console.WriteLine($"rechargé {core.LoadState(File.ReadAllBytes(Output(".state")))}");
                    break;
                case "repel":
                    repel.Enabled = Number(1) != 0;
                    break;
                case "free":
                    for (int frame = 0; frame < Number(1, 1500) && !snapshot.FieldOverlayClear; frame++)
                        Step(frame % 30 < 4 ? PadButtons.A : PadButtons.None);
                    break;
                case "menu": // A de temps en temps, jusqu'à voir le menu d'attaque
                    for (int i = 0; i < 2400 && support.Moves.Read(core.Frame, core.Width, core.Height, 4) == 0; i++) Step(i % 60 is > 40 and < 46 ? PadButtons.A : PadButtons.None);
                    break;
                case "hunt": // d'un côté à l'autre jusqu'à un combat, en restant dans les hautes herbes
                    for (int i = 0; i < Number(1, 2000) && snapshot.Battle == null; i++) Step(i / 34 % 2 == 0 ? PadButtons.Left : PadButtons.Right);
                    break;
                case "moves":
                    var moves = snapshot.Matchup?.Mine.FirstOrDefault()?.Moves ?? [];
                    int visible = support.Moves.Read(core.Frame, core.Width, core.Height, moves.Count);
                    Console.WriteLine($"attaques={moves.Count} boutons={visible}");
                    for (int i = 0; i < moves.Count; i++)
                        if ((visible & (1 << i)) != 0 && moves[i].Against is { } effects)
                            Console.WriteLine($"{moves[i].Name} : {string.Join(", ", effects.Select(effect => $"×{effect}"))}");
                    break;
                case "shot":
                    File.WriteAllBytes(Output(".png"), Png.Encode(core.Frame, core.Width, core.Height));
                    break;
                case "state":
                    File.WriteAllBytes(Output(".state"), repel.CleanSaveState(core)!);
                    break;
                case "sram":
                    File.WriteAllBytes(Output(".sav"), core.GetSaveRam()!);
                    break;
                case "bank":
                    KantoBank.Check(Output(".sav"), Path.Combine(work, Path.GetFileName(words[2]) + ".sav"), path);
                    break;
                default:
                    var buttons = words[0] == "wait" ? PadButtons.None : Enum.Parse<PadButtons>(words[0].Replace('+', ','));
                    for (int repeat = 0; repeat < Number(3, 1); repeat++)
                    {
                        for (int frame = 0; frame < Number(1, 8); frame++) Step(buttons);
                        for (int frame = 0; frame < Number(2); frame++) Step(PadButtons.None);
                    }
                    break;
            }
        }
    }
}
