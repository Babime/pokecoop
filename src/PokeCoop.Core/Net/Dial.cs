using System.Net;
using System.Net.Sockets;
using System.Text.Json;
namespace PokeCoop.Core.Net;

/// <summary>
/// Connexions vers un salon. L'adresse d'un tunnel est créée à l'instant : si la box ou Windows la cherche une seconde trop tôt,
/// la réponse « introuvable » reste en mémoire une minute ou plus, alors que le salon est déjà ouvert.
/// Pour ces adresses, on demande donc la route à Cloudflare, sans passer par le DNS de la box. Le certificat est vérifié comme d'habitude.
/// </summary>
public static class Dial
{
    public const string TunnelSuffix = ".trycloudflare.com";
    public static bool IsTunnel(string host) => host.EndsWith(TunnelSuffix, StringComparison.OrdinalIgnoreCase);

    /// <param name="only">Passe par cette adresse et aucune autre.</param>
    public static SocketsHttpHandler Handler(IPAddress? only = null) => new() { ConnectCallback = async (c, ct) => only != null && IsTunnel(c.DnsEndPoint.Host) ? await Open(new IPEndPoint(only, c.DnsEndPoint.Port), ct) : await Connect(c, ct) };
    public static HttpClient Client(int seconds, IPAddress? only = null) => new(Handler(only)) { Timeout = TimeSpan.FromSeconds(seconds) };

    static async ValueTask<Stream> Connect(SocketsHttpConnectionContext c, CancellationToken ct)
    {
        var (host, port) = (c.DnsEndPoint.Host, c.DnsEndPoint.Port);
        if (!IsTunnel(host)) return await Open(new DnsEndPoint(host, port), ct);
        Exception? last = null;
        foreach (var ip in await Route(host, ct))
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(3000);
            try { return await Open(new IPEndPoint(ip, port), limit.Token); }
            catch (Exception e) when (e is SocketException or OperationCanceledException && !ct.IsCancellationRequested) { last = e; }
        }
        throw new HttpRequestException("Aucune route vers " + host, last);
    }

    static async Task<Stream> Open(EndPoint to, CancellationToken ct)
    {
        var s = to is IPEndPoint ip ? new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) : new Socket(SocketType.Stream, ProtocolType.Tcp); s.NoDelay = true;
        try { await s.ConnectAsync(to, ct); return new NetworkStream(s, true); } catch { s.Dispose(); throw; }
    }

    public static Task<IReadOnlyList<IPAddress>> Route(string host, CancellationToken ct) => Route(host, Ask, SystemDns, ct);
    /// <summary>Adresses à essayer, dans l'ordre : celle du tunnel selon Cloudflare, puis l'entrée commune à tous les tunnels, et en dernier recours le DNS habituel.</summary>
    public static async Task<IReadOnlyList<IPAddress>> Route(string host, Func<string, CancellationToken, Task<IPAddress[]>> cloudflare, Func<string, CancellationToken, Task<IPAddress[]>> system, CancellationToken ct)
    {
        async Task<IPAddress[]> Try(Func<string, CancellationToken, Task<IPAddress[]>> f, string h)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(2500);
            try { return await f(h, limit.Token); } catch (Exception e) when (e is HttpRequestException or SocketException or IOException or JsonException or OperationCanceledException && !ct.IsCancellationRequested) { return []; }
        }
        var direct = Try(cloudflare, host); var common = Try(system, TunnelSuffix[1..]);
        var l = (await direct).Concat((await common).OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)).Distinct().Take(4).ToList();
        return l.Count > 0 ? l : await Try(system, host);
    }

    /// <summary>Recommence si Cloudflare refuse une adresse toute neuve. Pour un relais en ligne, quelques secondes suffisent : il peut redémarrer à tout moment. Sur le réseau local, on n'insiste pas.</summary>
    public static async Task<T> Patient<T>(Uri uri, Func<Task<T>> work, Func<Exception, bool> passing, CancellationToken ct, int ms = 15_000)
    {
        var end = Environment.TickCount64 + (IsTunnel(uri.Host) ? ms : uri.Scheme == "wss" ? Math.Min(ms, 4000) : 0);
        while (true) try { return await work(); } catch (Exception e) when (passing(e) && Environment.TickCount64 < end && !ct.IsCancellationRequested) { await Task.Delay(1000, ct); }
    }

    static Task<IPAddress[]> SystemDns(string host, CancellationToken ct) => Dns.GetHostAddressesAsync(host, ct);
    static readonly HttpClient Doh = new() { Timeout = TimeSpan.FromSeconds(3) };
    static async Task<IPAddress[]> Ask(string host, CancellationToken ct)
    {
        using var q = new HttpRequestMessage(HttpMethod.Get, $"https://1.1.1.1/dns-query?name={host}&type=A"); q.Headers.Accept.ParseAdd("application/dns-json");
        using var r = await Doh.SendAsync(q, ct); r.EnsureSuccessStatusCode(); return Answers(await r.Content.ReadAsStringAsync(ct));
    }
    public static IPAddress[] Answers(string json)
    {
        using var d = JsonDocument.Parse(json); if (!d.RootElement.TryGetProperty("Answer", out var a)) return [];
        return [.. a.EnumerateArray().Where(x => x.GetProperty("type").GetInt32() == 1).Select(x => IPAddress.Parse(x.GetProperty("data").GetString()!))];
    }
}
