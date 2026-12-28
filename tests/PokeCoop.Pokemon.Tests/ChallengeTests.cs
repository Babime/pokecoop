using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon.Tests;

public class ChallengeTests
{
    static readonly MapPosition Route1 = new("kanto-gen3", 3, 19, 5, 5, 0, false, 101, "Route 1"), Route2 = Route1 with { ZoneId = 102, ZoneName = "Route 2", MapId = 20 };

    /// <summary>Un joueur simulé : son équipe, son lieu, et ce qu'il a à diffuser.</summary>
    sealed class Player
    {
        public readonly ChallengeEngine E; public readonly List<PartyMon> Party = []; public MapPosition Pos = Route1; public int Balls = 5, Badges; public string Game = "Test"; public BattleState? Battle;
        public readonly List<EncounterEntry> Out = []; public readonly List<ChallengeNotice> Notices = []; readonly string _id;
        public Player(string id, ChallengeRules r, Func<long> now) { _id = id; E = new(now); E.Start(id, r); See(new() { }, 0); }
        void See(List<PartyMon> party, int balls) => E.Observe(new("Test", 3, TrackerSupport.Full, true, _id, 1, 0, 0, 0, balls, true, Pos, party, null), Out, Notices);
        public TrackerSnapshot Snap => new(Game, 3, TrackerSupport.Full, true, _id, 1, Badges, 0, 0, Balls, Battle == null, Pos, Party.ToArray(), Battle);
        public Player Tick(int n = 1) { for (int i = 0; i < n; i++) E.Observe(Snap, Out, Notices); return this; }
        public Player Starter(uint key, int species = 4) { Balls = 0; Party.Add(Synth.Mon(key, species)); Tick(); Balls = 5; return Tick(); }
        public Player Fight(PartyMon foe, BattleResult end, MapPosition? at = null, BattleKind kind = BattleKind.Wild)
        {
            Pos = at ?? Pos; Battle = new(kind, false, [foe], BattleResult.None); Tick(3); Battle = Battle with { Result = end }; Tick(3); if (end == BattleResult.Caught && Party.Count < 6) Party.Add(foe); Tick(2); Battle = null; return Tick(3);
        }
        public void Hp(uint key, int hp) { int i = Party.FindIndex(p => p.Key == key); Party[i] = Party[i] with { Hp = hp }; }
        public EncounterEntry? Mine(string slot) => E.Entries.FirstOrDefault(e => e.PlayerId == _id && e.SlotKey == slot);
        public EncounterOutcome? Outcome(string slot) => Mine(slot)?.Outcome;
    }
    static ChallengeRules Soul => new(ChallengeMode.SoulLink, EnforceDeaths: true);
    long _t = 1000; long Now() => ++_t;
    Player New(string id, ChallengeRules r) => new(id, r, Now);
    /// <summary>Diffuse jusqu'à ce que plus personne n'ait rien à dire.</summary>
    static void Sync(params Player[] ps)
    {
        for (int k = 0; k < 10; k++)
        {
            var all = ps.Select(p => (p, Sent: p.Out.ToArray())).ToArray(); foreach (var p in ps) p.Out.Clear(); if (all.All(a => a.Sent.Length == 0)) return;
            foreach (var (from, sent) in all) foreach (var p in ps) if (p != from) p.E.Merge(sent, p.Notices); foreach (var p in ps) p.Tick();
        }
        Assert.Fail("Les joueurs n'arrêtent pas de s'envoyer des modifications.");
    }
    static string Table(Player p) => string.Join("\n", p.E.Entries.Select(e => System.Text.Json.JsonSerializer.Serialize(e)));

    [Fact]
    public void SoulLink_un_renommage_de_pokemon_lie_ne_modifie_pas_le_tableau()
    {
        var a = New("a", Soul).Starter(1);
        var b = New("b", Soul).Starter(2);
        Sync(a, b);
        var before = a.Mine("starter")!;

        a.Party[0] = a.Party[0] with { Nickname = "Nouveau" };
        a.Tick();
        Assert.Equal(before, a.Mine("starter"));
        Assert.Empty(a.Out);

        a.Party[0] = Synth.Mon(1, 5) with { Nickname = "Nouveau" };
        a.Tick();
        Assert.Equal((ushort)5, a.Mine("starter")!.Species);
        Assert.Equal(before.Nickname, a.Mine("starter")!.Nickname);
    }

    [Fact]
    public void Premiere_rencontre_capture_puis_route_utilisee()
    {
        var p = New("a", new(ChallengeMode.Nuzlocke)).Starter(1); Assert.Equal(EncounterOutcome.Caught, p.Outcome("starter"));
        p.Fight(Synth.Mon(10, 16), BattleResult.Caught); Assert.Equal((EncounterOutcome.Caught, "Route 1", (uint)10), (p.Mine("route:101")!.Outcome, p.Mine("route:101")!.SlotName, p.Mine("route:101")!.MonKey));
        p.Fight(Synth.Mon(11, 19), BattleResult.Caught); Assert.Equal((uint)10, p.Mine("route:101")!.MonKey); Assert.Equal(2, p.E.Entries.Count); Assert.Contains(p.Notices, n => n.Text.Contains("déjà utilisée"));
    }
    [Theory, InlineData(BattleResult.Won), InlineData(BattleResult.Ran), InlineData(BattleResult.FoeFled), InlineData(BattleResult.Lost)]
    public void Rencontre_ratee(BattleResult r) { var p = New("a", new(ChallengeMode.Nuzlocke)).Starter(1).Fight(Synth.Mon(10, 16), r); Assert.Equal(EncounterOutcome.Missed, p.Outcome("route:101")); }
    [Fact]
    public void Combat_disparu_sans_resultat_puis_capture_vue_en_equipe()
    {
        var p = New("a", new(ChallengeMode.Nuzlocke)).Starter(1); p.Battle = new(BattleKind.Wild, false, [Synth.Mon(10, 16)], BattleResult.None); p.Tick(5); p.Battle = null; p.Tick(20); Assert.Equal(EncounterOutcome.Pending, p.Outcome("route:101"));
        p.Tick(200); Assert.Equal(EncounterOutcome.Missed, p.Outcome("route:101")); p.Party.Add(Synth.Mon(10, 16)); p.Tick(); Assert.Equal(EncounterOutcome.Caught, p.Outcome("route:101"));
    }
    [Fact]
    public void Dresseurs_et_combats_avant_les_balls_ignores()
    {
        var p = New("a", new(ChallengeMode.Nuzlocke)); p.Balls = 0; p.Party.Add(Synth.Mon(1, 4)); p.Tick(); p.Fight(Synth.Mon(9, 16), BattleResult.Won); Assert.Null(p.Mine("route:101"));
        p.Balls = 5; p.Fight(Synth.Mon(8, 19), BattleResult.Won, null, BattleKind.Trainer); Assert.Null(p.Mine("route:101")); p.Fight(Synth.Mon(10, 16), BattleResult.Caught); Assert.Equal(EncounterOutcome.Caught, p.Outcome("route:101"));
    }
    [Fact]
    public void Doublon_par_lignee_et_chromatique()
    {
        var p = New("a", new(ChallengeMode.Nuzlocke)).Starter(1).Fight(Synth.Mon(10, 16), BattleResult.Caught);
        p.Fight(Synth.Mon(11, 17), BattleResult.Won, Route2); Assert.Null(p.Mine("route:102")); Assert.Contains(p.Notices, n => n.Text.Contains("doublon"));
        p.Fight(Synth.Mon(12, 19, shiny: true), BattleResult.Caught, Route2); Assert.Null(p.Mine("route:102")); Assert.Contains(p.Notices, n => n.Text.Contains("chromatique"));
        p.Fight(Synth.Mon(13, 19), BattleResult.Caught, Route2); Assert.Equal((uint)13, p.Mine("route:102")!.MonKey);
        var q = New("b", new(ChallengeMode.Nuzlocke, DupesClause: false)).Starter(1).Fight(Synth.Mon(10, 16), BattleResult.Caught).Fight(Synth.Mon(11, 17), BattleResult.Ran, Route2); Assert.Equal(EncounterOutcome.Missed, q.Outcome("route:102"));
    }
    [Fact]
    public void Mort_confirmee_et_oeuf_ignore()
    {
        var p = New("a", new(ChallengeMode.Nuzlocke)).Starter(1).Fight(Synth.Mon(10, 16), BattleResult.Caught); p.Hp(10, 0); p.Tick(); p.Hp(10, 5); p.Tick(5); Assert.Equal(EncounterOutcome.Caught, p.Outcome("route:101"));
        p.Hp(10, 0); p.Tick(5); Assert.Equal(EncounterOutcome.Dead, p.Outcome("route:101")); p.Party.Add(Synth.Mon(30, 133, 0, egg: true)); p.Pos = Route2; p.Tick(5); Assert.Equal(EncounterOutcome.Caught, p.Outcome("route:102"));
    }

    [Theory, InlineData(2), InlineData(3)]
    public void SoulLink_un_mort_entraine_tous_les_partenaires(int count)
    {
        var ps = Enumerable.Range(0, count).Select(i => New($"j{i}", Soul).Starter((uint)(1 + i)).Fight(Synth.Mon((uint)(10 + i), 16 + 3 * i), BattleResult.Caught)).ToArray(); Sync(ps);
        ps[0].Hp(10, 0); ps[0].Tick(5); Sync(ps);
        foreach (var p in ps) { Assert.Equal(count, p.E.Entries.Count(e => e.SlotKey == "route:101" && e.Outcome == EncounterOutcome.Dead)); Assert.Equal(Table(ps[0]), Table(p)); }
        for (int i = 1; i < count; i++) { Assert.Equal([(uint)(10 + i)], ps[i].E.PendingFaints(ps[i].Snap)); ps[i].Hp((uint)(10 + i), 0); Assert.Empty(ps[i].E.PendingFaints(ps[i].Snap)); Assert.Equal(EncounterOutcome.Caught, ps[i].Outcome("starter")); }
    }
    [Fact]
    public void SoulLink_KO_force_seulement_hors_combat_et_si_la_regle_est_active()
    {
        foreach (bool on in new[] { true, false })
        {
            var a = New("a", Soul with { EnforceDeaths = on }).Starter(1); var b = New("b", Soul with { EnforceDeaths = on }).Starter(2); Sync(a, b); a.Hp(1, 0); a.Tick(5); Sync(a, b);
            Assert.Equal(EncounterOutcome.Dead, b.Outcome("starter")); Assert.Equal(on ? 1 : 0, b.E.PendingFaints(b.Snap).Count); b.Battle = new(BattleKind.Trainer, false, [Synth.Mon(50)], BattleResult.None); Assert.Empty(b.E.PendingFaints(b.Snap));
        }
    }
    [Fact]
    public void SoulLink_rate_chez_l_un_met_les_autres_au_PC()
    {
        var a = New("a", Soul).Starter(1).Fight(Synth.Mon(10, 16), BattleResult.Caught); var b = New("b", Soul).Starter(2).Fight(Synth.Mon(11, 19), BattleResult.Ran); var c = New("c", Soul).Starter(3).Fight(Synth.Mon(12, 21), BattleResult.Caught); Sync(a, b, c);
        Assert.Equal((EncounterOutcome.Boxed, EncounterOutcome.Missed, EncounterOutcome.Boxed), (a.Outcome("route:101"), b.Outcome("route:101"), c.Outcome("route:101"))); Assert.Contains(a.Notices, n => n.Text.Contains("PC"));
        // La correction manuelle l'emporte ensuite sur l'automatisme.
        a.E.Edit(a.Mine("route:101")! with { Outcome = EncounterOutcome.Caught }, "a", a.Out); Sync(a, b, c); Assert.Equal(EncounterOutcome.Caught, a.Outcome("route:101")); Assert.Equal(Table(a), Table(c));
    }
    [Fact]
    public void SoulLink_une_mort_liee_ne_compte_que_chez_celui_qui_a_perdu_le_sien()
    {
        var r = Soul with { Lives = 5, LivesFor = LivesScope.WholeTeam }; Player P(string id, uint k) => New(id, r).Starter(k).Fight(Synth.Mon(k + 10, 16), BattleResult.Caught); var a = P("a", 1); var b = P("b", 2); var c = P("c", 3); Sync(a, b, c);
        Kill(a, 11); Sync(a, b, c); foreach (var p in new[] { b, c }) { p.Hp(p == b ? 12u : 13u, 0); p.Tick(5); } Sync(a, b, c);
        foreach (var p in new[] { a, b, c }) { Assert.Equal([1, 0, 0], new[] { "a", "b", "c" }.Select(i => p.E.Status(i).Falls)); Assert.Equal(4, p.E.Status("a").LivesLeft); }
        Assert.Equal((EncounterOutcome.Dead, "a"), (b.Mine("route:101")!.Outcome, b.Mine("route:101")!.Cause));
        Kill(b, 2); Sync(a, b, c); Assert.Equal([1, 1, 0], new[] { "a", "b", "c" }.Select(i => c.E.Status(i).Falls)); Assert.Equal(3, c.E.Status("c").LivesLeft);
    }
    [Fact]
    public void SoulLink_seul_le_premier_porte_le_rate()
    {
        var a = New("a", Soul).Starter(1); var b = New("b", Soul).Starter(2); var c = New("c", Soul).Starter(3); Sync(a, b, c); a.Fight(Synth.Mon(10, 16), BattleResult.Ran); Sync(a, b, c);
        // La zone reste ouverte aux autres : une capture y est bloquée, un raté n'y compte pas.
        b.Fight(Synth.Mon(11, 19), BattleResult.Caught); c.Fight(Synth.Mon(12, 21), BattleResult.Won); Sync(a, b, c); Assert.Contains(b.Notices, n => n.Text.Contains("pas le jouer"));
        foreach (var p in new[] { a, b, c }) Assert.Equal([1, 0, 0], new[] { "a", "b", "c" }.Select(i => p.E.Status(i).Misses));
        Assert.Equal((EncounterOutcome.Boxed, "a"), (b.Mine("route:101")!.Outcome, b.Mine("route:101")!.Cause)); Assert.Equal(EncounterOutcome.Missed, c.Outcome("route:101")); Assert.Equal(Table(a), Table(c));
    }
    [Theory, InlineData(true), InlineData(false)]
    public void SoulLink_deux_evenements_en_meme_temps_ne_comptent_qu_une_fois(bool miss)
    {
        var a = New("a", Soul).Starter(1); var b = New("b", Soul).Starter(2); Sync(a, b);
        if (miss) { b.Fight(Synth.Mon(11, 16), BattleResult.Ran); a.Fight(Synth.Mon(10, 16), BattleResult.Ran); } else { Kill(b, 2); Kill(a, 1); }
        Sync(a, b); foreach (var p in new[] { a, b }) { Assert.Equal((0, 1), miss ? (p.E.Status("a").Misses, p.E.Status("b").Misses) : (p.E.Status("a").Falls, p.E.Status("b").Falls)); Assert.Equal(Table(a), Table(p)); }
    }
    [Fact]
    public void SoulLink_corriger_une_perte_liee_efface_son_origine()
    {
        var a = New("a", Soul).Starter(1); var b = New("b", Soul).Starter(2); Sync(a, b); Kill(a, 1); Sync(a, b); Assert.Equal("a", b.Mine("starter")!.Cause);
        b.E.Edit(b.Mine("starter")! with { Outcome = EncounterOutcome.Caught }, "b", b.Out); Assert.Null(b.Mine("starter")!.Cause);
    }
    [Fact]
    public void SoulLink_lien_par_ordre_de_capture()
    {
        var r = Soul with { LinkBy = LinkBy.Order }; var a = New("a", r).Starter(1).Fight(Synth.Mon(10, 16), BattleResult.Caught, Route1); var b = New("b", r).Starter(2).Fight(Synth.Mon(11, 19), BattleResult.Caught, Route2); Sync(a, b);
        Assert.Equal(("Route 1", "Route 2"), (a.Mine("order:1")!.SlotName, b.Mine("order:1")!.SlotName)); a.Hp(10, 0); a.Tick(5); Sync(a, b); Assert.Equal(EncounterOutcome.Dead, b.Outcome("order:1"));
        b.Fight(Synth.Mon(12, 41), BattleResult.Caught, Route1); Assert.NotNull(b.Mine("order:2"));
    }
    [Fact]
    public void Starters_non_lies()
    {
        var r = Soul with { StartersLinked = false }; var a = New("a", r).Starter(1); var b = New("b", r).Starter(2); Sync(a, b); a.Hp(1, 0); a.Tick(5); Sync(a, b); Assert.Equal(EncounterOutcome.Caught, b.Outcome("starter")); Assert.Empty(b.E.PendingFaints(b.Snap));
    }
    [Theory, InlineData(TypeClause.Off, false), InlineData(TypeClause.NoSharedPrimary, false), InlineData(TypeClause.NoSharedType, true)]
    public void Types_partages(TypeClause clause, bool warned)
    {
        var r = Soul with { TypeClause = clause }; var a = New("a", r).Fight(Synth.Mon(10, 16, types: ["Normal", "Vol"]), BattleResult.Caught); var b = New("b", r).Fight(Synth.Mon(11, 41, types: ["Poison", "Vol"]), BattleResult.Caught); Sync(a, b); a.Tick(20);
        Assert.Equal(warned ? 1 : 0, a.Notices.Count(n => n.Text.Contains("partagent un type")));
    }

    [Fact]
    public void Fusion_convergente_dans_n_importe_quel_ordre()
    {
        // Mêmes dates exprès : le départage ne doit dépendre que du contenu.
        var rnd = new Random(5); var log = new List<EncounterEntry>();
        for (int i = 0; i < 60; i++) log.Add(new($"j{rnd.Next(3)}", $"route:{rnd.Next(4)}", "Route", (uint)rnd.Next(1, 9), 16, "Roucool", $"N{rnd.Next(5)}", ["Normal"], 5, (EncounterOutcome)rnd.Next(5), rnd.Next(1, 6), rnd.Next(3) == 0 ? "j1" : null));
        string? first = null;
        for (int k = 0; k < 50; k++)
        {
            var e = new ChallengeEngine(() => 0); e.Start("observateur", Soul); var l = log.OrderBy(_ => rnd.Next()).ToList(); int cut = rnd.Next(l.Count);
            e.Merge(l[..cut], []); e.Merge(l[cut..], []); e.Merge(l[..cut], []); // répétitions comprises
            var s = System.Text.Json.JsonSerializer.Serialize(e.Entries); Assert.Equal(first ??= s, s);
        }
    }
    [Fact]
    public void Horloges_decalees_une_modification_locale_passe_apres()
    {
        long slow = 10; var a = new Player("a", Soul, () => slow); var o = new List<EncounterEntry>(); a.E.Merge([new("b", "route:1", "R", 1, 16, "Roucool", "x", [], 5, EncounterOutcome.Caught, 9_000_000)], []);
        a.E.Edit(a.E.Entries.Single() with { Outcome = EncounterOutcome.Dead }, "a", o); Assert.True(o.Single().UpdatedUtcMs > 9_000_000); Assert.Equal(("a", EncounterOutcome.Dead), (a.E.Entries.Single().EditedBy, a.E.Entries.Single().Outcome));
    }
    [Fact]
    public void Sauvegarde_reprise_au_milieu_d_un_combat()
    {
        var p = New("a", Soul).Starter(1); p.Battle = new(BattleKind.Wild, false, [Synth.Mon(10, 16)], BattleResult.None); p.Tick(3); var json = p.E.Save();
        var e = new ChallengeEngine(Now); e.Load(json); Assert.Equal(json, e.Save()); Assert.True(e.Running); Assert.Equal(p.E.Rules, e.Rules);
        var ch = new List<EncounterEntry>(); p.Battle = p.Battle with { Result = BattleResult.Caught }; e.Observe(p.Snap, ch, []); Assert.Equal(EncounterOutcome.Caught, ch.Single().Outcome);
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => e.Load("{}")); Assert.ThrowsAny<System.Text.Json.JsonException>(() => e.Load("abc")); Assert.Equal(2, e.Entries.Count);
    }
    [Fact]
    public void Defi_lance_en_cours_de_partie()
    {
        var e = new ChallengeEngine(Now); e.Start("a", new(ChallengeMode.Nuzlocke)); var ch = new List<EncounterEntry>();
        e.Observe(new("T", 3, TrackerSupport.Full, true, "a", 1, 2, 0, 0, 5, true, Route1, [Synth.Mon(1, 4, met: 88), Synth.Mon(2, 16, 0, met: 101), Synth.Mon(3, 19, met: 101)], null), ch, []);
        Assert.Equal([("route:88", EncounterOutcome.Caught), ("route:101", EncounterOutcome.Dead)], ch.Select(c => (c.SlotKey, c.Outcome)));
    }

    // ---- Vies, limites, reprise -------------------------------------------------------------------------
    static void Kill(Player p, uint key) { p.Hp(key, 0); p.Tick(5); }

    [Fact]
    public void Continuer_garde_le_tableau_et_change_de_defi_repart_de_zero()
    {
        var r = new ChallengeRules(ChallengeMode.Nuzlocke); var p = New("a", r).Starter(1).Fight(Synth.Mon(10, 16), BattleResult.Caught); p.E.Meet("b", "Ben", 2); var json = p.E.Save(); var e = new ChallengeEngine(Now);
        e.Load(json); e.Continue("a", r with { Lives = 3 }); Assert.Equal((2, 3, "Ben"), (e.Entries.Count, e.Rules.Lives, e.NameOf("b"))); Assert.True(e.Running);
        e.Load(json); e.Continue("a", Soul); Assert.Empty(e.Entries); e.Load(json); e.Continue("autre", r); Assert.Empty(e.Entries); e.Load(json); e.Continue("a", new()); Assert.False(e.Running);
    }
    [Fact]
    public void Chaque_perte_coute_une_vie_puis_le_joueur_est_elimine()
    {
        var r = new ChallengeRules(ChallengeMode.Nuzlocke, Lives: 2); var a = New("a", r).Starter(1).Fight(Synth.Mon(10, 16), BattleResult.Caught); var b = New("b", r).Starter(2); Sync(a, b); Assert.Equal(2, a.E.Status("a").LivesLeft);
        Kill(a, 1); Sync(a, b); Assert.Equal((1, 1, false), (b.E.Status("a").Falls, b.E.Status("a").LivesLeft, b.E.Status("a").Out)); Assert.Equal(2, b.E.Status("b").LivesLeft); Assert.Contains(a.Notices, n => n.Text.Contains("Vies restantes : 1"));
        Kill(a, 10); Sync(a, b); Assert.Equal((true, false), (b.E.Status("a").Out, b.E.Status("a").Over)); Assert.Single(b.Notices, n => n.Text.Contains("éliminé")); Assert.Single(a.Notices, n => n.Text.Contains("Plus de vies"));
    }
    [Fact]
    public void Vies_communes_et_fin_de_course()
    {
        var r = new ChallengeRules(ChallengeMode.Nuzlocke, Lives: 2, LivesFor: LivesScope.WholeTeam); var a = New("a", r).Starter(1); var b = New("b", r).Starter(2); Sync(a, b); Kill(a, 1); Sync(a, b); Assert.Equal((1, false), (b.E.Status("b").LivesLeft, b.E.Status("b").Over));
        Kill(b, 2); Sync(a, b); Assert.True(a.E.Status("a").Over && b.E.Status("b").Over); Assert.Single(a.Notices, n => n.Text.Contains("terminée")); a.Tick(50); Assert.Single(a.Notices, n => n.Text.Contains("terminée"));
    }
    [Fact]
    public void Sans_vies_un_Pokemon_donne_ramene_dans_la_course()
    {
        var r = new ChallengeRules(ChallengeMode.Nuzlocke); var a = New("a", r).Starter(1); var b = New("b", r).Starter(2); Sync(a, b); Kill(a, 1); Sync(a, b); Assert.True(b.E.Status("a").Out); Assert.False(b.E.Status("a").Over);
        a.Party.Add(Synth.Mon(77, 25)); a.Tick(5); Sync(a, b); Assert.False(b.E.Status("a").Out); Assert.Contains(b.Notices, n => n.Text.Contains("revient dans la course"));
    }
    [Fact]
    public void Un_Pokemon_hors_tableau_perdu_compte_aussi()
    {
        var a = New("a", new(ChallengeMode.Nuzlocke, Lives: 5)).Starter(1).Fight(Synth.Mon(10, 16), BattleResult.Caught).Fight(Synth.Mon(12, 19, shiny: true), BattleResult.Caught); Assert.Equal(2, a.E.Entries.Count); Kill(a, 12); Assert.Equal(4, a.E.Status("a").LivesLeft);
    }
    [Fact]
    public void Limite_de_niveau_au_rythme_du_moins_avance()
    {
        var a = New("a", new(ChallengeMode.Nuzlocke, LevelCaps: "auto")); a.Game = "Pokémon Platine"; a.Badges = 1; a.Starter(1); Assert.Equal(22, a.E.Status("a").LevelCap); a.E.Meet("b", "Ben", 0); Assert.Equal(14, a.E.Status("a").LevelCap); a.E.Meet("b", "Ben", -1); Assert.Equal(14, a.E.Status("a").LevelCap);
        _t += 15L * 24 * 3600 * 1000; Assert.Equal(22, a.E.Status("a").LevelCap); // un ami parti depuis deux semaines ne bloque plus personne
        var u = New("a", new(ChallengeMode.Nuzlocke, LevelCaps: "auto")).Starter(1); u.Tick(20); Assert.Equal(0, u.E.Status("a").LevelCap); Assert.Single(u.Notices, n => n.Text.Contains("Limite de niveau inconnue"));
        var l = New("a", new(ChallengeMode.Nuzlocke, LevelCaps: "4, 9")).Starter(1); l.Tick(20); Assert.Single(l.Notices, n => n.Text.Contains("limite"));
    }
    [Fact]
    public void Listes_de_niveaux() { Assert.Equal([14, 22], LevelCaps.Parse("14, 22")!); foreach (var t in new[] { "", "0", "101", "a,b", null }) Assert.Null(LevelCaps.Parse(t)); Assert.Equal(0, LevelCaps.For("14,22", "?", 2)); Assert.Equal(0, LevelCaps.For("auto", "Pokémon Platine", 9)); }
    [Fact]
    public void Legendaires_et_type_unique_ne_consomment_pas_la_zone()
    {
        var a = New("a", new(ChallengeMode.Nuzlocke, NoLegendaries: true, OnlyType: "Eau")).Starter(1); a.Fight(Synth.Mon(10, 150, types: ["Eau"]), BattleResult.Ran); a.Fight(Synth.Mon(11, 16, types: ["Normal", "Vol"]), BattleResult.Won); Assert.Null(a.Mine("route:101"));
        a.Fight(Synth.Mon(12, 54, types: ["Eau"]), BattleResult.Caught); Assert.Equal((uint)12, a.Mine("route:101")!.MonKey);
    }
    [Fact]
    public void Duel_annonce_une_fois_quand_tous_ont_le_badge()
    {
        var a = New("a", new(ChallengeMode.Nuzlocke, GymDuels: true)); a.Badges = 1; a.Starter(1); a.E.Meet("b", "Ben", 0); a.Tick(5); Assert.DoesNotContain(a.Notices, n => n.Text.Contains("duel")); a.E.Meet("b", "Ben", 1); a.Tick(9); Assert.Single(a.Notices, n => n.Text.Contains("duel"));
    }
    [Fact]
    public void SoulLink_mort_pendant_l_absence_appliquee_au_retour()
    {
        var a = New("a", Soul).Starter(1); var b = New("b", Soul).Starter(2); Sync(a, b); var saved = b.E.Save(); Kill(a, 1); a.Out.Clear();
        var back = new ChallengeEngine(Now); back.Load(saved); back.Continue("b", Soul); var n = new List<ChallengeNotice>(); back.Merge(a.E.Entries, n); var ch = new List<EncounterEntry>(); back.Observe(b.Snap, ch, n);
        Assert.Equal(EncounterOutcome.Dead, ch.Single(e => e.SlotKey == "starter").Outcome); Assert.Equal([2u], back.PendingFaints(b.Snap));
    }
    [Fact]
    public void SoulLink_paire_separee_signalee_une_fois()
    {
        Player Two(string id, uint k) => New(id, Soul).Starter(k).Fight(Synth.Mon(k + 10, id == "a" ? 16 : 19), BattleResult.Caught); var a = Two("a", 1); var b = Two("b", 2); a.Tick(30); b.Tick(30); Sync(a, b); Assert.DoesNotContain(b.Notices, n => n.Text.Contains("ranges-y"));
        a.Party.RemoveAll(m => m.Key == 11); a.Tick(30); Sync(a, b); b.Tick(50); Assert.Single(b.Notices, n => n.Text.Contains("ranges-y aussi")); Assert.False(b.E.Entries.Single(e => e.PlayerId == "a" && e.SlotKey == "route:101").InTeam);
    }
    [Fact]
    public void Modeles_de_regles_distincts() => Assert.Equal(ChallengePresets.All.Length, ChallengePresets.All.Select(p => p.Rules).Distinct().Count());
}
