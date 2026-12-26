using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
namespace PokeCoop.Core.Net;

/// <summary>
/// Relais de salons, sans aucune dépendance : le même code tourne dans l'application (l'hôte héberge)
/// et sur un serveur dédié. Il transmet les messages entre joueurs et ne stocke rien : ni ROM, ni sauvegarde.
/// </summary>
public sealed class RelayServer : IAsyncDisposable
{
    readonly TcpListener _listener;
    readonly CancellationTokenSource _cts = new();
    readonly ConcurrentDictionary<string, Room> _rooms = new();
    readonly ConcurrentDictionary<IPAddress, int> _perIp = new();
    readonly int _maxRooms, _maxPerIp;
    readonly bool _singleRoom;
    int _connections;
    public int Port { get; }
    public static readonly TimeSpan ReturnDelay = TimeSpan.FromSeconds(120);

    public RelayServer(IPAddress bind, int port, bool singleRoom = false, int maxRooms = 2000, int maxPerIp = 64)
    {
        _singleRoom = singleRoom; _maxRooms = singleRoom ? 1 : maxRooms; _maxPerIp = maxPerIp;
        _listener = new TcpListener(bind, port); _listener.Start(64);
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptLoop(); _ = Sweep();
    }

    async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await _listener.AcceptTcpClientAsync(_cts.Token); } catch (OperationCanceledException) { return; } catch (SocketException) { continue; } catch (ObjectDisposedException) { return; }
            _ = Handle(c);
        }
    }

    async Task Sweep()
    {
        while (true)
        {
            try { await Task.Delay(5000, _cts.Token); } catch (OperationCanceledException) { return; }
            foreach (var r in _rooms.Values) r.Expire(() => _rooms.TryRemove(r.Code, out _));
        }
    }

    async Task Handle(TcpClient tcp)
    {
        var ip = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;
        var n = _perIp.AddOrUpdate(ip, 1, (_, v) => v + 1);
        try
        {
            if (n > _maxPerIp || Interlocked.Increment(ref _connections) > 20000) return;
            tcp.NoDelay = true;
            var s = tcp.GetStream();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token); limit.CancelAfter(10000);
            var (path, headers) = await ReadHead(s, limit.Token);
            if (path == null) return;
            if (headers.GetValueOrDefault("upgrade")?.Equals("websocket", StringComparison.OrdinalIgnoreCase) == true && headers.TryGetValue("sec-websocket-key", out var key))
            {
                var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), limit.Token);
                using var ws = WebSocket.CreateFromStream(s, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(15) });
                await Serve(ws);
                return;
            }
            var body = path switch
            {
                "/health" => "{\"ok\":true,\"app\":\"pokecoop\"}"u8.ToArray(),
                "/rooms" => Wire.Pack(_singleRoom ? [] : _rooms.Values.Where(r => r.Listed).Take(200).Select(r => r.Public()).ToArray()),
                _ when path.StartsWith("/room/") && _rooms.TryGetValue(path[6..].ToUpperInvariant(), out var one) => Wire.Pack(one.Full()),
                _ => null,
            };
            var head = $"HTTP/1.1 {(body == null ? "404 Not Found" : "200 OK")}\r\nContent-Type: application/json\r\nCache-Control: no-store\r\nContent-Length: {body?.Length ?? 0}\r\nConnection: close\r\n\r\n";
            await s.WriteAsync(Encoding.ASCII.GetBytes(head), limit.Token);
            if (body != null) await s.WriteAsync(body, limit.Token);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or WebSocketException or SocketException or ObjectDisposedException or InvalidOperationException) { }
        finally { Interlocked.Decrement(ref _connections); if (_perIp.AddOrUpdate(ip, 0, (_, v) => v - 1) <= 0) _perIp.TryRemove(new(ip, 0)); tcp.Dispose(); }
    }

    static async Task<(string?, Dictionary<string, string>)> ReadHead(NetworkStream s, CancellationToken ct)
    {
        var buf = new byte[8192]; int n = 0;
        while (n < buf.Length)
        {
            // Octet par octet près de la fin : ne rien consommer de la suite WebSocket.
            int got = await s.ReadAsync(buf.AsMemory(n, 1), ct); if (got == 0) return (null, []);
            n += got;
            if (n >= 4 && buf[n - 1] == '\n' && buf[n - 2] == '\r' && buf[n - 3] == '\n') break;
        }
        var lines = Encoding.ASCII.GetString(buf, 0, n).Split("\r\n"); var first = lines[0].Split(' ');
        if (first.Length < 2 || first[0] != "GET") return (null, []);
        var h = new Dictionary<string, string>();
        foreach (var l in lines.Skip(1)) { var i = l.IndexOf(':'); if (i > 0) h[l[..i].Trim().ToLowerInvariant()] = l[(i + 1)..].Trim(); }
        return (first[1].Split('?')[0], h);
    }

    async Task Serve(WebSocket ws)
    {
        var buf = new byte[64 * 1024];
        using var hello = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token); hello.CancelAfter(10000);
        var (type, first) = await Receive(ws, buf, 64 * 1024, hello.Token);
        var m = type == WebSocketMessageType.Text ? Wire.Unpack<ControlMessage>(first) : null;
        if (m == null) return;
        Room? room; Client? me = null; string? error = null;
        if (m.Type == "create" && m.Info != null)
        {
            if (_rooms.Count >= _maxRooms) { await Fail(ws, "Le relais est plein, réessaie plus tard."); return; }
            do room = new Room(NewCode(), Sanitize(m.Info)); while (!_rooms.TryAdd(room.Code, room));
        }
        else if (m.Type == "join" && m.Room != null) { if (!_rooms.TryGetValue(m.Room.ToUpperInvariant(), out room)) { await Fail(ws, "Ce salon n'existe pas ou a été fermé."); return; } }
        else return;
        me = room.Enter(ws, m, out error);
        if (me == null) { await Fail(ws, error!); return; }
        var writer = me.WriteLoop(_cts.Token);
        double tokens = 8e6; var last = Environment.TickCount64;
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var (t, d) = await Receive(ws, buf, Wire.MaxMessage, _cts.Token);
                if (t == WebSocketMessageType.Close) break;
                var now = Environment.TickCount64; tokens = Math.Min(8e6, tokens + (now - last) * 3000.0); last = now; tokens -= d.Length + 64; // 3 Mo/s soutenus
                if (tokens < 0) { me.Send(new ControlMessage("error", Error: "Trop de données envoyées.")); break; }
                if (t == WebSocketMessageType.Text) { if (Wire.Unpack<ControlMessage>(d) is { } c) room.Control(me, c); }
                else if (d.Length >= 3) room.Forward(me, d);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException) { }
        finally { room.Leave(me); me.Close(); try { await writer; } catch { } }
    }

    static RoomInfo Sanitize(RoomInfo i) => i with { Name = Wire.CleanName(i.Name, 40, "Salon"), GameTitle = Wire.CleanName(i.GameTitle, 60, "Jeu inconnu") };
    static async Task Fail(WebSocket ws, string text)
    {
        try { using var c = new CancellationTokenSource(3000); await ws.SendAsync(Wire.Pack(new ControlMessage("error", Error: text)), WebSocketMessageType.Text, true, c.Token); await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, c.Token); } catch { }
    }

    internal static async Task<(WebSocketMessageType, byte[])> Receive(WebSocket ws, byte[] buf, int max, CancellationToken ct)
    {
        MemoryStream? ms = null;
        while (true)
        {
            var r = await ws.ReceiveAsync(buf.AsMemory(), ct);
            if (r.MessageType == WebSocketMessageType.Close) return (r.MessageType, []);
            if (r.EndOfMessage && ms == null) return (r.MessageType, buf.AsSpan(0, r.Count).ToArray());
            ms ??= new MemoryStream(); ms.Write(buf, 0, r.Count);
            if (ms.Length > max) throw new WebSocketException("Message trop grand");
            if (r.EndOfMessage) return (r.MessageType, ms.ToArray());
        }
    }

    const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    static string NewCode() => RandomNumberGenerator.GetString(Alphabet, 6);

    public async ValueTask DisposeAsync()
    {
        if (_cts.IsCancellationRequested) return;
        _listener.Stop(); foreach (var r in _rooms.Values) r.CloseAll();
        if (!_rooms.IsEmpty) await Task.Delay(250);   // laisser partir le message d'adieu
        await _cts.CancelAsync(); _rooms.Clear();
    }

    sealed class Client(WebSocket ws, int id, string playerId, string name, string token)
    {
        readonly System.Threading.Channels.Channel<(bool Text, byte[] Data)> _out = System.Threading.Channels.Channel.CreateUnbounded<(bool, byte[])>(new() { SingleReader = true });
        long _queued;
        public WebSocket Ws => ws; public int Id => id; public string PlayerId => playerId; public string Name => name; public string Token => token;
        public Member Member => new(id, playerId, name);
        public void Send(ControlMessage m) => Post(true, Wire.Pack(m), false);
        public void Post(bool text, byte[] d, bool droppable)
        {
            var q = Interlocked.Read(ref _queued);
            if (droppable && q > 256 * 1024) return;      // l'image en direct s'adapte aux connexions lentes
            if (q > 16 * 1024 * 1024) { Close(); return; }
            Interlocked.Add(ref _queued, d.Length); if (!_out.Writer.TryWrite((text, d))) Interlocked.Add(ref _queued, -d.Length);
        }
        public async Task WriteLoop(CancellationToken ct)
        {
            try
            {
                await foreach (var (t, d) in _out.Reader.ReadAllAsync(ct)) { await ws.SendAsync(d, t ? WebSocketMessageType.Text : WebSocketMessageType.Binary, true, ct); Interlocked.Add(ref _queued, -d.Length); }
                using var c = new CancellationTokenSource(2000); if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived) await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, c.Token);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException) { ws.Abort(); }
        }
        public void Close() => _out.Writer.TryComplete();
    }

    sealed class Room(string code, RoomInfo info)
    {
        readonly object _gate = new();
        readonly Client?[] _slots = new Client?[Wire.MaxPlayers];
        readonly (string Token, string PlayerId, long Until)?[] _reserved = new (string, string, long)?[Wire.MaxPlayers];
        RoomInfo _info = info; int _host; bool _locked; long _emptySince = Environment.TickCount64;
        public string Code => code;
        public bool Listed { get { lock (_gate) return _info.Access == RoomAccess.Public && !_locked && _slots.Any(s => s != null); } }
        public PublicRoom Public() { lock (_gate) return new(code, _info with { Randomizer = _info.Randomizer with { SettingsJson = "" } }, _slots.Count(s => s != null), Wire.MaxPlayers); }

        /// <summary>Tout le nécessaire pour préparer sa ROM avant d'entrer. Il faut connaître le code du salon.</summary>
        public PublicRoom Full() { lock (_gate) return new(code, _info, _slots.Count(s => s != null), Wire.MaxPlayers); }

        public Client? Enter(WebSocket ws, ControlMessage m, out string? error)
        {
            lock (_gate)
            {
                error = null; int id = -1; Client? old = null;
                if (m.Token != null) for (int i = 0; i < _slots.Length; i++)
                    if (_reserved[i] is { } r && r.Token == m.Token || _slots[i]?.Token == m.Token) { id = i; old = _slots[i]; break; }
                if (id < 0 && m.PlayerId is { Length: > 8 }) for (int i = 0; i < _slots.Length; i++) if (_slots[i] == null && _reserved[i]?.PlayerId == m.PlayerId) { id = i; break; } // parti puis revenu
                if (id < 0)
                {
                    if (_locked) { error = "La partie a commencé : ce salon n'accepte plus de nouveaux joueurs."; return null; }
                    for (int i = 0; i < _slots.Length && id < 0; i++) if (_slots[i] == null && _reserved[i] == null) id = i;
                    if (id < 0) { error = $"Ce salon est complet ({Wire.MaxPlayers} joueurs)."; return null; }
                }
                if (old != null) { old.Send(new ControlMessage("error", Error: "Tu as rejoint ce salon depuis une autre fenêtre.")); old.Close(); Tell(new ControlMessage("leave", Member: old.Member, Host: _host), id); }
                var c = new Client(ws, id, Wire.CleanName(m.PlayerId, 40, Guid.NewGuid().ToString("N")), Wire.CleanName(m.Name), m.Token is { Length: >= 32 and <= 64 } ? m.Token : Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
                bool alone = _slots.All(s => s == null || s == old);
                if (alone && _slots[_host] == null) _host = id;
                // L'accueil part avant que la place soit visible : sinon un message d'un autre joueur pourrait arriver en premier.
                c.Send(new ControlMessage("welcome", Room: code, You: id, Host: _host, Token: c.Token, Info: _info, Members: _slots.Where(s => s != null && s != old).Select(s => s!.Member).Append(c.Member).ToArray(), Locked: _locked));
                _slots[id] = c; _reserved[id] = null;
                Tell(new ControlMessage("join", Member: c.Member, Host: _host), id);
                return c;
            }
        }
        public void Leave(Client c)
        {
            lock (_gate)
            {
                if (_slots[c.Id] != c) return;
                _slots[c.Id] = null; _reserved[c.Id] = (c.Token, c.PlayerId, Environment.TickCount64 + (long)ReturnDelay.TotalMilliseconds);
                if (_slots.All(s => s == null)) _emptySince = Environment.TickCount64;
                else if (_host == c.Id) _host = Array.FindIndex(_slots, s => s != null);
                Tell(new ControlMessage("leave", Member: c.Member, Host: _host), -1);
            }
        }
        public void Expire(Action remove)
        {
            lock (_gate)
            {
                var now = Environment.TickCount64;
                for (int i = 0; i < _reserved.Length; i++) if (_reserved[i] is { } r && r.Until < now && !_locked) _reserved[i] = null;
                if (_slots.All(s => s == null) && now - _emptySince > (_locked ? 3600_000 : ReturnDelay.TotalMilliseconds)) remove();
            }
        }
        public void Control(Client c, ControlMessage m)
        {
            lock (_gate)
            {
                switch (m.Type)
                {
                    case "ping": c.Send(new ControlMessage("pong", Time: m.Time)); break;
                    case "info" when c.Id == _host && m.Info != null: _info = Sanitize(m.Info); Tell(new ControlMessage("info", Info: _info), -1); break;
                    case "lock" when c.Id == _host: _locked = m.Locked; Tell(new ControlMessage("lock", Locked: _locked), -1); break;
                    case "kick" when c.Id == _host && m.Target != c.Id && m.Target is >= 0 and < Wire.MaxPlayers && _slots[m.Target] is { } k:
                        k.Send(new ControlMessage("error", Error: "L'hôte t'a retiré du salon.")); _slots[m.Target] = null; _reserved[m.Target] = null; k.Close();
                        Tell(new ControlMessage("leave", Member: k.Member, Host: _host), -1); break;
                }
            }
        }
        public void Forward(Client c, byte[] d)
        {
            var target = BitConverter.ToUInt16(d); BitConverter.TryWriteBytes(d, (ushort)c.Id);
            bool drop = d[2] == (byte)Channel.Stream;
            if (target == Wire.Everyone) { foreach (var s in _slots) if (s != null && s != c) s.Post(false, d, drop); }
            else if (target < _slots.Length) _slots[target]?.Post(false, d, drop);
        }
        void Tell(ControlMessage m, int except) { foreach (var s in _slots) if (s != null && s.Id != except) s.Send(m); }
        public void CloseAll() { lock (_gate) foreach (var s in _slots) { s?.Send(new ControlMessage("error", Error: "L'hôte a fermé le salon.")); s?.Close(); } }
    }
}
