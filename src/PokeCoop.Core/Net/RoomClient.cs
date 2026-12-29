using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
namespace PokeCoop.Core.Net;

public sealed class RoomException(string message) : Exception(message);
public sealed record RelayUsage(int Used, int Limit);

/// <summary>Connexion d'un joueur à un salon, avec reconnexion automatique à la même place.</summary>
public sealed class RoomClient : IAsyncDisposable
{
    readonly Uri _uri; readonly string _playerId, _name;
    readonly CancellationTokenSource _cts = new();
    readonly System.Threading.Channels.Channel<(bool Text, byte[] Data)> _out = System.Threading.Channels.Channel.CreateUnbounded<(bool, byte[])>(new() { SingleReader = true });
    readonly object _gate = new();
    readonly Dictionary<int, Member> _members = [];
    ClientWebSocket? _ws; string? _token; bool _fatal;

    public string Room { get; private set; } = "";
    public int Me { get; private set; }
    public int Host { get; private set; }
    public bool IsHost => Me == Host;
    public bool Locked { get; private set; }
    public RoomInfo Info { get; private set; } = null!;
    public bool Connected { get; private set; }
    public int LatencyMs { get; private set; }
    /// <summary>Le relais compte ses messages : grouper les touches et ne les envoyer que toutes les n millisecondes. 0 : sans attendre.</summary>
    public int PaceMs { get; private set; }
    public IReadOnlyList<Member> Members { get { lock (_gate) return _members.Values.OrderBy(m => m.Id).ToList(); } }

    /// <summary>Message reçu : (expéditeur, canal, contenu). Appelé depuis le fil réseau.</summary>
    public event Action<int, Channel, byte[]>? Received;
    public event Action<Member>? Joined, Left;
    public event Action? Changed;
    public event Action<bool>? ConnectionChanged;
    public event Action<string>? Closed;
    /// <summary>Annonce du relais à montrer aux joueurs.</summary>
    public event Action<string>? Notice;

    RoomClient(Uri uri, string playerId, string name) { _uri = uri; _playerId = playerId; _name = name; }

    public static Task<RoomClient> CreateAsync(Uri relay, RoomInfo info, string playerId, string name, CancellationToken ct = default, string? key = null) =>
        Open(relay, new ControlMessage("create", Info: info, PlayerId: playerId, Name: name, V: Wire.Version, Key: key), playerId, name, ct);
    /// <param name="secret">Secret de cette installation, jamais montré aux autres : il rend sa place à un joueur dont le programme s'est arrêté net.</param>
    public static Task<RoomClient> JoinAsync(Uri relay, string room, string playerId, string name, CancellationToken ct = default, string? secret = null) =>
        Open(relay, new ControlMessage("join", Room: room, PlayerId: playerId, Name: name, Token: secret == null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret + "|" + room.ToUpperInvariant()))), V: Wire.Version), playerId, name, ct);

    static async Task<RoomClient> Open(Uri relay, ControlMessage hello, string playerId, string name, CancellationToken ct)
    {
        var c = new RoomClient(relay, playerId, name);
        try { await Dial.Patient(relay, async () => { await c.Handshake(hello, ct); return true; }, e => e is WebSocketException, ct); }
        catch (Exception e) when (e is WebSocketException or IOException or HttpRequestException) { await c.DisposeAsync(); throw new RoomException("Impossible de joindre le salon. Vérifie le code et ta connexion."); }
        catch { await c.DisposeAsync(); throw; }
        _ = c.Loop(); _ = c.Pinger();
        return c;
    }

    async Task Handshake(ControlMessage hello, CancellationToken ct)
    {
        var ws = new ClientWebSocket(); ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15); ws.Options.CollectHttpResponseDetails = true;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token); limit.CancelAfter(15000);
        try
        {
            using var via = new HttpMessageInvoker(Dial.Handler()); await ws.ConnectAsync(_uri, via, limit.Token);
            await ws.SendAsync(Wire.Pack(hello), WebSocketMessageType.Text, true, limit.Token);
            var (t, d) = await RelayServer.Receive(ws, new byte[65536], Wire.MaxMessage, limit.Token);
            var m = t == WebSocketMessageType.Text ? Wire.Unpack<ControlMessage>(d) : null;
            if (m?.Type == "error") { _fatal = true; throw new RoomException(m.Error ?? "Refusé par le salon."); }
            if (m?.Type != "welcome" || m.Info == null || m.Members == null) throw new RoomException("Réponse inattendue du relais (version différente ?).");
            _ws = ws; _token = m.Token; Room = m.Room!; Me = m.You; Host = m.Host; Info = m.Info; Locked = m.Locked; PaceMs = Math.Clamp(m.Pace, 0, 100);
            lock (_gate) { _members.Clear(); foreach (var x in m.Members) _members[x.Id] = x; }
            Connected = true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !_cts.IsCancellationRequested) { ws.Dispose(); throw new RoomException("Le salon ne répond pas."); }
        catch (WebSocketException) when (ws.HttpStatusCode == System.Net.HttpStatusCode.TooManyRequests) { ws.Dispose(); _fatal = true; _lastError = Spent; throw new RoomException(Spent); }
        catch { ws.Dispose(); throw; }
    }

    readonly TaskCompletionSource _begin = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Commence à distribuer les messages. À appeler une fois les abonnements posés, pour ne rien perdre de ce qui arrive juste après l'entrée.</summary>
    public void Begin() => _begin.TrySetResult();

    async Task Loop()
    {
        try { await _begin.Task.WaitAsync(_cts.Token); } catch (OperationCanceledException) { return; }
        while (!_cts.IsCancellationRequested)
        {
            var ws = _ws!; using var link = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            var writer = Writer(ws, link.Token);
            try
            {
                var buf = new byte[65536];
                while (true)
                {
                    var (t, d) = await RelayServer.Receive(ws, buf, Wire.MaxMessage, _cts.Token);
                    if (t == WebSocketMessageType.Close) break;
                    if (t == WebSocketMessageType.Text) { if (Wire.Unpack<ControlMessage>(d) is { } m) OnControl(m); }
                    else if (d.Length >= 3) { try { Received?.Invoke(BitConverter.ToUInt16(d), (Channel)d[2], d[3..]); } catch (Exception e) { Emulation.LibretroCore.Log?.Invoke("[réseau] " + e); } }
                }
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException) { }
            link.Cancel(); try { await writer; } catch { }
            ws.Dispose(); Connected = false;
            if (_cts.IsCancellationRequested || _fatal) break;
            ConnectionChanged?.Invoke(false);
            var until = Environment.TickCount64 + 110_000; var wait = 500; var back = false;
            while (Environment.TickCount64 < until && !_cts.IsCancellationRequested && !_fatal)
            {
                try { await Task.Delay(wait, _cts.Token); await Handshake(new ControlMessage("join", Room: Room, Token: _token, PlayerId: _playerId, Name: _name, V: Wire.Version), _cts.Token); back = true; break; }
                catch (Exception e) when (e is RoomException or WebSocketException or IOException or HttpRequestException or OperationCanceledException) { wait = Math.Min(wait * 2, 8000); }
            }
            if (!back) break;
            ConnectionChanged?.Invoke(true); Changed?.Invoke();
        }
        if (!_cts.IsCancellationRequested) Closed?.Invoke(_lastError ?? "La connexion au salon est perdue.");
    }
    string? _lastError;
    /// <summary>Le relais refuse tout jusqu'au lendemain : insister ne ferait que consommer davantage.</summary>
    const string Spent = "Le relais a atteint sa limite du jour. Il revient à minuit UTC. D'ici là, choisis l'accès Internet ou Même réseau.";

    async Task Writer(ClientWebSocket ws, CancellationToken ct)
    {
        try { while (await _out.Reader.WaitToReadAsync(ct)) while (_out.Reader.TryRead(out var m)) await ws.SendAsync(m.Data, m.Text ? WebSocketMessageType.Text : WebSocketMessageType.Binary, true, ct); }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException) { ws.Abort(); }
    }
    async Task Pinger()
    {
        try { while (true) { await Task.Delay(2000, _cts.Token); if (Connected) Control(new ControlMessage("ping", Time: Environment.TickCount64)); } } catch (OperationCanceledException) { }
    }

    void OnControl(ControlMessage m)
    {
        switch (m.Type)
        {
            case "pong": LatencyMs = (int)(Environment.TickCount64 - m.Time); return;
            case "join": lock (_gate) _members[m.Member!.Id] = m.Member; Host = m.Host; Joined?.Invoke(m.Member!); break;
            case "leave": lock (_gate) _members.Remove(m.Member!.Id); Host = m.Host; Left?.Invoke(m.Member!); break;
            case "info": if (m.Info != null) Info = m.Info; break;
            case "lock": Locked = m.Locked; break;
            case "notice": if (m.Text != null) Notice?.Invoke(m.Text); return;
            case "error": _lastError = m.Error; _fatal = true; break;
        }
        Changed?.Invoke();
    }

    void Control(ControlMessage m) => _out.Writer.TryWrite((true, Wire.Pack(m)));
    public void Send(Channel ch, ReadOnlySpan<byte> payload, int target = Wire.Everyone)
    {
        if (!Connected) return;
        var d = new byte[3 + payload.Length]; BitConverter.TryWriteBytes(d, (ushort)target); d[2] = (byte)ch; payload.CopyTo(d.AsSpan(3));
        _out.Writer.TryWrite((false, d));
    }
    public void SendJson<T>(Channel ch, T value, int target = Wire.Everyone) => Send(ch, Wire.Pack(value), target);
    /// <summary>Visible ici tout de suite : deux changements rapprochés ne s'effacent pas l'un l'autre.</summary>
    public void UpdateInfo(RoomInfo info) { Info = info; Control(new ControlMessage("info", Info: info)); }
    public void SetLocked(bool v) => Control(new ControlMessage("lock", Locked: v));
    public void Kick(int id) => Control(new ControlMessage("kick", Target: id));

    public async ValueTask DisposeAsync()
    {
        if (_cts.IsCancellationRequested) return;
        try { if (_ws is { State: WebSocketState.Open } ws) { using var c = new CancellationTokenSource(1000); await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, c.Token); } } catch { }
        await _cts.CancelAsync(); Connected = false; _ws?.Dispose();
    }

    /// <summary>Lit les règles d'un salon sans y entrer, pour préparer la bonne ROM avant.</summary>
    public static async Task<PublicRoom> PeekAsync(Uri relay, string code, CancellationToken ct = default)
    {
        using var h = Dial.Client(12);
        var u = new UriBuilder(relay) { Scheme = relay.Scheme == "wss" ? "https" : "http", Path = "/room/" + code }.Uri;
        try
        {
            using var r = await Dial.Patient(relay, async () => { var x = await h.GetAsync(u, ct); if ((int)x.StatusCode < 520) return x; x.Dispose(); throw new HttpRequestException("refus passager"); }, e => e is HttpRequestException, ct);
            if (r.StatusCode == System.Net.HttpStatusCode.TooManyRequests) throw new RoomException(Spent);
            if (r.StatusCode == System.Net.HttpStatusCode.NotFound) throw new RoomException("Ce salon n'existe pas ou a été fermé.");
            if (!r.IsSuccessStatusCode) throw new RoomException("Le salon ne répond pas. L'hôte l'a peut-être fermé.");
            return Wire.Unpack<PublicRoom>(await r.Content.ReadAsByteArrayAsync(ct)) ?? throw new RoomException("Réponse inattendue du salon (version différente ?).");
        }
        catch (HttpRequestException) { throw new RoomException("Impossible de joindre le salon. Vérifie le code et ta connexion."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new RoomException("Le salon ne répond pas."); }
    }

    public static async Task<IReadOnlyList<PublicRoom>> ListAsync(Uri relay, CancellationToken ct = default)
    {
        using var h = Dial.Client(8);
        var u = new UriBuilder(relay) { Scheme = relay.Scheme == "wss" ? "https" : "http", Path = "/rooms" }.Uri;
        using var r = await h.GetAsync(u, ct); if (r.StatusCode == System.Net.HttpStatusCode.TooManyRequests) throw new RoomException(Spent);
        r.EnsureSuccessStatusCode(); return Wire.Unpack<PublicRoom[]>(await r.Content.ReadAsByteArrayAsync(ct)) ?? [];
    }

    /// <summary>Requêtes consommées aujourd'hui et plafond du relais ; null s'il ne compte pas.</summary>
    public static async Task<RelayUsage?> UsageAsync(Uri relay, CancellationToken ct = default)
    {
        using var h = Dial.Client(8);
        var u = new UriBuilder(relay) { Scheme = relay.Scheme == "wss" ? "https" : "http", Path = "/health" }.Uri;
        using var r = await h.GetAsync(u, ct); if (r.StatusCode == System.Net.HttpStatusCode.TooManyRequests) throw new RoomException(Spent);
        r.EnsureSuccessStatusCode(); return Wire.Unpack<RelayUsage>(await r.Content.ReadAsByteArrayAsync(ct)) is { Limit: > 0 } x ? x : null;
    }
}
