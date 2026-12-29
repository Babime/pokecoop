using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using Xunit;
namespace PokeCoop.Tests;

public sealed class NetTests : IAsyncDisposable
{
    readonly RelayServer _relay = new(IPAddress.Loopback, 0); readonly List<IAsyncDisposable> _open = [];
    Uri Url(int port = 0) => new($"ws://127.0.0.1:{(port == 0 ? _relay.Port : port)}/ws");
    static RoomInfo Info(RoomAccess a = RoomAccess.Invite) => new("Salon", RoomMode.SharedWorld, a, "Jeu", "BPRE", new string('a', 40), "GameBoyAdvance", new(true, true, 42, "{\"x\":\"1\"}"), new(ChallengeMode.SoulLink));
    async Task<RoomClient> Create(RoomAccess a = RoomAccess.Invite) { var c = await RoomClient.CreateAsync(Url(), Info(a), "joueur-hote-1", "Ava"); _open.Add(c); return c; }
    async Task<RoomClient> Join(string code, string id = "joueur-invite-1", int port = 0) { var c = await RoomClient.JoinAsync(Url(port), code, id, "Ben"); _open.Add(c); return c; }
    static async Task Until(Func<bool> f, int ms = 5000) { for (int i = 0; i < ms / 20 && !f(); i++) await Task.Delay(20); Assert.True(f()); }
    public async ValueTask DisposeAsync() { foreach (var o in _open) await o.DisposeAsync(); await _relay.DisposeAsync(); }

    [Fact] public async Task Les_regles_du_salon_arrivent_a_l_invite()
    {
        var a = await Create(); var peek = await RoomClient.PeekAsync(Url(), a.Room); Assert.Equal(Info(), peek.Info); Assert.Equal(1, peek.Players);
        var b = await Join(a.Room); Assert.Equal(Info(), b.Info); Assert.Equal(["Ava", "Ben"], b.Members.Select(m => m.Name)); Assert.True(a.IsHost); Assert.False(b.IsHost);
    }
    [Fact] public async Task Un_message_recu_avant_les_abonnements_n_est_pas_perdu()
    {
        var a = await Create(); a.Begin(); var b = await Join(a.Room); await Until(() => a.Members.Count == 2); a.Send(Channel.Chat, "bonjour"u8); await Task.Delay(150);
        string? got = null; b.Received += (_, _, d) => got = Encoding.UTF8.GetString(d); b.Begin(); await Until(() => got == "bonjour");
    }
    [Fact] public async Task L_accueil_precede_toujours_les_messages_des_autres()
    {
        var a = await Create(); a.Begin(); using var stop = new CancellationTokenSource(); var spam = Task.Run(async () => { while (!stop.IsCancellationRequested) { for (int i = 0; i < 50; i++) a.Send(Channel.SharedInput, new byte[15]); await Task.Delay(1); } });
        for (int i = 0; i < 40; i++) { var b = await RoomClient.JoinAsync(Url(), a.Room, "joueur-invite-1", "Ben", default, "secret"); Assert.Equal(2, b.Members.Count); await b.DisposeAsync(); await Task.Delay(15); }
        stop.Cancel(); await spam;
    }
    [Fact] public async Task Un_message_cible_n_atteint_que_son_destinataire()
    {
        var a = await Create(); var b = await Join(a.Room); var c = await Join(a.Room, "joueur-invite-2"); int nb = 0, nc = 0; b.Received += (f, _, _) => { Assert.Equal(a.Me, f); nb++; }; c.Received += (_, _, _) => nc++; a.Begin(); b.Begin(); c.Begin();
        a.Send(Channel.Link, [1, 2, 3], c.Me); await Until(() => nc == 1); Assert.Equal(0, nb); a.Send(Channel.Chat, "x"u8); await Until(() => nb == 1 && nc == 2);
    }
    [Fact] public async Task Salon_ferme_refuse_les_nouveaux_et_le_complet_aussi()
    {
        var a = await Create(); a.Begin(); a.SetLocked(true); await Until(() => a.Locked); await Assert.ThrowsAsync<RoomException>(() => Join(a.Room)); a.SetLocked(false); await Until(() => !a.Locked);
        for (int i = 0; i < 7; i++) await Join(a.Room, "joueur-nombre-" + i); Assert.Contains("complet", (await Assert.ThrowsAsync<RoomException>(() => Join(a.Room, "joueur-de-trop"))).Message);
    }
    [Fact] public async Task Code_inconnu_donne_un_message_clair() { Assert.Contains("n'existe pas", (await Assert.ThrowsAsync<RoomException>(() => Join("ZZZZZZ"))).Message); Assert.Contains("n'existe pas", (await Assert.ThrowsAsync<RoomException>(() => RoomClient.PeekAsync(Url(), "ZZZZZZ"))).Message); }
    [Fact] public async Task Seul_l_hote_peut_exclure()
    {
        var a = await Create(); var b = await Join(a.Room); string? why = null; b.Closed += m => why = m; a.Begin(); b.Begin(); b.Kick(a.Me); await Task.Delay(150); Assert.True(a.Connected); a.Kick(b.Me); await Until(() => why != null); Assert.Contains("retiré", why); await Until(() => a.Members.Count == 1);
    }
    [Fact] public async Task L_hote_qui_part_laisse_la_main_au_suivant() { var a = await Create(); var b = await Join(a.Room); b.Begin(); await a.DisposeAsync(); await Until(() => b.IsHost); }
    [Fact] public async Task Partir_puis_revenir_rend_la_meme_place() { var a = await Create(); a.Begin(); var b = await Join(a.Room); var id = b.Me; await b.DisposeAsync(); await Until(() => a.Members.Count == 1); var c = await Join(a.Room); Assert.Equal(id, c.Me); }
    [Fact] public async Task Relancer_apres_un_plantage_ne_cree_pas_de_double()
    {
        var a = await Create(); a.Begin(); int left = 0, joined = 0; a.Left += _ => left++; a.Joined += _ => joined++; Task<RoomClient> In(string s) => RoomClient.JoinAsync(Url(), a.Room, "joueur-invite-1", "Ben", default, s);
        var b = await In("secret-1"); _open.Add(b); string? why = null; b.Closed += m => why = m; b.Begin(); await Until(() => joined == 1);
        var c = await In("secret-1"); _open.Add(c); Assert.Equal(b.Me, c.Me); Assert.Equal(2, c.Members.Count); await Until(() => left == 1 && joined == 2 && a.Members.Count == 2); await Until(() => why != null); Assert.Contains("autre fenêtre", why);
        var d = await In("un autre joueur"); _open.Add(d); Assert.NotEqual(c.Me, d.Me); Assert.True(c.Connected); // connaître l'identifiant public ne suffit pas pour prendre la place
    }
    [Fact] public async Task Seuls_les_salons_publics_sont_listes_sans_leurs_reglages() { await Create(); var p = await Create(RoomAccess.Public); var l = await RoomClient.ListAsync(Url()); Assert.Equal(p.Room, Assert.Single(l).Code); Assert.Equal("", l[0].Info.Randomizer.SettingsJson); }
    [Fact] public async Task Fermer_le_relais_previent_tout_de_suite()
    {
        var r = new RelayServer(IPAddress.Loopback, 0, true); var a = await RoomClient.CreateAsync(Url(r.Port), Info(), "joueur-hote-1", "Ava"); _open.Add(a); var b = await Join(a.Room, port: r.Port); string? why = null; b.Closed += m => why = m; b.Begin();
        await r.DisposeAsync(); await Until(() => why != null, 2000); Assert.Contains("hôte", why);
    }
    [Fact] public async Task Une_coupure_reseau_est_reparee_sans_perdre_sa_place()
    {
        // Un petit relais TCP entre l'invité et le salon, qu'on coupe net.
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var links = new List<TcpClient>(); _ = Task.Run(async () => { try { while (true) { var c = await l.AcceptTcpClientAsync(); var s = new TcpClient(); await s.ConnectAsync(IPAddress.Loopback, _relay.Port); lock (links) links.AddRange([c, s]); _ = c.GetStream().CopyToAsync(s.GetStream()); _ = s.GetStream().CopyToAsync(c.GetStream()); } } catch { } });
        var a = await Create(); a.Begin(); var b = await Join(a.Room, port: ((IPEndPoint)l.LocalEndpoint).Port); var id = b.Me; var states = new List<bool>(); b.ConnectionChanged += states.Add; b.Begin(); await Until(() => a.Members.Count == 2);
        lock (links) { foreach (var c in links) c.Dispose(); links.Clear(); }
        await Until(() => states.Count == 2, 8000); Assert.Equal([false, true], states); Assert.Equal(id, b.Me); string? got = null; b.Received += (_, _, d) => got = Encoding.UTF8.GetString(d); await Until(() => a.Members.Count == 2); a.Send(Channel.Chat, "re"u8); await Until(() => got == "re"); l.Stop();
    }
    [Fact] public async Task Un_client_trop_bavard_est_coupe()
    {
        var a = await Create(); string? why = null; a.Closed += m => why = m; a.Begin(); var big = new byte[1 << 20]; for (int i = 0; i < 20; i++) a.Send(Channel.Stream, big); await Until(() => why != null, 8000); Assert.Contains("Trop de données", why);
    }
    [Fact] public async Task Des_octets_au_hasard_ne_font_pas_tomber_le_relais()
    {
        var r = new Random(1); for (int i = 0; i < 20; i++) { using var c = new TcpClient(); await c.ConnectAsync(IPAddress.Loopback, _relay.Port); var d = new byte[r.Next(1, 9000)]; r.NextBytes(d); try { await c.GetStream().WriteAsync(d); } catch (IOException) { } }
        using var ws = new ClientWebSocket(); await ws.ConnectAsync(Url(), default); await ws.SendAsync("{\"t\":\"join\",\"room\":null}"u8.ToArray(), WebSocketMessageType.Text, true, default); var a = await Create(); Assert.Equal(6, a.Room.Length);
    }

    // Le DNS de la box garde « introuvable » en mémoire quand on cherche un tunnel tout neuf : le salon doit rester joignable.
    [Fact] public async Task Un_tunnel_neuf_se_trouve_sans_le_dns_de_la_box()
    {
        IPAddress door = IPAddress.Parse("104.16.230.132"), own = IPAddress.Parse("104.16.231.132"); var asked = new List<string>();
        Task<IPAddress[]> Box(string h, CancellationToken _) { asked.Add(h); return h == "trycloudflare.com" ? Task.FromResult<IPAddress[]>([IPAddress.IPv6Loopback, door]) : throw new SocketException(11001); }
        Assert.Equal([door, IPAddress.IPv6Loopback], await Dial.Route("a-b.trycloudflare.com", (_, _) => throw new HttpRequestException(), Box, default)); Assert.DoesNotContain("a-b.trycloudflare.com", asked);
        Assert.Equal(own, (await Dial.Route("a-b.trycloudflare.com", (_, _) => Task.FromResult<IPAddress[]>([own]), Box, default))[0]);
        Assert.Empty(Dial.Answers("{\"Status\":3}")); Assert.Equal([own], Dial.Answers("{\"Answer\":[{\"type\":5,\"data\":\"x.\"},{\"type\":1,\"data\":\"104.16.231.132\"}]}"));
    }
    [Fact] public async Task Un_refus_passager_est_retente_sauf_sur_le_reseau_local()
    {
        int n = 0; Task<int> Work() => ++n < 3 ? throw new HttpRequestException() : Task.FromResult(n);
        Assert.Equal(3, await Dial.Patient(new("wss://a.trycloudflare.com/ws"), Work, e => e is HttpRequestException, default)); n = 0;
        Assert.Equal(3, await Dial.Patient(new("wss://relais.exemple.fr/ws"), Work, e => e is HttpRequestException, default)); n = 0;
        await Assert.ThrowsAsync<HttpRequestException>(() => Dial.Patient(new("ws://127.0.0.1/ws"), Work, e => e is HttpRequestException, default)); Assert.Equal(1, n);
    }

    [Theory]
    [InlineData("mot-un-deux-trois/ABC234", "wss://mot-un-deux-trois.trycloudflare.com/ws", "ABC234")]
    [InlineData("  \"mot-un-deux-trois/abc234\" ", "wss://mot-un-deux-trois.trycloudflare.com/ws", "ABC234")]
    [InlineData("192.168.1.20:41800/ABC234", "ws://192.168.1.20:41800/ws", "ABC234")]
    [InlineData("relais.exemple.fr/ABC234", "wss://relais.exemple.fr/ws", "ABC234")]
    public void Codes_lisibles(string t, string uri, string room) { Assert.True(Invite.TryParse(t, out var i)); Assert.Equal(new(uri), i.Relay); Assert.Equal(room, i.Room); Assert.True(Invite.TryParse(i.ToString(), out var again)); Assert.Equal(i, again); }
    [Theory] [InlineData("")] [InlineData("ABC234")] [InlineData("a/b")] [InlineData("x:99999/ABC234")] [InlineData("http://a b/ABC234")] [InlineData(null)]
    public void Codes_refuses(string? t) => Assert.False(Invite.TryParse(t, out _));
    [Fact] public void Un_nom_est_nettoye() { Assert.Equal("Ava", Wire.CleanName(" A\nv\u0007a ")); Assert.Equal("Joueur", Wire.CleanName("\t")); Assert.Equal(16, Wire.CleanName(new string('x', 80)).Length); }
}
