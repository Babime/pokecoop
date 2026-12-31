using System.Net;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Tests;

/// <summary>Vote de vitesse et rassemblement, à travers un vrai relais local.</summary>
public sealed class TeamTests : IAsyncDisposable
{
    readonly RelayServer _relay = new(IPAddress.Loopback, 0); readonly List<IAsyncDisposable> _open = []; long _now;
    sealed record Player(RoomClient Room, TeamControl Team, List<string> Said);
    async Task<Player> Add(string name, Player? host = null, SpeedRule rule = SpeedRule.Vote, int top = 3, bool same = false)
    {
        var url = new Uri($"ws://127.0.0.1:{_relay.Port}/ws");
        var r = host == null ? await RoomClient.CreateAsync(url, new("Salon", RoomMode.SharedWorld, RoomAccess.Invite, "Jeu", "BPRE", new string('a', 40), "GameBoyAdvance", RandomizerPlan.Off, new(), RunId: "0123456789abcdef", OwnSave: true, Speed: rule, TopSpeed: top, SameSpeed: same), "joueur-" + name, name) : await RoomClient.JoinAsync(url, host.Room.Room, "joueur-" + name, name);
        _open.Add(r); var p = new Player(r, new(r, () => Volatile.Read(ref _now)), []); p.Team.Notice += n => { lock (p.Said) p.Said.Add(n.Text); }; r.Begin(); if (host != null) await Until(() => host.Room.Members.Any(m => m.Id == r.Me)); return p;
    }
    static async Task Until(Func<bool> f) { for (int i = 0; i < 250 && !f(); i++) await Task.Delay(20); Assert.True(f()); }
    static bool Heard(Player p, string text) { lock (p.Said) return p.Said.Any(t => t.Contains(text)); }
    public async ValueTask DisposeAsync() { foreach (var o in _open) await o.DisposeAsync(); await _relay.DisposeAsync(); }

    [Fact] public async Task La_course_et_la_vitesse_du_salon_arrivent_a_l_invite()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); Assert.Equal(("0123456789abcdef", true, SpeedRule.Vote, 3), (b.Room.Info.RunId, b.Room.Info.OwnSave, b.Room.Info.Speed, b.Room.Info.TopSpeed));
    }
    [Fact] public async Task L_hote_fixe_le_MultiXP_de_tout_le_salon()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); Assert.Equal(-1, b.Room.Info.MultiXp); // par défaut, chacun le sien
        a.Team.SetMultiXp(75); await Until(() => a.Room.Info.MultiXp == 75 && b.Room.Info.MultiXp == 75 && Heard(b, "75 %"));
        b.Team.SetMultiXp(0); await Task.Delay(100); Assert.Equal(75, a.Room.Info.MultiXp); // un invité ne change rien
        var c = await Add("Cleo", a); Assert.Equal(75, c.Room.Info.MultiXp); Assert.Equal(SpeedRule.Vote, c.Room.Info.Speed);
        a.Team.SetMultiXp(-1); await Until(() => b.Room.Info.MultiXp == -1 && c.Room.Info.MultiXp == -1);
    }
    [Fact] public async Task L_hote_choisit_les_categories_de_tout_le_salon()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); Assert.False(b.Room.Info.MoveSplit);
        a.Team.SetMoveSplit(true); await Until(() => a.Room.Info.MoveSplit && b.Room.Info.MoveSplit && Heard(b, "modernes"));
        b.Team.SetMoveSplit(false); await Task.Delay(100); Assert.True(a.Room.Info.MoveSplit); // un invité ne change rien
        var c = await Add("Cleo", a); Assert.True(c.Room.Info.MoveSplit); a.Team.SetMoveSplit(false); await Until(() => !b.Room.Info.MoveSplit && !c.Room.Info.MoveSplit);
        Assert.False(Wire.Unpack<RoomInfo>("{\"name\":\"Salon\",\"mode\":\"SharedWorld\"}"u8)!.MoveSplit); // un hôte plus ancien
    }
    [Fact] public async Task Les_places_du_tableau_suivent_l_ordre_d_arrivee_et_restent()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); await Until(() => b.Room.Info.Seats?.Length == 2); var c = await Add("Cleo", a); await Until(() => c.Room.Info.Seats?.Length == 3);
        string Id(Player p) => p.Room.Members.First(m => m.Id == p.Room.Me).PlayerId; string[] order = [Id(a), Id(b), Id(c)];
        foreach (var p in new[] { a, b, c }) Assert.Equal(order, p.Room.Info.Seats!);
        a.Team.SetMultiXp(50); await b.Room.DisposeAsync(); await Until(() => a.Room.Members.Count == 2 && c.Room.Info.MultiXp == 50); Assert.Equal(order, c.Room.Info.Seats!);
        Assert.Equal(order, Seats.Order(c.Room.Info.Seats, order.Reverse(), c.Room.Members, c.Room.Host));
    }
    [Fact] public void Une_course_reprise_garde_ses_places_meme_avec_un_autre_hote()
    {
        Assert.Equal(["ava"], Seats.Open("ava", null)); Assert.Equal(["ava", "ben"], Seats.Open("ben", ["ava", "ben"])); Assert.Equal(["ava", "ben", "cleo"], Seats.Add(["ava", "ben"], ["cleo", "ava"]));
        // Sans places connues : l'hôte, l'ordre d'arrivée, puis les absents.
        Assert.Equal(["ben", "ava", "zed"], Seats.Order(null, ["zed", "ava", "ben", "ava"], [new(3, "ava", "Ava"), new(5, "ben", "Ben")], 5));
        Assert.Equal(Seats.Max, Seats.Clean([.. Enumerable.Range(0, 99).Select(i => "j" + i), null!, "", new string('x', 65)]).Length);
    }
    [Fact] public void Un_salon_d_une_ancienne_version_laisse_chacun_regler_son_MultiXP()
    {
        var info = Wire.Unpack<RoomInfo>("{\"name\":\"Salon\",\"mode\":\"SharedWorld\",\"speed\":\"Vote\"}"u8); Assert.Equal((-1, "0.1.0"), (info!.MultiXp, info.AppVersion));
    }
    [Fact] public void Un_salon_d_une_ancienne_version_ne_cale_pas_la_vitesse() => Assert.False(Wire.Unpack<RoomInfo>("{\"name\":\"Salon\",\"mode\":\"SharedWorld\",\"speed\":\"Vote\"}"u8)!.SameSpeed);
    [Fact] public async Task Accelerer_demande_l_accord_de_tous_et_ralentir_jamais()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); var c = await Add("Cleo", a); await Until(() => c.Room.Members.Count == 3 && b.Room.Members.Count == 3);
        b.Team.AskSpeed(5); await Until(() => a.Team.Asked && c.Team.Asked); Assert.Equal(3, a.Team.Current!.Speed); Assert.False(b.Team.Asked); // celui qui demande est d'accord, et la limite du salon s'applique
        a.Team.Answer(true); await Task.Delay(100); Assert.Equal(1, a.Team.Speed); c.Team.Answer(true); await Until(() => a.Team.Speed == 3 && b.Team.Speed == 3 && c.Team.Speed == 3); Assert.Null(b.Team.Current);
        c.Team.AskSpeed(1); await Until(() => a.Team.Speed == 1 && b.Team.Speed == 1); Assert.Null(a.Team.Current);
    }
    [Fact] public async Task Un_non_un_silence_ou_un_depart_gardent_la_vitesse()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); a.Team.AskSpeed(2); await Until(() => b.Team.Asked); b.Team.Answer(false); await Until(() => a.Team.Current == null && b.Team.Current == null); Assert.True(Heard(a, "a dit non"));
        a.Team.AskSpeed(2); await Until(() => b.Team.Asked); a.Team.Tick(); Assert.NotNull(a.Team.Current); Volatile.Write(ref _now, TeamControl.VoteMs); a.Team.Tick(); await Until(() => b.Team.Current == null); Assert.True(Heard(a, "n'a pas répondu"));
        a.Team.AskSpeed(2); await Until(() => b.Team.Asked); await b.Room.DisposeAsync(); await Until(() => a.Team.Current == null); Assert.True(Heard(a, "est parti")); Assert.Equal(1, a.Team.Speed);
    }
    [Fact] public async Task Redemander_la_meme_vitesse_ne_relance_pas_le_vote_et_arreter_l_annule()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a);
        a.Team.AskSpeed(3);
        await Until(() => b.Team.Asked);
        var id = a.Team.Current!.Id;
        a.Team.AskSpeed(3);
        Assert.Equal(id, a.Team.Current!.Id);
        Assert.False(Heard(a, "Une question est déjà posée"));

        b.Team.AskSpeed(1);
        await Until(() => a.Team.Current == null && b.Team.Current == null);
        Assert.Equal(1, a.Team.Speed);
        a.Team.AskSpeed(1);
        Assert.Null(a.Team.Current);
    }
    [Fact] public async Task Regle_directe_coupee_et_changement_en_cours_de_partie()
    {
        var a = await Add("Ava", rule: SpeedRule.Direct, top: 4); var b = await Add("Ben", a); b.Team.AskSpeed(4); await Until(() => a.Team.Speed == 4 && b.Team.Speed == 4);
        b.Team.SetRule(SpeedRule.Off, 2); await Task.Delay(100); Assert.Equal(SpeedRule.Direct, a.Team.Rule); // seul l'hôte décide de la règle
        a.Team.SetRule(SpeedRule.Off, 2); await Until(() => b.Team.Rule == SpeedRule.Off && b.Team.Speed == 1); b.Team.AskSpeed(2); await Until(() => Heard(b, "coupé dans ce salon")); Assert.Equal(1, a.Team.Speed);
        a.Team.SetRule(SpeedRule.Direct, 2); await Until(() => b.Team.Rule == SpeedRule.Direct && a.Team.Rule == SpeedRule.Direct); Assert.Equal(1, b.Team.Speed); // l'ancienne vitesse ne revient pas toute seule
    }
    [Fact] public async Task Le_salon_se_cale_sur_le_PC_le_plus_lent_et_un_nouvel_hote_continue()
    {
        var a = await Add("Ava", rule: SpeedRule.Direct, same: true); var b = await Add("Ben", a); var c = await Add("Cleo", a); await Until(() => b.Room.Members.Count == 3 && c.Room.Members.Count == 3);
        void Second(Player host) => host.Team.Balance([(a.Room.Me, 8), (b.Room.Me, 5), (c.Room.Me, 2.2)]);
        a.Team.AskSpeed(3); await Until(() => c.Team.Speed == 3); b.Team.Balance([(1, 1.2)]); b.Team.Balance([(1, 1.2)]); Assert.Equal(0, b.Team.Limit.Speed); // un invité ne décide pas
        Second(a); Second(a); await Until(() => b.Team.Limit == (2, c.Room.Me) && c.Team.Limit == (2, c.Room.Me)); Assert.Equal(3, b.Team.Speed); // la vitesse demandée est gardée
        var d = await Add("Dan", a); await Until(() => d.Team.Limit.Speed == 2);
        await a.Room.DisposeAsync(); await Until(() => b.Room.IsHost); Assert.Equal(2, b.Team.Limit.Speed); Second(b); Assert.Equal(2, b.Team.Limit.Speed);
        b.Team.SetRule(SpeedRule.Direct, 3); await Until(() => !c.Team.Same && c.Team.Limit.Speed == 0); Second(b); Second(b); Assert.Equal(0, b.Team.Limit.Speed);
    }
    [Fact] public async Task Sans_l_option_personne_n_est_ralenti() { var a = await Add("Ava", rule: SpeedRule.Direct); a.Team.AskSpeed(3); for (int i = 0; i < 5; i++) a.Team.Balance([(1, 1.5)]); Assert.Equal((0, 0), a.Team.Limit); Assert.Equal(3, a.Team.Speed); }
    [Fact] public async Task Un_arrivant_recoit_la_vitesse_et_ne_bloque_pas_la_question_en_cours()
    {
        var a = await Add("Ava", rule: SpeedRule.Direct); a.Team.AskSpeed(3); await Until(() => a.Team.Speed == 3); var b = await Add("Ben", a); await Until(() => b.Team.Speed == 3);
        a.Team.AskRally("Bourg Palette"); await Until(() => b.Team.Asked); var c = await Add("Cleo", a); await Until(() => c.Team.Current != null); Assert.False(c.Team.Asked); c.Team.Answer(true); b.Team.Answer(true); await Until(() => a.Team.Current == null && c.Team.Current == null); Assert.True(Heard(c, "c'est parti"));
    }
    [Fact] public async Task Rassemblement_pas_encore_puis_pret()
    {
        var a = await Add("Ava"); var b = await Add("Ben", a); b.Team.AskRally("Arène"); await Until(() => a.Team.Asked); a.Team.Answer(false); await Until(() => b.Team.Current is { No.Length: 1 }); Assert.Equal("Arène", b.Team.Current!.Place);
        a.Team.Answer(true); await Until(() => b.Team.Current == null && Heard(b, "prêt")); b.Team.AskRally(""); await Until(() => a.Team.Asked); b.Team.Cancel(); await Until(() => a.Team.Current == null && Heard(a, "annulé"));
    }
    [Fact] public async Task Le_nouvel_hote_reprend_la_vitesse_et_la_question()
    {
        var a = await Add("Ava", rule: SpeedRule.Direct); var b = await Add("Ben", a); var c = await Add("Cleo", a); await Until(() => b.Room.Members.Count == 3 && c.Room.Members.Count == 3);
        a.Team.AskSpeed(2); await Until(() => b.Team.Speed == 2 && c.Team.Speed == 2); b.Team.AskRally("Ligue"); await Until(() => c.Team.Asked && b.Team.Current != null);
        await a.Room.DisposeAsync(); await Until(() => b.Room.IsHost && b.Room.Members.Count == 2 && c.Room.Host == b.Room.Me); Assert.Equal(2, b.Team.Speed); await Until(() => b.Team.Current is { Voters.Length: 2 });
        c.Team.Answer(true); await Until(() => b.Team.Current == null && c.Team.Current == null); Assert.True(Heard(c, "c'est parti")); c.Team.AskSpeed(1); await Until(() => b.Team.Speed == 1 && c.Team.Speed == 1);
    }
}
