using System.Net; using System.Net.Sockets;
using PokeCoop.Core.Emulation; using PokeCoop.Core.Net; using PokeCoop.Core.Pokemon; using PokeCoop.Core.Roms; using PokeCoop.Core.Storage;

/// <summary>Deux joueurs dans le même processus (copies de la DLL), reliés par le vrai relais et un proxy qui ajoute de la latence.</summary>
static class NetLab
{
    public sealed record Player(EmulatorHost Host, RoomClient Room, CoopSession Session);

    static int DelayProxy(int target, int ms)
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        _ = Task.Run(async () => { while (true) { var a = await l.AcceptTcpClientAsync(); var b = new TcpClient(); await b.ConnectAsync(IPAddress.Loopback, target); a.NoDelay = b.NoDelay = true; _ = Pipe(a, b, ms); _ = Pipe(b, a, ms); } });
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }
    static async Task Pipe(TcpClient a, TcpClient b, int ms)
    {
        var q = System.Threading.Channels.Channel.CreateUnbounded<(long, byte[])>();
        _ = Task.Run(async () => { try { await foreach (var (t, d) in q.Reader.ReadAllAsync()) { var w = t - Environment.TickCount64; if (w > 0) await Task.Delay((int)w); await b.GetStream().WriteAsync(d); } } catch { } b.Close(); });
        try { var buf = new byte[65536]; int n; while ((n = await a.GetStream().ReadAsync(buf)) > 0) q.Writer.TryWrite((Environment.TickCount64 + ms, buf[..n])); } catch { }
        q.Writer.TryComplete();
    }

    public static async Task<int> Run(string mode, string coreId, string rom, Dictionary<string, string> o, string cores, GameTrackerFactory? tracker = null)
    {
        int ms = int.Parse(o.GetValueOrDefault("ms") ?? "40"), secs = int.Parse(o.GetValueOrDefault("secs") ?? "15"), count = int.Parse(o.GetValueOrDefault("players") ?? "2");
        var work = Path.GetFullPath(o.GetValueOrDefault("work") ?? "netlab"); if (Directory.Exists(work)) Directory.Delete(work, true); Directory.CreateDirectory(work);
        var id = RomFile.Identify(rom); await using var relay = new RelayServer(IPAddress.Loopback, 0); int port = int.Parse(o.GetValueOrDefault("port") ?? relay.Port.ToString()); // --port et --cle : un autre relais local, par exemple celui de Cloudflare
        var info = new RoomInfo("Test", mode == "shared" ? RoomMode.SharedGame : RoomMode.SharedWorld, RoomAccess.Public, id.Title, id.GameCode, id.Sha1, id.System.ToString(), RandomizerPlan.Off, new());
        var ps = new List<Player>(); var ci = CoreCatalog.Get(coreId); var savs = (o.GetValueOrDefault("sav") ?? "").Split(',');
        for (int i = 0; i < count; i++)
        {
            var dir = Path.Combine(work, "j" + i); Directory.CreateDirectory(dir); var dll = Path.Combine(dir, ci.FileName); File.Copy(Path.Combine(cores, ci.FileName), dll);
            var store = new SaveStore(Path.Combine(dir, "sav")); var sv = savs[Math.Min(i, savs.Length - 1)]; if (sv != "") { Directory.CreateDirectory(store.Directory); File.Copy(sv, store.SavPath); }
            var opts = o.TryGetValue("opt", out var op) ? op.Split(',').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]) : null;
            var host = new EmulatorHost(new(ci, dll, Path.GetFullPath(rom), id.System, store, dir, CoreOptions: opts), null) { };
            var uri = new Uri($"ws://127.0.0.1:{(i == 0 ? port : DelayProxy(port, ms))}/ws");
            var room = i == 0 ? await RoomClient.CreateAsync(uri, info, "p0", "Hote", default, o.GetValueOrDefault("cle")) : await RoomClient.JoinAsync(uri, ps[0].Room.Room, "p" + i, "Ami" + i);
            var ses = new CoopSession(host, room, tracker?.Invoke(null!, id), null, id.Sha1); int k = i; ses.Notice += n => Console.WriteLine($"  [j{k}] {n.Text}"); ps.Add(new(host, room, ses));
        }
        var rnd = new Random(1); var held = new PadButtons[count];
        for (int i = 0; i < count; i++) { int k = i; ps[k].Host.Input = () => new(held[k]); }
        PadButtons[] keys = [PadButtons.A, PadButtons.Up, PadButtons.Down, PadButtons.Left, PadButtons.Right, PadButtons.B, PadButtons.Start, PadButtons.None];
        await Task.Delay(1000);
        if (mode == "link") { ps[0].Session.Link!.Connect(ps.Select(p => p.Room.Me).ToArray()); }
        if (o.ContainsKey("speed")) foreach (var p in ps) { p.Host.Speed = double.Parse(o["speed"]); if (p.Session.Shared != null) p.Session.Shared.RequestedSpeed = p.Host.Speed; }
        if (mode == "watch") ps[0].Session.Watch(ps[1].Room.Me);
        long watched = 0; ps[0].Session.WatchUpdated += () => watched++;
        var hub = new Uri($"ws://127.0.0.1:{port}/ws"); await Task.Delay(o.ContainsKey("cle") ? 5000 : 0); var used = o.ContainsKey("cle") ? await RoomClient.UsageAsync(hub) : null; var began = Environment.TickCount64;
        var end = Environment.TickCount64 + secs * 1000; int step = 0;
        while (Environment.TickCount64 < end)
        {
            for (int i = 0; i < count; i++) held[i] = keys[rnd.Next(keys.Length)];
            await Task.Delay(130);
            if (++step % 30 == 0) Console.WriteLine(string.Join(" | ", ps.Select(p => $"{p.Host.MeasuredFps:F0} fps {p.Host.FrameMs:F1} ms rtt {p.Room.LatencyMs}" + (p.Session.Shared is { } s ? $" délai {s.Delay} resync {s.Resyncs} {s.Status}" : "") + (p.Session.Link is { Active: true } l ? $" câble {l.PacketsSent}/{l.PacketsReceived}" : ""))) + (watched > 0 ? $" ; images reçues {watched}" : ""));
        }
        if (used != null) { var u = (await RoomClient.UsageAsync(hub))!; Console.WriteLine($"relais : {u.Used - used.Used} requêtes en {(Environment.TickCount64 - began) / 1000.0:F0} s, soit {(u.Used - used.Used - 2) * 3600000.0 / (Environment.TickCount64 - began):F0} par heure"); }
        if (mode == "drop") { }
        for (int i = 0; i < count; i++) { long v = -1; int[] b = []; ps[i].Host.TryCopyFrame(ref v, ref b, out var w, out var h); File.WriteAllBytes(Path.Combine(work, $"j{i}.png"), Png.Encode(b, w, h)); }
        if (mode == "watch") File.WriteAllBytes(Path.Combine(work, "vu.png"), Png.Encode(ps[0].Session.WatchFrame.Pixels, ps[0].Session.WatchFrame.Width, ps[0].Session.WatchFrame.Height));
        foreach (var p in ps) { p.Session.Dispose(); p.Host.Dispose(); await p.Room.DisposeAsync(); }
        Console.WriteLine("fin propre"); return 0;
    }
}
