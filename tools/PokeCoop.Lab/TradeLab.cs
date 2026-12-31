using System.Buffers.Binary; using System.Collections.Concurrent; using System.Net; using System.Net.Sockets; using System.Runtime.CompilerServices; using System.Runtime.Loader; using System.Text;
using PokeCoop.Core.Emulation; using PokeCoop.Core.Net; using PokeCoop.Core.Roms; using PokeCoop.Core.Storage;

/// <summary>
/// Vrai échange (ou combat) entre deux consoles gpSP reliées par LinkCable et le relais, avec latence.
/// usage : lab trade &lt;rom.gba BPRE&gt; --sav partie.sav --cores dossier [--work d] [--ms 40] [--opt gpsp_serial=...] [--scenario trade|battle|jeu] [--duel] [--sansfil] [--panne "1=stall 3000;2=third"] [--live fichier]
/// Fabrique deux copies de la sauvegarde : 2 Pokémon chacun, à l'étage du Centre Pokémon de Jadielle.
/// </summary>
public static class TradeLab
{
    /// <summary>Prend la main quand la commande est « trade ». Le banc tourne dans une seconde copie de l'assemblage :
    /// ses fils auraient sinon à attendre la fin de cet initialiseur, qui les attend.</summary>
    [ModuleInitializer]
    internal static void Hook()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (a.Length == 0 || a[0] != "trade" || AppContext.TryGetSwitch("PokeCoop.TradeLab", out _)) return;
        AppContext.SetSwitch("PokeCoop.TradeLab", true); Console.OutputEncoding = Encoding.UTF8;
        var me = new AssemblyLoadContext("trade").LoadFromAssemblyPath(typeof(TradeLab).Assembly.Location).GetType(nameof(TradeLab))!;
        int code; try { code = ((Task<int>)me.GetMethod(nameof(Run))!.Invoke(null, [a[1..]])!).GetAwaiter().GetResult(); } catch (Exception e) { Console.WriteLine(e); code = 2; }
        Environment.Exit(code);
    }

    // ---- Sauvegarde de départ -----------------------------------------------------------------------------

    internal sealed record Mon(ushort Species, string Name, uint Pid, ushort[] Moves, int Hp = 50);
    const uint Party = 0x02024284, PartyCount = 0x02024029, Main = 0x030030F0, Sb1 = 0x03005008;
    static byte[] Text(string s, int n) { var b = new byte[n]; b.AsSpan().Fill(0xFF); for (int i = 0; i < Math.Min(s.Length, n); i++) b[i] = s[i] switch { ' ' => 0, >= '0' and <= '9' and var c => (byte)(0xA1 + c - '0'), >= 'a' and var c => (byte)(0xD5 + c - 'a'), var c => (byte)(0xBB + c - 'A') }; return b; }
    static string Text(ReadOnlySpan<byte> b) { var s = new StringBuilder(); foreach (var c in b) { if (c == 0xFF) break; s.Append(c switch { 0 => ' ', >= 0xA1 and <= 0xAA => (char)('0' + c - 0xA1), >= 0xBB and <= 0xD4 => (char)('A' + c - 0xBB), >= 0xD5 and <= 0xEE => (char)('a' + c - 0xD5), _ => '?' }); } return s.ToString(); }

    /// <summary>Format CFRU : blocs en clair, dans l'ordre, somme de contrôle à zéro.</summary>
    static byte[] Build(Mon m, uint tid, string ot)
    {
        var b = new byte[100]; void W2(int o, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o), (ushort)v); void W4(int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(o), v);
        W4(0, m.Pid); W4(4, tid); Text(m.Name, 10).CopyTo(b, 8); b[0x12] = 2; b[0x13] = 2; Text(ot, 7).CopyTo(b, 0x14);
        W2(0x20, m.Species); W4(0x24, 8000); b[0x29] = 70; b[0x2A] = 4;
        for (int i = 0; i < m.Moves.Length; i++) { W2(0x2C + i * 2, m.Moves[i]); b[0x34 + i] = 30; }
        b[0x45] = 88; W2(0x46, 5 | 4 << 7 | 4 << 11); W4(0x48, 0x14A5294A); b[0x54] = 20; b[0x55] = 0xFF;
        W2(0x56, m.Hp); W2(0x58, 50); for (int o = 0x5A; o < 0x64; o += 2) W2(o, 30); return b;
    }

    internal static byte[] Prepare(byte[] sav, string name, uint tid, Mon[] team, (byte G, byte N, short X, short Y) at)
    {
        var d = sav.ToArray(); uint R4(int o) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o)); ushort R2(int o) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o));
        var good = Enumerable.Range(0, 28).Where(s => R4(s * 4096 + 0xFF8) == 0x08012025).ToArray(); if (good.Length == 0) throw new InvalidDataException("sauvegarde vide");
        var last = good.Max(s => R4(s * 4096 + 0xFFC)); int Sector(int id) => good.First(s => R4(s * 4096 + 0xFFC) == last && R2(s * 4096 + 0xFF4) == id) * 4096;
        ushort Sum(int o) { uint a = 0; for (int i = 0; i < 0xFF0; i += 4) a += R4(o + i); return (ushort)(a + (a >> 16)); }
        int s2 = Sector(0), s1 = Sector(1); if (Sum(s1) != R2(s1 + 0xFF6) || Sum(s2) != R2(s2 + 0xFF6)) throw new InvalidDataException("somme de contrôle inattendue");
        Text(name, 8).CopyTo(d, s2); d[s2 + 9] |= 1; BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(s2 + 0xA), tid);           // reprise à continueGameWarp
        d[s1 + 0xC] = at.G; d[s1 + 0xD] = at.N; d[s1 + 0xE] = 0xFF; BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(s1 + 0x10), at.X); BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(s1 + 0x12), at.Y);
        d[s1 + 0x34] = (byte)team.Length; for (int i = 0; i < team.Length; i++) Build(team[i], tid, name).CopyTo(d, s1 + 0x38 + i * 100);
        d[s1 + 0xEE0 + (0x828 >> 3)] |= 3;                                                                                      // équipe et Pokédex obtenus
        foreach (var o in new[] { s1, s2 }) BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(o + 0xFF6), Sum(o)); return d;
    }

    // ---- Scénarios ------------------------------------------------------------------------------------------

    // Le mode « Minimal Grinding » de Radical Red cache les hôtesses du Club Câble (drapeau 0x1032) : on l'efface dans la copie.
    const string Boot = """
        ab speed 5; wait 180; ab Start 6 40 6; ab A 6 40 4; ab until map 5.5; ab until cb2 080565B4; wait 60; ab poke 0203B25A 00
        ab goto 6 5; ab goto 10 5; ab goto 10 4 y; ab Up 4 14; ab sync; ab speed 1; ab trace; connect; wait 60; party
        """;
    // Câble : le joueur 1 (a) confirme quand les deux consoles se voient.
    static string EnterCable(bool battle) => $"""
        ab A 6 150 2; {(battle ? "ab Down 6 30; ab A 6 150 2" : "ab A 6 150")}; ab A 6 150; ab A 6 90; ab sync; ab until link 2; wait 120; a A 6 60 4
        ab until map {(battle ? "0.0" : "0.1")}; ab until cb2 080565B4; wait 90; shot 1-salle
        """;
    // Sans fil : le joueur 2 (b) dirige le groupe, le joueur 1 le rejoint.
    static string EnterWireless(bool battle) => $"""
        ab A 6 150 3; {(battle ? "ab Down 6 30; ab A 6 150 2" : "ab A 6 150 2")}; ab A 6 150; ab A 6 90; ab sync; wait 240; ab A 6 150 2; ab sync
        b Down 6 20; b A 6 60; b sync; wait 240; a A 6 60; a sync; wait 240; a A 6 60; a sync; wait 200; b A 6 60; b sync; wait 240; b A 6 60
        ab until map {(battle ? "0.0" : "0.1")} 1500; ab until cb2 080565B4; wait 90; shot 1-salle
        """;
    const string Trade = """
        #0; sit 4 7 5; ab until cb2 0804D638; wait 60; shot 2-equipes; #1
        ab A 6 40; ab Down 6 20; ab A 6 60; ab sync; wait 200; shot 3-accord; ab A 6 40; ab sync; ab until cb2 08053D84; #2; wait 600; shot 4-animation
        a until peek 02024284 9D785634 2400; b until peek 02024284 79563412 900; #3; ab until cb2 0804D638 1800; wait 60; shot 5-apres; party; expect trade
        ab Down 6 30; ab A 6 60 2; ab sync; ab until cb2 080565B4; wait 200
        """;
    const string Battle = """
        #0; sit 3 10 5; ab until cb2 08011100 1200; wait 500; shot 2-defi; #1; ab btrace; fight; shot 3-fin; party; ab until cb2 080565B4 1800; wait 200; expect battle
        """;
    // Câble branché pendant une partie normale : l'un attend au Club Câble puis renonce, l'autre se promène et ouvre ses menus.
    const string Play = """
        a A 6 150 5; a A 6 90; a wait 200; b roam 900; info; shot 1-attente; a B 6 60 3; a sync; ab roam 1500; info; shot 2-libre; expect calm
        """;
    const string Leave = "stand; ab Down 16 30 2; ab sync; wait 60; ab A 6 60 4; ab until map 5.5; ab until cb2 080565B4; wait 100; shot 6-sortie; info";

    // ---- Relais avec latence ---------------------------------------------------------------------------------

    static long _stallUntil;
    static int DelayProxy(int target, int ms)
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        _ = Task.Run(async () => { while (true) { var a = await l.AcceptTcpClientAsync(); var b = new TcpClient(); await b.ConnectAsync(IPAddress.Loopback, target); a.NoDelay = b.NoDelay = true; _ = Pipe(a, b, ms); _ = Pipe(b, a, ms); } });
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }
    static async Task Pipe(TcpClient a, TcpClient b, int ms)
    {
        var q = System.Threading.Channels.Channel.CreateUnbounded<(long, byte[])>();
        _ = Task.Run(async () => { try { await foreach (var (t, d) in q.Reader.ReadAllAsync()) { var w = Math.Max(t, Volatile.Read(ref _stallUntil)) - Environment.TickCount64; if (w > 0) await Task.Delay((int)w); await b.GetStream().WriteAsync(d); } } catch { } b.Close(); });
        try { var buf = new byte[65536]; int n; while ((n = await a.GetStream().ReadAsync(buf)) > 0) q.Writer.TryWrite((Environment.TickCount64 + ms, buf[..n])); } catch { }
        q.Writer.TryComplete();
    }

    // ---- Joueurs et script ------------------------------------------------------------------------------------

    sealed class Player(string tag, EmulatorHost host, RoomClient room, CoopSession ses)
    {
        public readonly string Tag = tag; public readonly EmulatorHost Host = host; public readonly RoomClient Room = room; public readonly CoopSession Session = ses;
        public readonly ConcurrentQueue<(PadButtons Key, int Frames)> Keys = new(); (PadButtons Key, int Left) _cur;
        public InputState Next() { if (_cur.Left <= 0) { if (!Keys.TryDequeue(out var k)) return default; _cur = k; } _cur.Left--; return new(_cur.Key); }
        public bool Traced;
        public bool Idle => Keys.IsEmpty && _cur.Left <= 0;
        public Task<byte[]> Peek(uint a, int n) => Host.Do(c => c.Bytes(a, n) ?? []);
        public async Task<uint> U32(uint a) => BitConverter.ToUInt32(await Peek(a, 4));
    }
    static async Task<string[]> Team(Player p)
    {
        var n = (await p.Peek(PartyCount, 1))[0]; var b = await p.Peek(Party, 600);
        return Enumerable.Range(0, Math.Min((int)n, 6)).Select(i => b.AsSpan(i * 100, 100).ToArray()).Select(m => $"n°{BitConverter.ToUInt16(m, 0x20)} {Text(m.AsSpan(8, 10))} pid={BitConverter.ToUInt32(m):X8} DO={Text(m.AsSpan(0x14, 7))}/{BitConverter.ToUInt32(m, 4):X8} N{m[0x54]} {BitConverter.ToUInt16(m, 0x56)}/{BitConverter.ToUInt16(m, 0x58)} PV").ToArray();
    }

    public static async Task<int> Run(string[] args)
    {
        var o = new Dictionary<string, string>(); var pos = new List<string>();
        for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : ""; else pos.Add(args[i]);
        if (o.ContainsKey("log")) LibretroCore.Log = Console.WriteLine;
        var rom = Path.GetFullPath(pos[0]); var cores = Path.GetFullPath(o.GetValueOrDefault("cores") ?? Environment.GetEnvironmentVariable("POKECOOP_CORES") ?? "cores"); int ms = int.Parse(o.GetValueOrDefault("ms") ?? "40");
        var work = Path.GetFullPath(o.GetValueOrDefault("work") ?? "tradelab"); if (Directory.Exists(work)) Directory.Delete(work, true); Directory.CreateDirectory(work);
        var sav = File.ReadAllBytes(o["sav"]); var at = ((byte)5, (byte)5, (short)8, (short)5); if (o.TryGetValue("at", out var ats) && ats.Split(',') is var q) at = (byte.Parse(q[0]), byte.Parse(q[1]), short.Parse(q[2]), short.Parse(q[3]));
        (string Name, uint Tid, Mon[] Team)[] who =
        [
            ("ANNA", 0x1111AAAA, [new(25, "PIKA A", 0x12345679, [84, 98, 45]), new(133, "EVOLI A", 0x2345678B, [33, 98, 28])]),
            ("BOB", 0x2222BBBB, [new(7, "CARA B", 0x3456789D, [33, 55, 39]), new(52, "MIAOU B", 0x456789AF, [10, 45, 44])]),
        ];
        if (o.ContainsKey("duel")) { who[0].Team = who[0].Team[..1]; who[1].Team = [who[1].Team[0] with { Hp = 5 }]; } // combat d'un seul tour
        var id = RomFile.Identify(rom); await using var relay = new RelayServer(IPAddress.Loopback, 0); var ci = CoreCatalog.Get("gpsp"); var opts = o.TryGetValue("opt", out var op) ? op.Split(',').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]) : null;
        var info = new RoomInfo("Échange", RoomMode.SharedWorld, RoomAccess.Public, id.Title, id.GameCode, id.Sha1, id.System.ToString(), RandomizerPlan.Off, new()); var ps = new List<Player>();
        for (int i = 0; i < 2; i++)
        {
            var dir = Path.Combine(work, i == 0 ? "a" : "b"); Directory.CreateDirectory(dir); var dll = Path.Combine(dir, ci.FileName); File.Copy(Path.Combine(cores, ci.FileName), dll);
            var store = new SaveStore(Path.Combine(dir, "sav")); Directory.CreateDirectory(store.Directory); File.WriteAllBytes(store.SavPath, Prepare(sav, who[i].Name, who[i].Tid, who[i].Team, at));
            var host = new EmulatorHost(new(ci, dll, rom, id.System, store, dir, CoreOptions: opts), null);
            var uri = new Uri($"ws://127.0.0.1:{(i == 0 ? relay.Port : DelayProxy(relay.Port, ms))}/ws");
            var room = i == 0 ? await RoomClient.CreateAsync(uri, info, "p0", who[i].Name) : await RoomClient.JoinAsync(uri, ps[0].Room.Room, "p1", who[i].Name);
            var p = new Player(i == 0 ? "a" : "b", host, room, new CoopSession(host, room, null, null, id.Sha1)); p.Session.Notice += n => Console.WriteLine($"  [{p.Tag}] {n.Text}"); host.Crashed += e => Console.WriteLine($"  [{p.Tag}] ARRÊT DU MOTEUR {e}"); host.Input = p.Next; ps.Add(p);
        }
        int code = 0; _third = () => RoomClient.JoinAsync(new Uri($"ws://127.0.0.1:{relay.Port}/ws"), ps[0].Room.Room, "p2", "CLEO");
        if (o.TryGetValue("live", out var live))
        {
            File.WriteAllText(live, ""); int done = 0; var end = Environment.TickCount64 + 1000 * int.Parse(o.GetValueOrDefault("secs") ?? "3000");
            while (Environment.TickCount64 < end)
            {
                string[] l; try { l = File.ReadAllText(live).Split('\n'); } catch (IOException) { await Task.Delay(30); continue; }
                if (l.Length - 1 <= done) { await Task.Delay(30); continue; }
                var c = l[done++].Trim(); if (c == "quit") break; try { await Exec(ps, c, work); } catch (Exception e) { Console.WriteLine("  ! " + e.Message); }
                Console.WriteLine("ok " + c);
            }
        }
        else
        {
            bool play = o.GetValueOrDefault("scenario") == "jeu", battle = o.GetValueOrDefault("scenario") == "battle", air = o.ContainsKey("sansfil"); var faults = (o.GetValueOrDefault("panne") ?? "").Split(';').Select(x => x.Split('=', 2)).Where(x => x.Length == 2).ToDictionary(x => "#" + x[0], x => x[1]);
            var text = play ? Boot + "\n" + Play : string.Join("\n", Boot, air ? EnterWireless(battle) : EnterCable(battle), battle ? Battle : Trade, Leave); var t0 = Environment.TickCount64; var steps = text.Split(';', '\n').Select(x => x.Trim()).Where(x => x != "").Select(x => faults.GetValueOrDefault(x, x));
            foreach (var c in steps)
                try { foreach (var x in c.Split('+')) await Exec(ps, x.Trim(), work); }
                catch (Exception e) { code = 1; await Exec(ps, "shot echec", work); Console.WriteLine($"ÉCHEC à « {c} » : {e.Message}"); await Exec(ps, "info", work); await Exec(ps, "ab peek 02022854 8", work); await Exec(ps, "party", work); break; }
            Console.WriteLine($"{(code == 0 ? "RÉUSSI" : "RATÉ")} en {(Environment.TickCount64 - t0) / 1000} s, câble {ps[0].Session.Link!.PacketsSent}/{ps[0].Session.Link!.PacketsReceived}");
        }
        foreach (var p in ps) { p.Session.Dispose(); p.Host.Dispose(); await p.Room.DisposeAsync(); }
        return code;
    }

    static async Task<(int G, int N, int X, int Y)> Where(Player p) { var s = await p.U32(Sb1); if (s >> 24 != 2) return (-1, -1, 0, 0); var c = await p.Peek(s, 6); return (c[4], c[5], BitConverter.ToInt16(c), BitConverter.ToInt16(c, 2)); }

    static Func<Task<RoomClient>> _third = null!;

    static async Task Exec(List<Player> all, string line, string work)
    {
        var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (w.Length == 0 || w[0][0] == '#') return;
        var ps = all; if (w[0] is "a" or "b" or "ab") { ps = all.Where(p => w[0].Contains(p.Tag)).ToList(); w = w[1..]; }
        int N(int i, int d) => w.Length > i ? int.Parse(w[i]) : d;
        switch (w[0])
        {
            case "wait": await Task.Delay(N(1, 60) * 1000 / 60); break;
            case "sync": while (ps.Any(p => !p.Idle)) await Task.Delay(10); break;
            case "speed": foreach (var p in ps) p.Host.Speed = double.Parse(w[1], System.Globalization.CultureInfo.InvariantCulture); break;
            case "connect": all[0].Session.Link!.Connect(all.Select(p => p.Room.Me).ToArray()); break;
            case "disconnect": all[0].Session.Link!.Disconnect(); break;
            case "slot": foreach (var p in ps) { bool ok = w[1] == "save" ? await p.Host.SaveSlot(N(2, 1)) : await p.Host.LoadSlot(N(2, 1)); Console.WriteLine($"  [{p.Tag}] {ok}"); } break;
            case "shot": foreach (var p in ps) { long v = -1; int[] b = []; p.Host.TryCopyFrame(ref v, ref b, out var x, out var y); File.WriteAllBytes(Path.Combine(work, $"{w[1]}-{p.Tag}.png"), Png.Encode(b, x, y)); } break;
            case "party": foreach (var p in ps) foreach (var m in await Team(p)) Console.WriteLine($"  [{p.Tag}] {m}"); break;
            case "peek": foreach (var p in ps) Console.WriteLine($"  [{p.Tag}] {Convert.ToHexString(await p.Peek(Convert.ToUInt32(w[1], 16), N(2, 16)))}"); break;
            case "poke": foreach (var p in ps) { var d = Convert.FromHexString(w[2]); var ad = Convert.ToUInt32(w[1], 16); await p.Host.Do(c => c.Write(ad, d)); } break;
            case "info":
                foreach (var p in ps) { var s = await p.U32(Sb1); var c = s >> 24 == 2 ? await p.Peek(s, 8) : new byte[8]; Console.WriteLine($"  [{p.Tag}] cb1={await p.U32(Main):X8} cb2={await p.U32(Main + 4):X8} carte {c[4]}.{c[5]} ({BitConverter.ToInt16(c)},{BitConverter.ToInt16(c, 2)}) {p.Host.MeasuredFps:F0} i/s rtt {p.Room.LatencyMs} câble {p.Session.Link?.Active} {p.Session.Link?.PacketsSent}/{p.Session.Link?.PacketsReceived}"); }
                break;
            case "goto":
                await Task.WhenAll(ps.Select(async p =>
                {
                    int tx = int.Parse(w[1]), ty = int.Parse(w[2]); for (int t = 0; t < 60; t++)
                    {
                        var (_, _, x, y) = await Where(p); if ((x, y) == (tx, ty)) return; bool vert = w.Length > 3 ? y != ty : x == tx;
                        p.Keys.Enqueue((vert ? ty < y ? PadButtons.Up : PadButtons.Down : tx < x ? PadButtons.Left : PadButtons.Right, 8)); p.Keys.Enqueue((PadButtons.None, N(4, 12))); while (!p.Idle) await Task.Delay(5);
                    }
                    throw new TimeoutException($"[{p.Tag}] n'atteint pas ({tx},{ty})");
                })); break;
            case "until": // until cb2 08056535 | map 0.1 | peek ADDR HEX | link N (joueurs vus) [images]
                {
                    int max = N(w[1] == "peek" ? 4 : 3, 900); var end = Environment.TickCount64 + max * 1000L / 60;
                    async Task<bool> Ok(Player p) => w[1] switch
                    {
                        "cb2" => (await p.U32(Main + 4) & ~1u) == (Convert.ToUInt32(w[2], 16) & ~1u), "map" => await Where(p) is var (g, n, _, _) && $"{g}.{n}" == w[2],
                        "peek" => Convert.ToHexString(await p.Peek(Convert.ToUInt32(w[2], 16), w[3].Length / 2)) == w[3], "link" => (await p.U32(0x03003F20) >> 2 & 7) == int.Parse(w[2]), _ => throw new ArgumentException(w[1]),
                    };
                    while (true) { bool all1 = true; foreach (var p in ps) all1 &= await Ok(p); if (all1) break; if (Environment.TickCount64 > end) throw new TimeoutException($"délai dépassé : {line}"); await Task.Delay(15); }
                }
                break;
            case "stall": Volatile.Write(ref _stallUntil, Environment.TickCount64 + N(1, 1000)); Console.WriteLine($"  coupure réseau de {N(1, 1000)} ms"); break;
            case "third": { var c = await _third(); c.Begin(); await Task.Delay(300); all[0].Session.Link!.Connect([all[0].Room.Me, all[1].Room.Me, c.Me]); Console.WriteLine("  un troisième joueur arrive"); break; }
            case "thirdleft" or "thirdquit": { var c = await _third(); c.Begin(); await Task.Delay(300); all[0].Session.Link!.Connect([all[0].Room.Me, all[1].Room.Me, c.Me]); await Task.Delay(1000); if (w[0] == "thirdleft") { all[0].Session.Link!.Connect([all[0].Room.Me, all[1].Room.Me]); await Task.Delay(1000); } await c.DisposeAsync(); Console.WriteLine("  un troisième joueur arrive puis repart"); break; }
            case "sit": // colonne du siège de gauche, de droite, ligne ; celui qui est à gauche va à gauche
                {
                    int l = N(1, 0), r = N(2, 0), y = N(3, 0); bool aLeft = (await Where(all[0])).X < (await Where(all[1])).X; var t = aLeft ? (l, r) : (r, l);
                    await Task.WhenAll(Exec(all, "ab Up 16 40", work), Exec(all, "ab sync", work)); await Task.WhenAll(Exec(all, $"a goto {t.Item1} 7 x 30", work), Exec(all, $"b goto {t.Item2} 7 x 30", work));
                    await Exec(all, $"ab Up 16 30 {7 - y}", work); break;
                }
            case "stand":
                {
                    bool aLeft = (await Where(all[0])).X < (await Where(all[1])).X; var (g, m, _, _) = await Where(all[0]); int l = m == 0 ? 6 : 5; await Exec(all, "ab Down 16 30 2", work); await Exec(all, "ab sync", work);
                    await Task.WhenAll(Exec(all, $"a goto {(aLeft ? l : l + 1)} 7 x 30", work), Exec(all, $"b goto {(aLeft ? l + 1 : l)} 7 x 30", work)); break;
                }
            case "fight":
                {
                    var end = Environment.TickCount64 + 400_000; bool[] over = [false, false]; long late = 0;
                    while (!over.All(x => x))
                    {
                        if (Environment.TickCount64 > end) throw new TimeoutException("combat trop long");
                        for (int i = 0; i < 2; i++)
                        {
                            var p = all[i]; var r = (await p.Peek(0x02023E8A, 1))[0]; if (r != 0 && !over[i]) { over[i] = true; await Exec(all, $"shot 3-issue-{p.Tag}", work); Console.WriteLine($"  [{p.Tag}] issue du combat : {r switch { 1 => "gagné", 2 => "perdu", 3 => "nul", _ => r.ToString() }}"); }
                            if (p.Idle) { if ((await p.U32(Main + 4) & ~1u) == 0x0811EBA0) { p.Keys.Enqueue((PadButtons.Right, 6)); p.Keys.Enqueue((PadButtons.None, 30)); } p.Keys.Enqueue((PadButtons.A, 6)); p.Keys.Enqueue((PadButtons.None, 40)); }
                        }
                        if (over[0] != over[1] && late == 0) late = Environment.TickCount64; // l'autre console doit conclure aussi
                        if (late != 0 && !over.All(x => x) && Environment.TickCount64 - late > 15_000) throw new TimeoutException("une seule console a fini le combat");
                        await Task.Delay(20);
                    }
                    break;
                }
            case "expect":
                {
                    uint a = await all[0].U32(Party), b = await all[1].U32(Party); byte ra = (await all[0].Peek(0x02023E8A, 1))[0], rb = (await all[1].Peek(0x02023E8A, 1))[0];
                    if (w[1] == "calm") { foreach (var p in all) { await Exec(all, $"{p.Tag} B 6 20 6", work); await Exec(all, $"{p.Tag} sync", work); await Exec(all, $"{p.Tag} until cb2 080565B4 300", work); } Console.WriteLine("  JEU NORMAL : les deux consoles sont sur la carte, sans erreur"); break; }
                    bool ok = w[1] == "trade" ? a == 0x3456789D && b == 0x12345679 : (ra, rb) is (1, 2) or (2, 1) or (3, 3); if (!ok) throw new InvalidDataException($"résultat inattendu {a:X8}/{b:X8} issues {ra}/{rb}"); Console.WriteLine(w[1] == "trade" ? "  ÉCHANGE VÉRIFIÉ dans les deux équipes" : "  COMBAT TERMINÉ, issues cohérentes"); break;
                }
            case "roam": // touches au hasard ; signale tout ralentissement
                {
                    var rnd = new Random(7); PadButtons[] ks = [PadButtons.Down, PadButtons.Left, PadButtons.Right, PadButtons.Up, PadButtons.Start, PadButtons.B, PadButtons.B, PadButtons.B]; double low = 999;
                    for (int n = 0; n < N(1, 600); n += 24) { foreach (var p in ps) { p.Keys.Enqueue((ks[rnd.Next(ks.Length)], 14)); p.Keys.Enqueue((PadButtons.None, 10)); } while (ps.Any(p => !p.Idle)) await Task.Delay(5); if (n > 120) low = Math.Min(low, ps.Min(p => p.Host.MeasuredFps)); }
                    Console.WriteLine($"  promenade : jamais moins de {low:F0} i/s"); break;
                }
            case "btrace": // fin de combat, image par image, seulement ce qui change
                foreach (var p in ps)
                {
                    string old = ""; p.Host.FrameDone += (c, _) =>
                    {
                        var x = $"cb2={c.U32(Main + 4):X8} issue={c.U8(0x02023E8A)} type={c.U32(0x02022B4C):X8} exec={c.U32(0x02023BC8):X8} script={c.U32(0x02023D74):X8} func={c.U32(0x03004F84):X8} ctl={c.U32(0x03004FE0):X8}/{c.U32(0x03004FE4):X8} joueurs={c.U8(0x03003F64)} prêts={c.U32(0x03003F30):X8} rappel={c.U32(0x03003F80):X8} état={c.U8(0x03003FB1)}";
                        if (x == old) return; old = x; lock (all) File.AppendAllText(Path.Combine(work, $"fin-{p.Tag}.txt"), $"{Environment.TickCount64 % 1000000} {c.FrameCount} {x}\n");
                    };
                }
                break;
            case "trace": foreach (var p in ps) if (!p.Traced) { p.Traced = true; int n = 0; p.Host.FrameDone += (c, _) => { if (++n % 30 == 0) lock (all) File.AppendAllText(Path.Combine(work, "trace.txt"), $"{p.Tag} {n} cb2={c.U32(Main + 4):X8} état={c.U8(0x03003FB1)} envoi={c.U8(0x030042E9)} réception={c.U8(0x03004F6D)} erreurs={c.U32(0x03003FC0):X8} câble={p.Session.Link?.PacketsSent}/{p.Session.Link?.PacketsReceived}\n"); }; } break;
            default: var k = Enum.Parse<PadButtons>(w[0].Replace('+', ',')); foreach (var p in ps) for (int i = 0; i < N(3, 1); i++) { p.Keys.Enqueue((k, N(1, 6))); p.Keys.Enqueue((PadButtons.None, N(2, 18))); } break;
        }
    }
}
