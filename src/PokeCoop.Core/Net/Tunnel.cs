using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
namespace PokeCoop.Core.Net;

/// <summary>
/// Rend le relais local joignable de partout, sans compte ni port à ouvrir, grâce à un tunnel temporaire Cloudflare.
/// L'adresse change à chaque salon et disparaît quand l'hôte ferme.
/// </summary>
public sealed partial class Tunnel : IAsyncDisposable
{
    const string Url = "https://github.com/cloudflare/cloudflared/releases/download/2026.12.2/cloudflared-windows-amd64.exe";
    const string Sha256 = "6957105acaf646bd45a85f651057bde93738a7124dc41d6324f8abfe530a7264";
    [GeneratedRegex(@"https://([a-z0-9-]+\.trycloudflare\.com)")] private static partial Regex Address();
    const string Blocked = "Ton réseau bloque l'accès Internet du salon (pare-feu, antivirus ou réseau d'école).";
    readonly Process _p;
    public Uri PublicUri { get; }
    Tunnel(Process p, Uri u) { _p = p; PublicUri = u; }

    public static string ExePath(string dir) => Path.Combine(dir, "cloudflared.exe");
    public static bool IsInstalled(string dir) => File.Exists(ExePath(dir));

    public static async Task InstallAsync(string dir, IProgress<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(dir); var tmp = ExePath(dir) + ".part";
        using var h = new HttpClient(); using var r = await h.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct); r.EnsureSuccessStatusCode();
        var total = r.Content.Headers.ContentLength ?? 56_000_000; long done = 0;
        await using (var f = File.Create(tmp)) await using (var s = await r.Content.ReadAsStreamAsync(ct))
        { var b = new byte[1 << 17]; int n; while ((n = await s.ReadAsync(b, ct)) > 0) { await f.WriteAsync(b.AsMemory(0, n), ct); done += n; progress?.Report((double)done / total); } }
        string hash; await using (var f = File.OpenRead(tmp)) hash = Convert.ToHexString(await SHA256.HashDataAsync(f, ct)).ToLowerInvariant();
        if (hash != Sha256) { File.Delete(tmp); throw new RoomException("Le module de connexion téléchargé est abîmé. Réessaie."); }
        File.Move(tmp, ExePath(dir), true);
    }

    public static async Task<Tunnel> StartAsync(string dir, int port, IProgress<string>? status, CancellationToken ct)
    {
        // Certains réseaux laissent passer le web mais pas le mode rapide du tunnel : le second essai passe par une connexion web ordinaire.
        try { return await Try(dir, port, null, status, ct); }
        catch (RoomException e) when (e.Message == Blocked) { }
        status?.Report("Nouvel essai, par un autre chemin…"); return await Try(dir, port, "http2", status, ct);
    }

    static async Task<Tunnel> Try(string dir, int port, string? protocol, IProgress<string>? status, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(ExePath(dir)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "tunnel", "--no-autoupdate", "--config", "NUL", "--url", $"http://127.0.0.1:{port}" }) psi.ArgumentList.Add(a);
        if (protocol != null) { psi.ArgumentList.Add("--protocol"); psi.ArgumentList.Add(protocol); }
        var p = Process.Start(psi) ?? throw new RoomException("Le module de connexion n'a pas démarré.");
        ChildProcesses.Track(p);
        var found = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tail = new Queue<string>();
        void Line(string? l)
        {
            if (l == null) return; lock (tail) { tail.Enqueue(l); if (tail.Count > 12) tail.Dequeue(); }
            if (Address().Match(l) is { Success: true } m && m.Groups[1].Value != "api.trycloudflare.com") found.TrySetResult(m.Groups[1].Value);
            if (l.Contains("status 429") || l.Contains("429 Too Many")) found.TrySetException(new RoomException("Cloudflare limite le nombre de salons ouverts d'affilée. Attends quelques minutes, puis réessaie."));
            if (l.Contains("Registered tunnel connection")) ready.TrySetResult();
        }
        p.ErrorDataReceived += (_, e) => Line(e.Data); p.OutputDataReceived += (_, e) => Line(e.Data);
        p.EnableRaisingEvents = true; p.Exited += (_, _) => { var e = new RoomException("Le module de connexion s'est arrêté. Réessaie dans une minute."); found.TrySetException(e); ready.TrySetException(e); };
        p.BeginErrorReadLine(); p.BeginOutputReadLine();
        _ = ready.Task.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        var step = "Cloudflare n'a pas donné d'adresse. Vérifie ta connexion, puis réessaie.";
        try
        {
            status?.Report("Ouverture de l'accès Internet…");
            var host = await found.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            step = Blocked;
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            step = "L'accès Internet est ouvert mais il ne répond pas. Réessaie dans une minute.";
            status?.Report("Cloudflare active l'adresse du salon. Cela prend de quelques secondes à une minute et demie…"); await WaitPublic(host, ct);
            return new Tunnel(p, new Uri($"wss://{host}/ws"));
        }
        catch (Exception e)
        {
            Kill(p); if (e is not (TimeoutException or RoomException)) throw;
            lock (tail) Emulation.LibretroCore.Log?.Invoke($"[tunnel] {e.Message}\n" + string.Join("\n", tail)); throw e is RoomException ? e : new RoomException(step);
        }
    }

    /// <summary>
    /// L'adresse existe une ou deux secondes après l'ouverture du tunnel. Un serveur de Cloudflare qui la cherche avant garde « introuvable »
    /// en mémoire une minute et refuse le salon pendant ce temps (erreur 530) : on ne demande donc rien au début, puis on espace les essais après un refus.
    /// </summary>
    static async Task WaitPublic(string host, CancellationToken ct)
    {
        var end = Environment.TickCount64 + 90_000; int good = 0; var last = ""; await Task.Delay(6000, ct);
        while (Environment.TickCount64 < end)
        {
            var r = await Task.WhenAll((await Dial.Route(host, ct)).Select(ip => Probe(host, ip, ct)));
            if (r.Any(x => x == "ok") && !r.Any(x => x.StartsWith("HTTP"))) { if (++good == 3) return; await Task.Delay(700, ct); }
            else { good = 0; last = string.Join(", ", r); Emulation.LibretroCore.Log?.Invoke("[tunnel] pas encore prêt : " + last); await Task.Delay(4000, ct); }
        }
        throw new TimeoutException("vérification : " + last);
    }
    static async Task<string> Probe(string host, IPAddress ip, CancellationToken ct)
    {
        using var h = Dial.Client(6, ip);
        try { using var r = await h.GetAsync($"https://{host}/health", ct); return r.IsSuccessStatusCode && (await r.Content.ReadAsStringAsync(ct)).Contains("pokecoop") ? "ok" : "HTTP " + (int)r.StatusCode; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { return e.InnerException?.Message ?? e.Message; }
    }

    static void Kill(Process p) { try { if (!p.HasExited) p.Kill(true); } catch { } }
    public ValueTask DisposeAsync() { Kill(_p); _p.Dispose(); return ValueTask.CompletedTask; }
}
