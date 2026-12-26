using System.Net;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Tests;

/// <summary>Le duo à travers un vrai relais local, avec un faux jeu : demande, réglages, transport des messages et coupures.</summary>
public sealed class PartnerTests : IAsyncDisposable
{
    /// <summary>Messages : 'A' demande, 'C' retrait, 'X' abîmé, 'R' refus, le reste est bon.</summary>
    sealed class FakeDuo : IDuoGame, IGameMemory
    {
        public string Id => "faux"; public DuoPhase State; public bool Free = true, Near, Full; public byte Life; public ushort Wait; public readonly List<string> Got = []; readonly List<byte[]> _out = [];
        public void Says(string s) { lock (_out) _out.Add([.. s.PadRight(16, '.').Select(c => (byte)c)]); }
        static string Text(byte[] b) => new([.. b.Select(c => (char)c)]);
        public bool Here = true; public int Placed; public bool Present(IGameMemory m) => Here; public bool Place(IGameMemory m) { if (Here) return false; Placed++; return Here = true; } public DuoPhase Phase(IGameMemory m) => State; public bool Ready(IGameMemory m) => Free && State == DuoPhase.Free;
        public void Allow(IGameMemory m, bool t, bool l, bool near, byte life, ushort wait) { Near = near; Life = life; Wait = wait; }
        public List<byte[]> Take(IGameMemory m) { lock (_out) { var l = _out.ToList(); _out.Clear(); return l; } }
        public bool Give(IGameMemory m, byte[] b) { if (Full) return false; Got.Add(Text(b).TrimEnd('.')); return true; }
        public DuoCheck Check(IGameMemory m, byte[] b) => b[0] switch { (byte)'A' => DuoCheck.Ask, (byte)'C' => DuoCheck.Cancel, (byte)'X' => DuoCheck.Bad, _ => DuoCheck.Good };
        public byte[] Refusal(byte[] ask) => [.. "R...............".Select(c => (byte)c)];
        public bool Read(uint a, Span<byte> d) => false; public bool Write(uint a, ReadOnlySpan<byte> s) => false; public IReadOnlyList<MemoryRegion> Regions => [];
    }
    sealed class Player(RoomClient room, PartnerLink link, FakeDuo game) { public RoomClient Room = room; public PartnerLink Link = link; public FakeDuo Game = game; public bool Close = true; public int Fights; public void Frame() => Link.OnFrame(Game, (_, _) => Close); }

    readonly RelayServer _relay = new(IPAddress.Loopback, 0); readonly List<IAsyncDisposable> _open = []; readonly List<Player> _all = []; long _now;
    async Task<Player> Add(string name, Player? host = null, bool old = false)
    {
        var url = new Uri($"ws://127.0.0.1:{_relay.Port}/ws"); var r = host == null ? await RoomClient.CreateAsync(url, new("Salon", RoomMode.SharedWorld, RoomAccess.Invite, "Jeu", "BPEF", new string('a', 40), "GameBoyAdvance", RandomizerPlan.Off, new()), "joueur-" + name, name) : await RoomClient.JoinAsync(url, host.Room.Room, "joueur-" + name, name);
        _open.Add(r); var g = new FakeDuo(); if (old) _old.Add(r.Me); var p = new Player(r, new(r, g, id => _old.Contains(id) ? null : "faux", () => Volatile.Read(ref _now)), g); p.Link.FirstFight += () => p.Fights++; r.Begin(); _all.Add(p);
        await Until(() => _all.All(x => x.Room.Members.Count == _all.Count)); return p;
    }
    readonly HashSet<int> _old = [];
    static async Task Until(Func<bool> f) { for (int i = 0; i < 250 && !f(); i++) await Task.Delay(20); Assert.True(f()); }
    async Task Frames(Func<bool> f) { for (int i = 0; i < 250 && !f(); i++) { foreach (var p in _all) p.Frame(); await Task.Delay(10); } Assert.True(f()); }
    async Task<(Player A, Player B)> Pair()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); a.Link.Invite(b.Room.Me); await Until(() => b.Link.Question == (PartnerQuestion.Partner, a.Room.Me)); b.Link.Answer(true); await Until(() => a.Link.Partner == b.Room.Me && b.Link.Partner == a.Room.Me); return (a, b);
    }
    public async ValueTask DisposeAsync() { foreach (var o in _open) await o.DisposeAsync(); await _relay.DisposeAsync(); }

    [Fact] public async Task On_devient_partenaires_puis_on_se_separe()
    {
        var (a, b) = await Pair(); Assert.Equal((-1, PartnerQuestion.None), (a.Link.Invited, b.Link.Question.Kind)); b.Link.Split(); Assert.Equal(-1, b.Link.Partner); await Until(() => a.Link.Partner == -1);
    }
    [Fact] public async Task Refus_silence_et_demande_retiree()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); a.Link.Invite(b.Room.Me); await Until(() => b.Link.Question.Kind == PartnerQuestion.Partner); b.Link.Answer(false); await Until(() => a.Link.Invited == -1); Assert.Equal((-1, -1), (a.Link.Partner, b.Link.Partner));
        a.Link.Invite(b.Room.Me); await Until(() => b.Link.Question.Kind == PartnerQuestion.Partner); a.Link.Split(); await Until(() => b.Link.Question.Kind == PartnerQuestion.None);
        a.Link.Invite(b.Room.Me); await Until(() => b.Link.Question.Kind == PartnerQuestion.Partner); Volatile.Write(ref _now, PartnerLink.QuestionMs + 1); await Frames(() => a.Link.Invited == -1 && b.Link.Question.Kind == PartnerQuestion.None); Assert.Equal(-1, b.Link.Partner);
    }
    [Fact] public async Task Deux_demandes_croisees_valent_accord()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); a.Link.Invite(b.Room.Me); b.Link.Invite(a.Room.Me); await Until(() => a.Link.Partner == b.Room.Me && b.Link.Partner == a.Room.Me); await Task.Delay(100); Assert.Equal((b.Room.Me, a.Room.Me), (a.Link.Partner, b.Link.Partner));
    }
    [Fact] public async Task Un_troisieme_joueur_ne_s_invite_pas_et_un_depart_defait_le_duo()
    {
        var (a, b) = await Pair(); var c = await Add("Cleo", a); c.Link.Invite(a.Room.Me); await Until(() => c.Link.Invited == -1); Assert.Equal(b.Room.Me, a.Link.Partner); Assert.Equal(PartnerQuestion.None, a.Link.Question.Kind);
        c.Room.Send(Channel.Duo, new byte[32], a.Room.Me); c.Room.SendJson(Channel.Partner, new { @do = "end" }, a.Room.Me); await Task.Delay(100); a.Frame(); Assert.Empty(a.Game.Got); Assert.Equal(b.Room.Me, a.Link.Partner);
        await b.Room.DisposeAsync(); await Until(() => a.Link.Partner == -1);
    }
    [Fact] public async Task Une_version_plus_ancienne_ne_se_propose_pas()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a, old: true); Assert.False(a.Link.Suits(b.Room.Me)); a.Link.Invite(b.Room.Me); Assert.Equal(-1, a.Link.Invited);
        b.Room.SendJson(Channel.Partner, new { @do = "ask" }, a.Room.Me); await Task.Delay(100); Assert.Equal(PartnerQuestion.None, a.Link.Question.Kind);
    }
    [Fact] public async Task Les_reglages_sont_communs_et_un_message_absurde_ne_change_rien()
    {
        var (a, b) = await Pair(); var r = new PartnerRules(PartnerReach.Zone, true, false, true); b.Link.SetRules(r); await Until(() => a.Link.Rules == r); a.Link.SetRules(r with { Reach = PartnerReach.Anywhere }); await Until(() => b.Link.Rules.Reach == PartnerReach.Anywhere);
        foreach (var bad in new object[] { new { @do = "beat", rules = new { reach = 77 }, rev = 9 }, new { @do = "beat", rules = new { reach = "Lune" }, rev = 9 }, new { @do = "beat", rules = new { trainers = false }, rev = int.MaxValue }, new { @do = (string?)null }, new[] { 1 } }) b.Room.SendJson(Channel.Partner, bad, a.Room.Me);
        b.Room.Send(Channel.Partner, [1, 2, 3], a.Room.Me); await Task.Delay(150); Assert.Equal(b.Link.Rules, a.Link.Rules); Assert.Equal(b.Room.Me, a.Link.Partner);
    }
    [Fact] public async Task Les_messages_arrivent_dans_l_ordre_et_attendent_la_place()
    {
        var (a, b) = await Pair(); await Frames(() => a.Game.Near && a.Game.Life > 0 && b.Game.Near); a.Close = false; a.Frame(); Assert.False(a.Game.Near); Assert.True(a.Game.Life > 0); a.Close = true;
        a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => b.Game.Got.Count == 1); Assert.Equal((1, 0), (a.Fights, b.Fights)); Assert.True(a.Link.Busy); b.Game.State = DuoPhase.Joining; b.Game.Says("oui"); await Frames(() => a.Game.Got.Contains("oui"));
        b.Game.Full = true; for (int i = 0; i < 20; i++) a.Game.Says("n" + i); await Frames(() => true); await Task.Delay(50); b.Frame(); Assert.Single(b.Game.Got); b.Game.Full = false; await Frames(() => b.Game.Got.Count == 21); Assert.Equal(["A", .. Enumerable.Range(0, 20).Select(i => "n" + i)], b.Game.Got); Assert.Equal(1, b.Fights);
        foreach (var p in _all) p.Game.State = DuoPhase.Free; await Frames(() => !a.Link.Busy && !b.Link.Busy); b.Game.Got.Clear(); a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => b.Game.Got.Count == 1); Assert.Equal(1, a.Fights); // la copie de secours ne se fait qu'une fois
    }
    [Fact] public async Task Demander_avant_chaque_combat()
    {
        var (a, b) = await Pair(); a.Link.SetRules(new(Ask: true)); await Until(() => b.Link.Rules.Ask); ushort auto = 180; await Frames(() => a.Game.Wait > auto);
        a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => b.Link.Question == (PartnerQuestion.Battle, a.Room.Me)); Assert.Empty(b.Game.Got); b.Link.Answer(true); await Frames(() => b.Game.Got.Count == 1); Assert.Equal(PartnerQuestion.None, b.Link.Question.Kind);
        a.Game.State = DuoPhase.Free; a.Frame(); a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => b.Link.Question.Kind == PartnerQuestion.Battle); b.Link.Answer(false); await Frames(() => a.Game.Got.Contains("R")); Assert.Single(b.Game.Got);
        a.Game.State = DuoPhase.Free; a.Frame(); a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => b.Link.Question.Kind == PartnerQuestion.Battle); a.Game.Says("C"); a.Game.State = DuoPhase.Free; await Frames(() => b.Link.Question.Kind == PartnerQuestion.None); Assert.Single(b.Game.Got);
    }
    [Fact] public async Task Un_ami_occupe_refuse_tout_de_suite()
    {
        var (a, b) = await Pair(); b.Game.Free = false; a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => a.Game.Got.Contains("R")); Assert.Empty(b.Game.Got); Assert.False(b.Link.Busy);
        a.Game.State = DuoPhase.Free; a.Game.Got.Clear(); a.Frame(); b.Game.Free = true; foreach (var p in _all) { p.Game.Says("A"); p.Game.State = DuoPhase.Asking; } await Frames(() => a.Game.Got.Contains("R") && b.Game.Got.Contains("R")); // les deux au même instant : chacun son combat
    }
    [Fact] public async Task Le_programme_se_pose_avec_un_partenaire_et_personne_n_attend_avant()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); b.Game.Here = false; Assert.False(b.Link.Place(b.Game)); a.Link.Invite(b.Room.Me); await Until(() => b.Link.Question.Kind == PartnerQuestion.Partner); b.Link.Answer(true); await Until(() => a.Link.Partner == b.Room.Me);
        a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => a.Game.Got.Contains("R")); Assert.Empty(b.Game.Got); a.Game.State = DuoPhase.Free; a.Game.Got.Clear(); a.Frame();
        Assert.True(b.Link.Place(b.Game)); Assert.False(b.Link.Place(b.Game)); a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => b.Game.Got.Count == 1); Assert.Empty(a.Game.Got);
    }
    [Theory, InlineData("abime"), InlineData("saut"), InlineData("silence"), InlineData("depart"), InlineData("separation")]
    public async Task Une_coupure_libere_les_deux_jeux(string how)
    {
        var (a, b) = await Pair(); a.Game.Says("A"); a.Game.State = DuoPhase.Battle; await Frames(() => b.Game.Got.Count == 1); b.Game.State = DuoPhase.Battle; await Frames(() => a.Link.Busy && b.Link.Busy && b.Game.Life > 0);
        switch (how)
        {
            case "abime": a.Game.Says("X"); break;
            case "saut": a.Room.Send(Channel.Duo, [99, 0, 0, 0, .. new byte[16]], b.Room.Me); break;
            case "silence": Volatile.Write(ref _now, PartnerLink.SilenceMs + 1); break;
            case "depart": await a.Room.DisposeAsync(); break;
            case "separation": a.Link.Split(); break;
        }
        await Frames(() => b.Game.Life == 0 && (how == "depart" || a.Game.Life == 0)); Assert.Single(b.Game.Got);
        if (how is "depart" or "separation") { Assert.Equal(-1, b.Link.Partner); return; }
        foreach (var p in _all) p.Game.State = DuoPhase.Free; await Frames(() => a.Game.Near && b.Game.Near && a.Game.Life > 0 && b.Game.Life > 0); // toujours partenaires : le prochain combat peut se jouer à deux
        a.Game.Says("A"); a.Game.State = DuoPhase.Asking; await Frames(() => b.Game.Got.Count == 2);
    }
}
