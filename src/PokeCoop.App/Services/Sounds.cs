using System.IO;
using System.Media;
namespace PokeCoop.App.Services;

/// <summary>Petits bips de menu, calculés au démarrage.</summary>
public static class Sounds
{
    static readonly SoundPlayer Tick = Make((880, 18), (1320, 26)), Ding = Make((988, 60), (1319, 110));
    static SoundPlayer Make(params (int Hz, int Ms)[] notes)
    {
        const int rate = 22050; var pcm = new List<short>();
        foreach (var (hz, ms) in notes) { int n = rate * ms / 1000; for (int i = 0; i < n; i++) pcm.Add((short)((i * hz * 2 / rate % 2 == 0 ? 1 : -1) * 1500 * (1 - (double)i / n))); }
        var ms2 = new MemoryStream(); using (var w = new BinaryWriter(ms2, System.Text.Encoding.ASCII, true))
        { w.Write("RIFF"u8); w.Write(36 + pcm.Count * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(pcm.Count * 2); foreach (var s in pcm) w.Write(s); }
        ms2.Position = 0; var p = new SoundPlayer(ms2); p.Load(); return p;
    }
    static void Play(SoundPlayer p) { if (AppState.Settings.MenuSounds && AppState.Settings.Volume > 0) try { p.Play(); } catch (Exception e) when (e is InvalidOperationException or FileNotFoundException) { } }
    public static void Click() => Play(Tick);
    public static void Alert() => Play(Ding);
}
