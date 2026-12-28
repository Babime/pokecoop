using PokeCoop.Core.Emulation;
using Xunit;
using Xunit.Abstractions;
namespace PokeCoop.Tests;

/// <summary>Partie partagée : même état, mêmes touches, même heure → même mémoire. Demande des ROM personnelles et le dossier « moteurs ».</summary>
public sealed class DeterminismTests(ITestOutputHelper o) : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("pokecoop-det").FullName;
    public void Dispose() { try { Directory.Delete(_d, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    static string? Roms => Environment.GetEnvironmentVariable("POKECOOP_TEST_ROMS"); static string? Cores => Environment.GetEnvironmentVariable("POKECOOP_TEST_CORES");

    LibretroCore Start(string id, string rom, string tag)
    {
        var info = CoreCatalog.All.First(c => c.Id == id); var dir = Path.Combine(_d, tag); Directory.CreateDirectory(dir);
        var dll = Path.Combine(dir, info.FileName); File.Copy(Path.Combine(Cores!, info.FileName), dll, true); // une DLL = une instance
        var c = new LibretroCore(info, dll, Path.Combine(dir, "sys"), Path.Combine(dir, "sav")); c.Load(rom, info.Systems[0]); c.Run(default); return c;
    }
    /// <summary>Un PC qui dessine tout et un PC qui saute des images restent sur la même partie.</summary>
    [Fact] public void Sauter_le_dessin_ne_change_pas_la_partie()
    {
        const string rom = "plat.nds"; var info = CoreCatalog.Get("desmume"); if (Roms == null || Cores == null || !File.Exists(Path.Combine(Roms, rom))) { o.WriteLine("ignoré : ROM absentes"); return; }
        using var a = Start(info.Id, Path.Combine(Roms, rom), "a"); using var b = Start(info.Id, Path.Combine(Roms, rom), "b");
        for (int i = 0; i < 400; i++) a.Run(default); var s = a.SaveState()!; a.Clock = b.Clock = 1.7e9; Assert.True(a.LoadState(s)); Assert.True(b.LoadState(s));
        var r = new Random(5); int drawn = 0;
        for (int f = 0; f < 1800; f++)
        {
            // L'accéléré s'allume et s'éteint en route.
            if (f % 300 == 0) b.SetOption(info.SkipOption!, f / 300 % 2 == 0 ? "1" : "0"); var k = new InputState(r.Next(12) == 0 ? PadButtons.A : default); a.Run(k); b.Run(k); Assert.True(a.Drew); if (b.Drew) drawn++;
            if (f % 60 == 59) Assert.True(Ram(a).Zip(Ram(b)).All(p => p.First.AsSpan().SequenceEqual(p.Second)), $"mémoire différente à l'image {f}");
        }
        Assert.InRange(drawn, 1300, 1400);
    }
    static List<byte[]> Ram(LibretroCore c) => c.Regions.Select(r => c.Bytes(r.Start, r.Length)!).ToList();

    [Theory, InlineData("desmume", "plat.nds", 0.0), InlineData("mgba", "rr.gba", 0.0), InlineData("desmume", "plat.nds", 5000.0)]
    public void Memes_touches_meme_memoire(string id, string rom, double shift)
    {
        if (Roms == null || Cores == null || !File.Exists(Path.Combine(Roms, rom))) { o.WriteLine("ignoré : ROM absentes"); return; }
        using var a = Start(id, Path.Combine(Roms, rom), "a"); using var b = Start(id, Path.Combine(Roms, rom), "b");
        var st = Path.Combine(Roms, rom + ".state"); var s = File.Exists(st) ? File.ReadAllBytes(st) : null; if (s == null) { for (int i = 0; i < 400; i++) a.Run(default); s = a.SaveState()!; }
        a.Clock = 1.7e9; b.Clock = 1.7e9 + shift; Assert.True(a.LoadState(s)); Assert.True(b.LoadState(s));
        var r = new Random(5); InputState k = default; PadButtons[] keys = [0, PadButtons.Up, PadButtons.Down, PadButtons.Left, PadButtons.Right, PadButtons.A, PadButtons.B, PadButtons.B]; int bad = -1, bytes = 0;
        for (int f = 60; f <= 2400 && bad < 0; f += 60)
        {
            var pads = Enumerable.Range(0, 60).Select(i => i % 12 == 0 ? k = new(keys[r.Next(keys.Length)]) : k).ToArray();
            Parallel.Invoke(() => { foreach (var p in pads) a.Run(p); }, () => { foreach (var p in pads) b.Run(p); });
            bytes = Ram(a).Zip(Ram(b)).Sum(p => { int n = 0; for (int i = 0; i < p.First.Length; i++) if (p.First[i] != p.Second[i]) n++; return n; }); if (bytes > 0) bad = f;
        }
        o.WriteLine($"{id} {rom} décalage {shift} s : " + (bad < 0 ? "identique sur 2400 images" : $"{bytes} octets différents à l'image {bad}"));
        if (shift == 0) Assert.Equal(-1, bad); else Assert.NotEqual(-1, bad);
    }
}
