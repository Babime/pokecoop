using System.Runtime.CompilerServices;
using System.Text;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon;
using PokeCoop.Pokemon.Jeux;

/// <summary>Exécute un scénario sur Rouge Feu ou Vert Feuille. Toutes les sorties vont dans --work.</summary>
internal static class KantoLab
{
    [ModuleInitializer]
    internal static void Hook()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (args is not ["kanto", _, ..]) return;
        Console.OutputEncoding = Encoding.UTF8;
        try { Run(args[1], args[2..]); Environment.Exit(0); }
        catch (Exception e) { Console.Error.WriteLine(e); Environment.Exit(1); }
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
        core.Load(path, GameSystem.GameBoyAdvance, bytes => support.Prepare(bytes, true));
        if (options.TryGetValue("--sav", out var save) && !core.SetSaveRam(File.ReadAllBytes(save)))
            throw new InvalidDataException("Sauvegarde refusée.");
        if (options.TryGetValue("--state", out var state) && !core.LoadState(File.ReadAllBytes(state)))
            throw new InvalidDataException("État refusé.");

        var tracker = GameTrackers.Create(core, rom);
        TrackerSnapshot snapshot = tracker.Update(core.FrameCount);
        string? battle = null;
        bool repel = false;
        void Step(PadButtons buttons)
        {
            support.SyncRepel(core, repel);
            core.Run(new(buttons));
            snapshot = tracker.Update(core.FrameCount);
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
                case "repel":
                    repel = Number(1) != 0;
                    break;
                case "free":
                    for (int frame = 0; frame < Number(1, 1500) && !snapshot.FieldOverlayClear; frame++)
                        Step(frame % 30 < 4 ? PadButtons.A : PadButtons.None);
                    break;
                case "moves":
                    int count = snapshot.Matchup?.Mine.FirstOrDefault()?.Moves.Count ?? 0;
                    Console.WriteLine($"attaques={count} boutons={support.Moves?.Read(core.Frame, core.Width, core.Height, count)}");
                    break;
                case "shot":
                    File.WriteAllBytes(Output(".png"), Png.Encode(core.Frame, core.Width, core.Height));
                    break;
                case "state":
                    File.WriteAllBytes(Output(".state"), support.CleanSaveState(core, repel)!);
                    break;
                case "sram":
                    File.WriteAllBytes(Output(".sav"), core.GetSaveRam()!);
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
