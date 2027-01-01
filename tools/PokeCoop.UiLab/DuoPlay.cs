using System.Net;
using System.Net.Sockets;
using PokeCoop.App.Services;
using PokeCoop.App.Views;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon.Duo;

/// <summary>Combat à deux dans la vraie application : relais avec latence, salon, puis un joueur au hasard de chaque côté.</summary>
static class DuoPlay
{
    static RelayServer? _relay; static volatile bool _dead;
    /// <summary>serve:port|ms — relais local, derrière un tuyau qui retarde chaque sens de ms.</summary>
    public static void Serve(int port, int ms)
    {
        _relay = new RelayServer(IPAddress.Loopback, 0, true); var l = new TcpListener(IPAddress.Loopback, port); l.Start(); int target = _relay.Port;
        _ = Task.Run(async () => { while (true) { var a = await l.AcceptTcpClientAsync(); var b = new TcpClient(); await b.ConnectAsync(IPAddress.Loopback, target); a.NoDelay = b.NoDelay = true; _ = Pipe(a, b, ms); _ = Pipe(b, a, ms); } });
    }
    static async Task Pipe(TcpClient a, TcpClient b, int ms)
    {
        var q = System.Threading.Channels.Channel.CreateUnbounded<(long, byte[])>();
        _ = Task.Run(async () => { try { await foreach (var (t, d) in q.Reader.ReadAllAsync()) { var w = t - Environment.TickCount64; if (w > 0) await Task.Delay((int)w); await b.GetStream().WriteAsync(d); } } catch { } b.Close(); });
        try { var buf = new byte[65536]; int n; while ((n = await a.GetStream().ReadAsync(buf)) > 0) if (!_dead) q.Writer.TryWrite((Environment.TickCount64 + ms, buf[..n])); } catch { }
        q.Writer.TryComplete();
    }
    public static void Cut(bool on) => _dead = on;

    public static async Task<PlaySession> Host(string game, RoomMode mode = RoomMode.SharedWorld, ChallengeRules? rules = null)
    {
        var g = AppState.Library.First(x => x.Title.Contains(game, StringComparison.OrdinalIgnoreCase)); var s = await PlaySession.Hosted(g, g, new("Essai", mode, RoomAccess.Invite, HostAccess.Relay, RandomizerPlan.Off, rules ?? new()), new Progress<string>(), new Progress<double>(), default); MainWindow.Current.StartPlay(s); return s;
    }

    static readonly Dictionary<string, object> _kept = [];
    static readonly SemaphoreSlim _one = new(1);
    /// <summary>play:graine|secondes — appuie au hasard jusqu'à la fin du combat, puis dit ce qui a changé.</summary>
    public static async Task Play(PlaySession s, int seed, int seconds, Action<string>? shot = null)
    {
        var h = s.Host; var before = await h.Do(Look); var rnd = new Random(seed); uint cb2 = 0; DuoPhase phase = 0; bool ready = false, seen = false, solo = false; long f = 0, start = 0, end = 0; int quiet = 0; PadButtons key = 0; var role = DuoRole.None; bool slot = false, slotTried = false; var old = h.Input; double fast = 0;
        void Frame(LibretroCore c, int[] _) { cb2 = c.U32(0x030022C4) & ~1u; phase = DuoMailbox.State(c); ready = DuoMailbox.Ready(c); if (DuoMailbox.Role(c) != 0) role = DuoMailbox.Role(c); if (!seen && phase == DuoPhase.Free && cb2 == 0x08038420) { seen = solo = true; start = Environment.TickCount64; } if (phase == DuoPhase.Battle && !seen) { seen = true; start = Environment.TickCount64; } if (seen) { if (phase == DuoPhase.Battle && Environment.TickCount64 - start > 3000) fast = Math.Max(fast, h.MeasuredFps); if (phase == DuoPhase.Free && ready) { if (++quiet == 1) end = Environment.TickCount64; } else quiet = 0; } }
        h.FrameDone += Frame; h.Input = () =>
        {
            f++; bool fight = cb2 == 0x08038420; if (phase == DuoPhase.Free && !fight) return seen && !ready && f % 16 < 4 ? new(PadButtons.B) : default;
            if (f % 12 == 0) { int r = rnd.Next(100); key = cb2 == DuoLab.PartyMenu ? r < 40 ? PadButtons.A : r < 58 ? PadButtons.Down : r < 72 ? PadButtons.Right : PadButtons.B : !fight && r < 50 ? PadButtons.B : r < 70 ? PadButtons.A : r < 73 ? PadButtons.B : r < 77 ? PadButtons.Down : r < 81 ? PadButtons.Right : r < 91 ? PadButtons.Up : PadButtons.Left; } return f % 12 < 4 ? new(key) : default;
        };
        var limit = Environment.TickCount64 + seconds * 1000L; int k = 0; while (quiet < 60 && Environment.TickCount64 < limit) { await Task.Delay(250); if (seen && phase == DuoPhase.Battle && !slotTried) { slotTried = true; h.Speed = 4; slot = await h.SaveSlot(7) | await h.LoadSlot(7); } if (seen && phase == DuoPhase.Battle && ++k % 24 == 4) shot?.Invoke($"combat{k / 24:D2}"); }
        h.Speed = 1; h.FrameDone -= Frame; h.Input = old; var after = await h.Do(Look); int won = await h.Do(c => (int)c.U8(DuoMailbox.At + 15)); string me = AppState.Settings.PlayerName; var bad = new List<string>();
        if (!seen) bad.Add("pas de combat"); if (quiet < 60) bad.Add("pas revenu sur la carte"); if (slot) bad.Add("état rapide accepté pendant le combat"); if (fast > 75) bad.Add($"trop rapide ({fast:0})");
        for (int i = 0; i < 6; i++) { if (!Healthy(after.Team[i])) bad.Add($"Pokémon {i} abîmé"); if (!after.Team[i].AsSpan(0, 8).SequenceEqual(before.Team[i].AsSpan(0, 8))) bad.Add($"Pokémon {i} déplacé"); }
        Console.WriteLine($"[{me}] {(solo ? "SOLO" : $"rôle {role}, issue {won}")}, {(end - start) / 1000.0:0} s, {fast:0} images/s, ping {s.Room?.LatencyMs}, argent {(int)(after.Money - before.Money)}, PV {string.Join(" ", after.Team.Select(m => $"{m[0x54]}:{BitConverter.ToUInt16(m, 0x56)}"))}{(bad.Count > 0 ? "  RATÉ " + string.Join(", ", bad) : "  BON")}");
    }
    /// <summary>play5:graine|secondes — la même chose pour Noir 2, d'après ce que l'application suit elle-même.</summary>
    public static async Task Play5(PlaySession s, int seed, int seconds, Action<string>? shot = null)
    {
        var h = s.Host; var before = s.Coop.Snapshot!; var auto = Duo5Player.Player(seed, 0); DuoPhase phase = 0; var role = DuoRole.None; bool ready = false, seen = false; int quiet = 0, k = 0; var old = h.Input; var kinds = new HashSet<string>(); double slow = 99, fast = 0; bool slotTried = false, slot = false;
        void Frame(LibretroCore c, int[] _)
        {
            if (!DuoRam.Present(c)) return; phase = DuoRam.State(c); ready = DuoRam.Ready(c); if (DuoRam.Role(c) != 0) role = DuoRam.Role(c); if (phase == DuoPhase.Battle) seen = true; quiet = seen && ready ? quiet + 1 : 0;
            if (s.Coop.Snapshot?.Battle is { } b) { seen = true; lock (kinds) kinds.Add($"{b.Kind}{(b.IsDouble ? " à deux" : "")} {b.Result} {string.Join("+", b.Foes.Select(x => x.SpeciesName))}"); }
        }
        h.FrameDone += Frame; h.Input = () => auto(phase, ready); var t0 = Environment.TickCount64; var limit = t0 + seconds * 1000L;
        while (quiet < 90 && Environment.TickCount64 < limit)
        {
            await Task.Delay(250); if (seen && phase == DuoPhase.Battle) { if (!slotTried) { slotTried = true; h.Speed = 4; slot = await h.SaveSlot(7) | await h.LoadSlot(7); } if (++k % 60 == 8) shot?.Invoke($"combat{k / 60:D2}"); if (k > 40) { slow = Math.Min(slow, h.MeasuredFps); fast = Math.Max(fast, h.MeasuredFps); } }
        }
        h.Speed = 1; h.FrameDone -= Frame; h.Input = old; await Task.Delay(500); var after = s.Coop.Snapshot!; int won = await h.Do(c => (int)c.U8(DuoRam.At(c) + 15)); var bad = new List<string>();
        if (!seen) bad.Add("pas de combat"); if (quiet < 90) bad.Add("pas revenu sur la carte"); if (slot) bad.Add("état rapide accepté pendant le combat"); if (fast > 75) bad.Add("trop rapide"); if (!after.Party.Select(p => p.Key).SequenceEqual(before.Party.Select(p => p.Key))) bad.Add("équipe changée");
        Console.WriteLine($"[{AppState.Settings.PlayerName}] rôle {role}, issue {won}, {(Environment.TickCount64 - t0) / 1000} s, {slow:0}-{fast:0} images/s, ping {s.Room?.LatencyMs}, argent {after.Money - before.Money}, équipe {string.Join(" ", after.Party.Select(p => $"{p.SpeciesName} {p.Level} {p.Hp}/{p.MaxHp}"))}{(bad.Count > 0 ? "  RATÉ " + string.Join(", ", bad) : "  BON")}");
        lock (kinds) foreach (var x in kinds) Console.WriteLine($"    [{AppState.Settings.PlayerName}] suivi : {x}");
    }
    static (byte[][] Team, uint Money) Look(LibretroCore c) => ([.. Enumerable.Range(0, 6).Select(i => c.Bytes(0x020244EC + (uint)i * 100, 100)!)], DuoLab.Money(c));
    static bool Healthy(byte[] m) => DuoLab.Healthy(m);
}
