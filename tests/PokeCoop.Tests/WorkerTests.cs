using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using Xunit;
namespace PokeCoop.Tests;

/// <summary>Le relais Cloudflare, lancé en local par relais-cloudflare/essais.ps1. Sans lui, ces essais sont sautés.</summary>
public sealed class WorkerFactAttribute : FactAttribute
{
    public WorkerFactAttribute(string variable = "POKECOOP_WORKER") { if (Environment.GetEnvironmentVariable(variable) is null or "") Skip = "Lance relais-cloudflare/essais.ps1"; }
}

public sealed class WorkerTests : IAsyncDisposable
{
    static readonly string Key = Environment.GetEnvironmentVariable("POKECOOP_WORKER_CLE") ?? "cle-d-essai"; const long Seed = long.MaxValue - 12345;
    readonly List<IAsyncDisposable> _open = [];
    static Uri Url(string v = "POKECOOP_WORKER") => new(Environment.GetEnvironmentVariable(v)!);
    static RoomInfo Info(RoomAccess a = RoomAccess.Invite) => new("Salon", RoomMode.SharedGame, a, "Pokémon", "IREO", new string('a', 40), "NintendoDS", new(true, true, Seed, "{\"x\":\"é\"}"), new(ChallengeMode.SoulLink));
    async Task<RoomClient> Create(RoomAccess a = RoomAccess.Invite, string v = "POKECOOP_WORKER") { var c = await RoomClient.CreateAsync(Url(v), Info(a), "joueur-hote-1", "Ava", default, Key); _open.Add(c); return c; }
    async Task<RoomClient> Join(string code, string id = "joueur-invite-1", string? secret = null) { var c = await RoomClient.JoinAsync(Url(), code, id, "Ben", default, secret); _open.Add(c); return c; }
    static async Task Until(Func<bool> f, int ms = 5000) { for (int i = 0; i < ms / 20 && !f(); i++) await Task.Delay(20); Assert.True(f()); }
    public async ValueTask DisposeAsync() { foreach (var o in _open) await o.DisposeAsync(); }

    [WorkerFact] public async Task Les_regles_arrivent_intactes_graine_comprise()
    {
        var a = await Create(); Assert.Equal(33, a.PaceMs); var peek = await RoomClient.PeekAsync(Url(), a.Room); Assert.Equal(Info(), peek.Info); Assert.Equal(1, peek.Players);
        var b = await Join(a.Room); Assert.Equal(Info(), b.Info); Assert.Equal(["Ava", "Ben"], b.Members.Select(m => m.Name)); Assert.True(a.IsHost); Assert.False(b.IsHost);
        a.Begin(); b.Begin(); await Until(() => a.LatencyMs >= 0 && a.Members.Count == 2); a.UpdateInfo(Info() with { TopSpeed = 2 }); await Until(() => b.Info.TopSpeed == 2); Assert.Equal(Seed, b.Info.Randomizer.Seed);
    }
    [WorkerFact] public async Task Les_messages_vont_a_tous_ou_a_un_seul_et_gros_compris()
    {
        var a = await Create(); var b = await Join(a.Room); var c = await Join(a.Room, "joueur-invite-2"); var gb = new List<byte[]>(); var gc = new List<byte[]>();
        b.Received += (f, _, d) => { Assert.Equal(a.Me, f); lock (gb) gb.Add(d); }; c.Received += (_, _, d) => { lock (gc) gc.Add(d); }; a.Begin(); b.Begin(); c.Begin();
        a.Send(Channel.Link, [1, 2, 3], c.Me); await Until(() => gc.Count == 1); Assert.Empty(gb); var big = new byte[2_000_000]; new Random(1).NextBytes(big); a.Send(Channel.SharedState, big); await Until(() => gb.Count == 1 && gc.Count == 2, 10000); Assert.Equal(big, gb[0]); Assert.Equal(big, gc[1]);
    }
    [WorkerFact] public async Task Sans_la_bonne_cle_personne_n_ouvre_de_salon()
    {
        foreach (var k in new[] { null, "", "autre" }) Assert.Contains("clé", (await Assert.ThrowsAsync<RoomException>(() => RoomClient.CreateAsync(Url(), Info(), "joueur-hote-1", "Ava", default, k))).Message);
    }
    [WorkerFact] public async Task Un_ancien_programme_est_invite_a_se_mettre_a_jour()
    {
        var a = await Create(); using var ws = new ClientWebSocket(); await ws.ConnectAsync(Url(), default); await ws.SendAsync(Encoding.UTF8.GetBytes($"{{\"t\":\"join\",\"room\":\"{a.Room}\"}}"), WebSocketMessageType.Text, true, default);
        var b = new byte[4096]; var r = await ws.ReceiveAsync(b, default); Assert.Contains("plus récente", Encoding.UTF8.GetString(b, 0, r.Count));
    }
    [WorkerFact] public async Task Places_fermeture_exclusion_et_hote_suivent_les_memes_regles()
    {
        Assert.Contains("n'existe pas", (await Assert.ThrowsAsync<RoomException>(() => Join("ZZZZZZ"))).Message); Assert.Contains("n'existe pas", (await Assert.ThrowsAsync<RoomException>(() => RoomClient.PeekAsync(Url(), "ZZZZZZ"))).Message);
        var a = await Create(); a.Begin(); var b = await Join(a.Room, secret: "s1"); b.Begin(); var id = b.Me; await b.DisposeAsync(); await Until(() => a.Members.Count == 1);
        a.SetLocked(true); await Until(() => a.Locked); await Assert.ThrowsAsync<RoomException>(() => Join(a.Room, "joueur-inconnu")); var again = await Join(a.Room, secret: "s1"); Assert.Equal(id, again.Me); again.Begin();
        a.SetLocked(false); await Until(() => !a.Locked); string? why = null; var twin = await Join(a.Room, secret: "s1"); again.Closed += m => why = m; twin.Begin(); Assert.Equal(id, twin.Me); await Until(() => !again.Connected);
        for (int i = 0; i < 6; i++) await Join(a.Room, "joueur-nombre-" + i); Assert.Contains("complet", (await Assert.ThrowsAsync<RoomException>(() => Join(a.Room, "joueur-de-trop"))).Message);
        string? kicked = null; twin.Closed += m => kicked = m; twin.Kick(a.Me); await Task.Delay(150); Assert.True(a.Connected); a.Kick(twin.Me); await Until(() => kicked != null); Assert.Contains("retiré", kicked);
        var next = (RoomClient)_open[^1]; next.Begin(); await a.DisposeAsync(); await Until(() => next.Host != a.Me);
    }
    [WorkerFact] public async Task Seuls_les_salons_publics_sont_listes()
    {
        var prive = await Create(); var p = await Create(RoomAccess.Public); var l = await RoomClient.ListAsync(Url()); Assert.DoesNotContain(l, r => r.Code == prive.Room); Assert.Equal("", l.Single(r => r.Code == p.Room).Info.Randomizer.SettingsJson);
    }
    [WorkerFact] public async Task Vingt_messages_comptent_pour_une_requete()
    {
        // Les autres essais tournent sur le même relais, mais pas en même temps que celui-ci : même classe.
        var a = await Create(); var b = await Join(a.Room); int n = 0; b.Received += (_, _, _) => n++; a.Begin(); b.Begin(); var before = (await RoomClient.UsageAsync(Url()))!;
        for (int i = 0; i < 2000; i++) a.Send(Channel.SharedInput, new byte[15]); await Until(() => n == 2000); var after = (await RoomClient.UsageAsync(Url()))!; Assert.Equal(100_000, after.Limit); Assert.InRange(after.Used - before.Used, 101, 106);
    }
    // Un second relais, réglé sur un tout petit plafond.
    [WorkerFact("POKECOOP_WORKER_COURT")] public async Task Le_plafond_previent_puis_ferme_puis_refuse_tout()
    {
        const string v = "POKECOOP_WORKER_COURT"; var a = await Create(v: v); int limit = (await RoomClient.UsageAsync(Url(v)))!.Limit; string? notice = null, why = null; int sent = 0; a.Notice += t => notice = t; a.Closed += m => why = m; a.Begin();
        while (why == null && sent < limit * 25) { for (int i = 0; i < 20; i++, sent++) a.Send(Channel.Chat, "x"u8); await Task.Delay(5); }
        await Until(() => why != null); Assert.Contains("80 %", notice); Assert.Contains("limite du jour", why); Assert.InRange(sent / 20, limit * 0.75, limit);
        Assert.Contains("limite du jour", (await Assert.ThrowsAsync<RoomException>(() => Create(v: v))).Message); Assert.Contains("limite du jour", (await Assert.ThrowsAsync<RoomException>(() => RoomClient.PeekAsync(Url(v), a.Room))).Message);
        using var h = new HttpClient(); var b = new UriBuilder(Url(v)) { Scheme = "http" }; foreach (var (p, code) in new[] { ("/health", HttpStatusCode.TooManyRequests), ("/admin", HttpStatusCode.NotFound), ("/ws", HttpStatusCode.NotFound) }) { b.Path = p; using var r = await h.GetAsync(b.Uri); Assert.Equal(code, r.StatusCode); }
    }
}
