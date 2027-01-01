// Banc de test sans interface : lance un moteur, joue un script de touches, mesure et capture.
// usage : lab run <coeur> <rom> [--sav f] [--state f] [--script "wait:600;A:8;..."] [--shot out.png] [--savestate f]
using System.Diagnostics;
using PokeCoop.Core.Emulation;

if (args is ["essais", ..]) return EssaisLab.Start(args[1..]);
if (args is ["especes", ..]) return EspecesLab.Start(args[1..]);
// Refait le paquet livré avec PokeCoop : lab paquet <rom Noir 2> <rom Boundless Black 2> src\PokeCoop.Pokemon\TousPokemon\noir2-tous.paquet
if (args is ["paquet", var noir2, var boundless, var package]) { PokeCoop.Pokemon.TousPokemon.Noir2Etendu.MakePackage(noir2, boundless, package); Console.WriteLine($"PAQUET {new FileInfo(package).Length} octets"); return 0; }
var opt = new Dictionary<string, string>(); var pos = new List<string>();
for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) { opt[args[i][2..]] = i + 1 < args.Length ? args[++i] : ""; } else pos.Add(args[i]);
if (opt.ContainsKey("log")) LibretroCore.Log = Console.WriteLine;
var cores = opt.GetValueOrDefault("cores") ?? Environment.GetEnvironmentVariable("POKECOOP_CORES") ?? "cores";
if (pos.Count >= 3 && pos[0] is "rally") return await RallyLab.Start(args);
if (pos.Count >= 3 && pos[0] is "shared" or "link" or "watch") return await NetLab.Run(pos[0], pos[1], pos[2], opt, Path.GetFullPath(cores));
if (pos.Count < 3 || pos[0] != "run") { Console.WriteLine("lab run <coeur> <rom> [options]"); return 1; }

var info = CoreCatalog.Get(pos[1]); var rom = Path.GetFullPath(pos[2]);
var sys = Path.GetExtension(rom).ToLowerInvariant() switch { ".gba" => GameSystem.GameBoyAdvance, ".nds" => GameSystem.NintendoDS, ".gbc" => GameSystem.GameBoyColor, _ => GameSystem.GameBoy };
var work = opt.GetValueOrDefault("work") ?? Path.Combine(Path.GetTempPath(), "pokecoop-lab"); Directory.CreateDirectory(work);
work = Path.GetFullPath(work); Directory.CreateDirectory(Path.Combine(work, "saves"));
if (info.Id == "desmume" && opt.TryGetValue("sav", out var ds)) { File.Delete(Path.Combine(work, "saves", Path.GetFileNameWithoutExtension(rom) + ".dsv")); File.Copy(ds, Path.Combine(work, "saves", Path.GetFileNameWithoutExtension(rom) + ".sav"), true); }
using var core = new LibretroCore(info, Path.GetFullPath(Path.Combine(cores, info.FileName)), Path.Combine(work, "system"), Path.Combine(work, "saves"), opt.TryGetValue("opt", out var op) ? op.Split(',').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]) : null);
core.Load(rom, sys);
if (opt.TryGetValue("sav", out var sav)) Console.WriteLine($"sav: {core.SetSaveRam(File.ReadAllBytes(sav))}");
Console.WriteLine($"{core.LibraryName} {core.LibraryVersion} {core.Width}x{core.Height} {core.Fps:F2} fps {core.SampleRate} Hz net={core.HasNetpacket} save={core.GetSaveRam()?.Length}");
Console.WriteLine("maps: " + string.Join(" ", core.DescribeMaps()));
if (opt.TryGetValue("state", out var st)) Console.WriteLine($"state: {core.LoadState(File.ReadAllBytes(st))}");
var sw = Stopwatch.StartNew(); long f0 = core.FrameCount; int audio = 0;
foreach (var step in (opt.GetValueOrDefault("script") ?? "wait:600").Split(';', StringSplitOptions.RemoveEmptyEntries))
{
    var p = step.Split(':'); var n = p.Length > 1 ? int.Parse(p[1]) : 8; var gap = p.Length > 2 ? int.Parse(p[2]) : 0; var rep = p.Length > 3 ? int.Parse(p[3]) : 1;
    if (p[0] == "SL") { var z = core.SaveState()!; Console.WriteLine($"save+load @{core.FrameCount}: {core.LoadState(z)} ({z.Length})"); continue; }
    if (p[0] == "RND") { var rg = new Random(n); PadButtons[] ks = [PadButtons.A, PadButtons.Up, PadButtons.Down, PadButtons.Left, PadButtons.Right, PadButtons.B, PadButtons.Start, PadButtons.None]; for (int i = 0; i < gap / 8; i++) { var k = ks[rg.Next(8)] | ks[rg.Next(8)]; for (int j = 0; j < 8; j++) core.Run(new(k)); } continue; }
    InputState inp = default;
    if (p[0].StartsWith("T@")) { var xy = p[0][2..].Split(','); inp = new(PadButtons.None, true, byte.Parse(xy[0]), byte.Parse(xy[1])); }
    else if (p[0] != "wait") inp = new(Enum.Parse<PadButtons>(p[0].Replace('+', ',')));
    for (int r = 0; r < rep; r++) { for (int i = 0; i < n; i++) { core.Run(inp); audio += core.Audio.Length; } for (int i = 0; i < gap; i++) { core.Run(default); audio += core.Audio.Length; } }
}
var frames = core.FrameCount - f0; Console.WriteLine($"{frames} images en {sw.ElapsedMilliseconds} ms = {frames / sw.Elapsed.TotalSeconds:F0} fps ; audio {audio / 2} ; image {core.Width}x{core.Height}");
if (opt.TryGetValue("shot", out var shot)) File.WriteAllBytes(shot, Png.Encode(core.Frame, core.Width, core.Height));
if (opt.TryGetValue("savestate", out var ss) && core.SaveState() is { } sb) { File.WriteAllBytes(ss, sb); Console.WriteLine($"état {sb.Length} octets"); }
if (opt.TryGetValue("dumpram", out var dr)) foreach (var reg in core.Regions) File.WriteAllBytes($"{dr}.{reg.Start:X8}.bin", core.Bytes(reg.Start, reg.Length)!);
Console.WriteLine("maps fin: " + string.Join(" ", core.DescribeMaps()));
Console.WriteLine("empreinte RAM: " + string.Join(" ", core.Regions.Select(r => Crc32.Of(core.Bytes(r.Start, r.Length)!).ToString("X8"))));
return 0;
