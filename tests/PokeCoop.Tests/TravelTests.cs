using System.Net;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Tests;

/// <summary>Déplacements après un rassemblement et Unstuck, à travers un vrai relais local et un jeu factice.</summary>
public sealed class TravelTests : IAsyncDisposable
{
    /// <summary>Un jeu dont la position tient en deux octets : 1 puis le lieu.</summary>
    sealed class Game : ITravelGame
    {
        public string Id { get; init; } = "essai"; public bool Free = true, Known = true, Home = true; public string? Shut, Wrong; public byte Spot = 1; public TravelPhase Now; public List<int> Trips = [];
        public bool Ready(IGameMemory m) => Free; public string? Stuck(IGameMemory m) => Shut; public bool HasHome(IGameMemory m) => Home;
        public byte[]? Here(IGameMemory m, out string? problem) { problem = Free ? Wrong : null; return Free && Wrong == null ? [1, Spot] : null; }
        public bool Valid(byte[] s) => s.Length == 2 && s[0] == 1;
        public bool Go(IGameMemory m, byte[]? s) { if (!Known) return false; Trips.Add(s?[1] ?? -1); Now = TravelPhase.Asked; return true; }
        public TravelPhase Phase(IGameMemory m) => Now; public void Clear(IGameMemory m) { if (Now != TravelPhase.Moving) Now = TravelPhase.None; }
    }
    sealed class NoMemory : IGameMemory { public IReadOnlyList<MemoryRegion> Regions => []; public bool Read(uint a, Span<byte> d) => false; public bool Write(uint a, ReadOnlySpan<byte> d) => false; }
    sealed record Player(RoomClient? Room, TeamControl? Team, TravelControl Travel, Game? Game, List<string> Said, List<int> Saves)
    {
        public bool Battle; public void Frames(int n = 1) { while (n-- > 0) Travel.BeforeFrame(new NoMemory(), Battle); }
        public bool Heard(string t) { lock (Said) return Said.Any(x => x.Contains(t)); }
        /// <summary>Le jeu part, puis arrive.</summary>
        public void Arrive() { Assert.Equal(TravelPhase.Asked, Game!.Now); Game.Now = TravelPhase.Moving; Frames(50); Game.Now = TravelPhase.Arrived; Frames(); }
    }

    readonly RelayServer _relay = new(IPAddress.Loopback, 0); readonly List<IAsyncDisposable> _open = []; readonly Dictionary<int, string?> _games = []; long _now;
    static async Task Until(Func<bool> f) { for (int i = 0; i < 250 && !f(); i++) await Task.Delay(20); Assert.True(f()); }
    public async ValueTask DisposeAsync() { foreach (var o in _open) await o.DisposeAsync(); await _relay.DisposeAsync(); }
    Player Make(RoomClient? r, Game? g)
    {
        var said = new List<string>(); var saves = new List<int>(); var team = r == null ? null : new TeamControl(r, () => Volatile.Read(ref _now));
        var t = new TravelControl(r, team, g, id => { lock (_games) return _games.GetValueOrDefault(id); }, () => saves.Add(g!.Trips.Count), () => Volatile.Read(ref _now)); void Hear(ChallengeNotice n) { lock (said) said.Add(n.Text); } t.Notice += Hear; if (team != null) team.Notice += Hear; return new(r, team, t, g, said, saves);
    }
    async Task<Player> Add(string name, Player? host = null, Game? game = null, bool able = true)
    {
        var url = new Uri($"ws://127.0.0.1:{_relay.Port}/ws");
        var r = host == null ? await RoomClient.CreateAsync(url, new("Salon", RoomMode.SharedWorld, RoomAccess.Invite, "Jeu", "IREO", new string('a', 40), "NintendoDS", RandomizerPlan.Off, new()), "joueur-" + name, name) : await RoomClient.JoinAsync(url, host.Room!.Room, "joueur-" + name, name);
        _open.Add(r); var p = Make(r, able ? game ?? new Game() : null); lock (_games) _games[r.Me] = p.Travel.GameId; r.Begin(); if (host != null) await Until(() => host.Room!.Members.Any(m => m.Id == r.Me)); return p;
    }
    /// <summary>Tout le monde dit oui au rassemblement proposé par le premier.</summary>
    static async Task Gather(Player from, params Player[] others)
    {
        foreach (var p in others.Append(from)) lock (p.Said) p.Said.Clear();
        from.Team!.AskRally("Ici"); foreach (var o in others) { await Until(() => o.Team!.Asked); o.Team!.Answer(true); }
        await Until(() => from.Heard("c'est parti") && others.All(o => o.Heard("c'est parti")));
        foreach (var p in others.Append(from)) lock (p.Said) p.Said.RemoveAll(t => t.Contains("c'est parti"));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task Tout_le_monde_arrive_chez_celui_qui_a_propose(bool byHost)
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); var c = await Add("Cleo", a); await Until(() => b.Room!.Members.Count == 3 && c.Room!.Members.Count == 3);
        var (lead, one, two) = byHost ? (a, b, c) : (b, a, c); lead.Game!.Spot = 42; await Gather(lead, one, two); await Until(() => lead.Heard("Reste où tu es"));
        lead.Frames(TravelControl.StillFrames + 2); foreach (var p in new[] { one, two }) await Until(() => { p.Frames(); return p.Game!.Trips.Count == 1; });
        Assert.Equal([42], one.Game!.Trips); Assert.Equal([42], two.Game!.Trips); Assert.Equal([0], one.Saves); Assert.Empty(lead.Game.Trips);   // la copie de secours précède le départ
        one.Arrive(); two.Arrive(); await Until(() => lead.Said.Count(t => t.Contains("est arrivé")) == 2); Assert.True(one.Heard("Te voilà")); Assert.False(one.Travel.Busy);
        one.Frames(20); Assert.Single(one.Game.Trips);
    }
    [Fact] public async Task La_position_est_celle_du_depart_et_attend_que_chacun_soit_libre()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); a.Game!.Free = false; b.Game!.Free = false; await Gather(a, b); a.Frames(100); a.Game.Free = true; a.Game.Spot = 5;
        for (byte i = 0; i < 40; i++) { a.Game.Spot = (byte)(10 + i / 4); a.Frames(); }                 // il marche encore
        await Task.Delay(100); b.Frames(); Assert.False(b.Travel.Busy); a.Game.Spot = 77; a.Frames(TravelControl.StillFrames + 2);
        await Until(() => b.Travel.Busy); b.Frames(100); Assert.Empty(b.Game.Trips); Assert.Empty(b.Saves); Assert.True(b.Heard("Le départ attend")); b.Game.Free = true; b.Frames(); Assert.Equal([77], b.Game.Trips);
    }
    [Fact] public async Task Personne_n_est_deplace_sans_son_accord()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a);
        void Push(string json) => a.Room!.Send(Channel.Travel, global::System.Text.Encoding.UTF8.GetBytes(json), b.Room!.Me); var spot = Convert.ToBase64String([1, 9]);
        Push($$"""{"do":"spot","id":1,"game":"essai","spot":"{{spot}}"}"""); await Task.Delay(100); b.Frames(5); Assert.Empty(b.Game!.Trips);
        // L'hôte prétend que tout le monde a dit oui.
        a.Team!.AskRally("x"); await Until(() => b.Team!.Asked); var go = $$"""{"id":{{a.Team.Current!.Id}},"kind":"Rally","from":{{a.Room!.Me}},"speed":1,"place":"","voters":[{{a.Room.Me}},{{b.Room!.Me}}],"yes":[],"no":[]}""";
        a.Room.Send(Channel.Team, global::System.Text.Encoding.UTF8.GetBytes($$"""{"do":"state","speed":1,"go":{{go}}}"""), b.Room.Me); await Until(() => b.Team!.Current == null);
        Push($$"""{"do":"spot","id":{{a.Team.Current!.Id}},"game":"essai","spot":"{{spot}}"}"""); await Task.Delay(100); b.Frames(5); Assert.Empty(b.Game.Trips); Assert.False(b.Travel.Busy);
    }
    [Theory, InlineData("{\"do\":\"spot\",\"id\":1,\"game\":\"essai\",\"spot\":\"AgI=\"}"), InlineData("{\"do\":\"spot\",\"id\":1,\"game\":\"autre\",\"spot\":\"AQI=\"}"), InlineData("{\"do\":\"spot\",\"id\":1,\"game\":\"essai\"}")]
    public async Task Une_position_inutilisable_est_refusee_et_ne_sert_qu_une_fois(string json)
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); await Gather(a, b); await Until(() => a.Heard("Reste où tu es")); void Push(string j) => a.Room!.Send(Channel.Travel, global::System.Text.Encoding.UTF8.GetBytes(j), b.Room!.Me);
        a.Frames(5); Push(json); await Until(() => b.Heard("n'est pas utilisable")); Push("{\"do\":\"spot\",\"id\":1,\"game\":\"essai\",\"spot\":\"AQI=\"}"); await Task.Delay(100); b.Frames(5); Assert.Empty(b.Game!.Trips);
    }
    [Fact] public async Task Un_endroit_impossible_ou_un_silence_ne_deplacent_personne()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); a.Game!.Wrong = "Sous l'eau."; await Gather(a, b); await Until(() => { a.Frames(); return a.Heard("Sous l'eau"); }); await Until(() => b.Heard("ne peut pas donner sa position")); Assert.False(b.Travel.Busy);
        a.Game.Wrong = null; a.Game.Free = false; await Gather(a, b); await Until(() => a.Heard("Reste où tu es")); a.Frames(); Volatile.Write(ref _now, TravelControl.WaitMs + 1); a.Frames(); await Until(() => b.Heard("occupé trop longtemps"));
        a.Game.Free = true; await Gather(a, b); await Until(() => { b.Frames(); return true; }); Volatile.Write(ref _now, 3 * TravelControl.WaitMs); b.Frames(); Assert.True(b.Heard("n'a pas donné sa position")); Assert.Empty(b.Game!.Trips);
    }
    [Fact] public async Task Celui_qui_reste_occupe_trop_longtemps_ne_part_plus()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); b.Game!.Free = false; await Gather(a, b); await Until(() => { a.Frames(); return b.Travel.Busy; }); b.Frames(); Volatile.Write(ref _now, TravelControl.WaitMs + 1); b.Frames(); Assert.False(b.Travel.Busy);
        b.Game.Free = true; b.Frames(5); Assert.Empty(b.Game.Trips); await Until(() => a.Heard("n'a pas pu te rejoindre"));
    }
    [Fact] public async Task Sans_jeu_compatible_le_rassemblement_reste_un_vote()
    {
        var a = await Add("Ava", able: false); var b = await Add("Ben", a, able: false); await Gather(a, b); a.Frames(20); b.Frames(20); await Task.Delay(80); Assert.Empty(a.Said); Assert.Empty(b.Said); Assert.False(a.Travel.Supported);
        var c = await Add("Cleo", a); await Until(() => b.Room!.Members.Count == 3); await Gather(c, a, b); await Until(() => c.Heard("à pied")); c.Frames(20); Assert.False(c.Travel.Busy);
        await Gather(a, b, c); await Until(() => c.Heard("ne peut pas donner sa position"));
    }
    [Fact] public async Task Un_seul_joueur_sans_jeu_compatible_n_empeche_pas_les_autres()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); var c = await Add("Cleo", a, able: false); await Until(() => b.Room!.Members.Count == 3); await Gather(a, b, c);
        await Until(() => { a.Frames(); b.Frames(); return b.Game!.Trips.Count == 1; }); await Until(() => a.Heard("Cleo n'a pas pu te rejoindre : son jeu ou son moteur"));
    }

    [Fact] public void Unstuck_part_apres_la_copie_de_secours()
    {
        var p = Make(null, new Game()); p.Travel.Unstuck(); p.Frames(); Assert.Equal([-1], p.Game!.Trips); Assert.Equal([0], p.Saves); p.Travel.Unstuck(); p.Frames(); Assert.True(p.Heard("déjà prévu")); p.Arrive(); Assert.True(p.Heard("Centre Pokémon")); p.Frames(20); Assert.Single(p.Game.Trips);
    }
    [Fact] public void Unstuck_dit_toujours_pourquoi_il_refuse()
    {
        void No(string text, Action<Player> set) { var p = Make(null, new Game()); set(p); p.Travel.Unstuck(); p.Frames(TravelControl.BusyFrames + 2); Assert.True(p.Heard(text), text); Assert.Empty(p.Game!.Trips); Assert.Empty(p.Saves); Assert.False(p.Travel.Busy); p.Game.Free = true; p.Frames(5); Assert.Empty(p.Game.Trips); }
        No("combat", p => { p.Battle = true; p.Game!.Free = false; }); No("occupé", p => p.Game!.Free = false); No("fermé", p => p.Game!.Shut = "Lieu fermé."); No("ne connaît pas", p => p.Game!.Home = false);
        var q = Make(null, new Game { Known = false }); q.Travel.Unstuck(); q.Frames(); Assert.True(q.Heard("trop modifié")); Assert.False(q.Travel.Busy);
        var none = Make(null, null); none.Travel.Unstuck(); Assert.True(none.Heard("n'existe pas")); none.Frames();
    }
    [Fact] public void Un_etat_recharge_ne_laisse_ni_ne_perd_un_depart()
    {
        var p = Make(null, new Game()); p.Game!.Now = TravelPhase.Asked; p.Frames(); Assert.Equal(TravelPhase.None, p.Game.Now);             // départ oublié dans un vieil état
        p.Travel.Unstuck(); p.Frames(); p.Game.Now = TravelPhase.None; p.Frames(); Assert.Equal([-1, -1], p.Game.Trips); Assert.Single(p.Saves); p.Arrive(); Assert.True(p.Heard("Centre Pokémon"));
    }
}
