using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
namespace PokeCoop.Pokemon.Tests;

/// <summary>Combat à deux de Noir 2 et de Noir : contrôle des messages, pose du programme en mémoire, suivi pendant le combat.</summary>
public class DuoGen5Tests
{
    static bool Fine(ReadOnlySpan<byte> b) => DuoGen5.WellFormed(b, DuoRam.Black2);
    const uint Box = 0x023D2000, Place = 0x023D0000; const int Party = 0x534;
    static byte[] Mon(uint pid, int hp = 20, int species = 25, int move = 33, int item = 0, int level = 12) { var m = Synth.MonDs(5, pid, species, hp, 30, level: level); Synth.Put16(m, 0x28, move); Synth.Put16(m, 0x0A, item); return MonCodec.EncodeDs(m); }
    static byte[] Team(params byte[][] mons) { var d = new byte[Party]; Synth.Put32(d, 0, 6); Synth.Put32(d, 4, (uint)mons.Length); for (int i = 0; i < mons.Length; i++) mons[i].CopyTo(d, 8 + i * 220); return d; }
    static byte[] Message(Duo5Type t, byte[] body, byte cmd = 0, byte battle = 1) { var b = new byte[8 + body.Length]; b[0] = (byte)t; b[1] = battle; Synth.Put16(b, 2, body.Length); b[4] = cmd; body.CopyTo(b, 8); return b; }
    static byte[] Net(int cmd, byte[] body) => Message(Duo5Type.Net, body, (byte)cmd);
    static byte[] Foes(int place, byte[] team) { var d = new byte[4 + Party]; Synth.Put32(d, 0, (uint)(place | Party << 8)); team.CopyTo(d, 4); return d; }
    static byte[] Order(int id, int size) { var d = new byte[4 + size]; Synth.Put16(d, 0, id); Synth.Put16(d, 2, size); return d; }
    static byte[] Foe(uint id) { var d = new byte[108]; Synth.Put32(d, 0, id); Synth.Put32(d, 4, 2); return d; }
    static byte[] Ask(int a = 171, int b = 0, byte style = 0, byte leader = 0) { var d = new byte[12]; Synth.Put16(d, 0, a); Synth.Put16(d, 2, b); d[4] = style; d[5] = leader; Synth.Put16(d, 6, 427); Synth.Put16(d, 8, 3); return d; }
    static byte[][] Good() =>
    [
        Message(Duo5Type.Ask, Ask()), Message(Duo5Type.Accept, []), Message(Duo5Type.Refuse, []), Message(Duo5Type.Cancel, []), Message(Duo5Type.Sync, [], 9), Net(0, [100, 0, 2, 0]), Net(1, new byte[32]), Net(2, Team(Mon(1), Mon(2, 0), Mon(3))), Net(3, new byte[4]),
        Net(4, Foes(3, Team(Mon(7)))), Net(5, new byte[32]), Net(6, Foe(171)), Net(7, Order(8, 330)), Net(8, new byte[4]), Message(Duo5Type.Result, [], 1),
    ];

    [Fact] public void Les_messages_du_jeu_passent() { foreach (var m in Good()) Assert.True(Fine(m), $"{(Duo5Type)m[0]} {m[4]}"); }
    [Fact] public void Taille_et_type_inattendus_sont_refuses()
    {
        foreach (var m in Good())
        {
            for (int n = 0; n < m.Length; n += Math.Max(1, m.Length / 40)) Assert.False(Fine(m.AsSpan(0, n))); Assert.False(Fine([.. m, 0]));
            foreach (var (at, v) in new (int, byte)[] { (0, 0), (0, 8), (4, 16), (6, 1) }) { var x = (byte[])m.Clone(); x[at] = v; Assert.False(Fine(x)); }
        }
    }
    [Fact] public void Valeurs_hors_des_tables_du_jeu_refusees()
    {
        foreach (var b in new[] { Message(Duo5Type.Ask, Ask(0)), Message(Duo5Type.Ask, Ask(814)), Message(Duo5Type.Ask, Ask(1, 814)), Message(Duo5Type.Ask, Ask(1, 0, 2)), Message(Duo5Type.Ask, Ask(1, 0, 0, 3)), Net(0, [100, 0, 4, 0]), Net(0, [99, 0, 0, 0]),
            Net(2, Team()), Net(2, Team(Mon(1), Mon(2), Mon(3), Mon(4))), Net(4, Foes(0, Team(Mon(1)))), Net(4, Foes(200, Team(Mon(1)))), Net(6, Foe(900)), Net(7, Order(64, 0)), Net(7, Order(8, 3000)), Net(7, [8, 0, 9, 0]), Net(8, new byte[68]), Net(8, new byte[5]) })
            Assert.False(Fine(b), Convert.ToHexString(b.AsSpan(0, Math.Min(16, b.Length))));
        var far = Foes(1, Team(Mon(1))); far[2] = 0x7F; Assert.False(Fine(Net(4, far)));      // taille recopiée telle quelle par le jeu
    }
    [Fact] public void Pokemon_abime_ou_impossible_refuse()
    {
        bool Ok(byte[] m) => Fine(Net(2, Team(Mon(1), m))); Assert.True(Ok(Mon(5))); var x = Mon(5); x[20] ^= 1; Assert.False(Ok(x));
        Assert.False(Ok(Mon(5, species: 650))); Assert.False(Ok(Mon(5, species: 0))); Assert.False(Ok(Mon(5, move: 560))); Assert.False(Ok(Mon(5, move: 0))); Assert.False(Ok(Mon(5, item: 639))); Assert.False(Ok(Mon(5, level: 0))); Assert.False(Ok(Mon(5, level: 101))); Assert.False(Ok(Mon(5, hp: 31)));
    }
    [Fact] public void Avec_tous_les_Pokémon_seuls_ceux_de_la_copie_passent()
    {
        var all = DuoRam.Black2 with { Exists = (id, form) => id is > 0 and < 1086 and not 700 && form < 2, Move = m => m is >= 0 and <= 919 and not 600 }; bool Ok(byte[] m) => DuoGen5.WellFormed(Net(2, Team(Mon(1), m)), all);
        Assert.True(Ok(Mon(5, species: 1085, move: 919))); Assert.False(Fine(Net(2, Team(Mon(5, species: 1085)))));
        foreach (var bad in new[] { Mon(5, species: 1086), Mon(5, species: 700), Mon(5, move: 920), Mon(5, move: 600), Mon(5, item: 639) }) Assert.False(Ok(bad));
    }
    [Fact] public void Un_message_n_entre_que_dans_le_bon_combat_et_au_bon_moment()
    {
        var m = FakeMemory.Ds(); var g = DuoGame.Create(Synth.Rom(GameSystem.NintendoDS, "IREO"), false)!; Assert.IsType<DuoGen5>(g); Assert.Null(DuoGame.Create(Synth.Rom(GameSystem.NintendoDS, "IRBO"), true)); Assert.False(g.Present(m)); m.Set32(Box, 0x354F5544); Assert.True(g.Present(m));
        m.Set(Box + 12, 1); void At(DuoPhase p, DuoRole r) => m.Set(Box + 4, (byte)p, (byte)r); string C() => string.Concat(Good().Select(x => g.Check(m, x) switch { DuoCheck.Good => '1', DuoCheck.Ignore => '0', DuoCheck.Ask => 'A', DuoCheck.Cancel => 'C', _ => 'X' }));
        At(DuoPhase.Free, DuoRole.None); Assert.Equal("A00C00000000000", C()); At(DuoPhase.Asking, DuoRole.Lead); Assert.Equal("A11C10000000000", C());
        At(DuoPhase.Battle, DuoRole.Lead); Assert.Equal("A00C1101101001"[..5] + "1011010010", C()); At(DuoPhase.Joining, DuoRole.Guest); Assert.Equal("A00C1" + "1111111100", C()); At(DuoPhase.Ending, DuoRole.Guest); Assert.Equal("A00C00000000001", C());
        m.Set(Box + 12, 2); Assert.Equal(DuoCheck.Ignore, g.Check(m, Good()[4])); Assert.Equal(DuoCheck.Bad, g.Check(m, [1, 2, 3])); var no = g.Refusal(Message(Duo5Type.Ask, Ask(), battle: 7)); Assert.True(Fine(no)); Assert.Equal(7, no[1]);
    }

    // ---- Pose en mémoire -----------------------------------------------------------------------------------------
    static (uint Kind, uint At, uint Back)[] HooksOf(DuoRam.Edition g) { uint P(int at) => BitConverter.ToUInt32(g.Program, at); return [.. Enumerable.Range(0, (int)P(8)).Select(i => (P(16 + i * 16), P(20 + i * 16), P(28 + i * 16)))]; }
    static DuoRam.Edition Game(string code) => DuoRam.Known(code)!;
    [Fact] public void Chaque_jeu_a_ses_tables()
    {
        Assert.Null(DuoRam.Known("IRBO")); Assert.True(DuoGen5.WellFormed(Message(Duo5Type.Ask, Ask(615)), DuoRam.Black)); Assert.False(DuoGen5.WellFormed(Message(Duo5Type.Ask, Ask(616)), DuoRam.Black)); Assert.True(DuoGen5.WellFormed(Message(Duo5Type.Ask, Ask(616)), DuoRam.Black2));
        Assert.False(DuoGen5.WellFormed(Net(2, Team(Mon(1, item: 633))), DuoRam.Black)); Assert.True(DuoGen5.WellFormed(Net(2, Team(Mon(1, item: 633))), DuoRam.Black2));
        var g = DuoGame.Create(Synth.Rom(GameSystem.NintendoDS, "IRBF"), false); Assert.IsType<DuoGen5>(g); Assert.NotEqual(g!.Id, DuoGame.Create(Synth.Rom(GameSystem.NintendoDS, "IREO"), false)!.Id);                 // Noir et Noir 2 ne se battent pas ensemble
    }
    /// <summary>Dans Noir, la liaison est en ARM : la fonction d'origine se rejoint par « bx pc », ses deux premières instructions, puis un saut à la troisième.</summary>
    [Fact] public void Une_fonction_en_ARM_garde_le_chemin_de_l_original()
    {
        var game = DuoRam.Black; var hooks = HooksOf(game); Assert.Equal([0u, 4, 4, 3, 1, 3, 3, 3, 1, 3], hooks.Select(h => h.Kind)); var m = FakeMemory.Ds(); "IRBF"u8.ToArray().CopyTo(m.Raw(0), 0x3FFE0C); byte[] old = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]; foreach (var h in hooks) m.Write(h.At, old);
        Assert.True(DuoRam.Install(m, [.. hooks.Select(_ => DuoRam.Sum(old))]));
        foreach (var h in hooks.Where(h => h.Kind == 4)) { Assert.Equal(0xE51FF004u, m.U32(h.At)); Assert.Equal(1u, m.U32(h.At + 4) & 1); Assert.Equal(0u, h.Back & 3); Assert.Equal(0x46C04778u, m.U32(h.Back)); Assert.Equal(old[..8], m.Bytes(h.Back + 4, 8)); Assert.Equal((0xE51FF004u, h.At + 8), (m.U32(h.Back + 12), m.U32(h.Back + 16))); }
    }
    [Theory, InlineData("IREO"), InlineData("IRBF")] public void Le_programme_ne_se_pose_que_dans_le_jeu_attendu(string code)
    {
        var game = Game(code); var Hooks = HooksOf(game); Assert.Equal(0x354F5544u, BitConverter.ToUInt32(game.Program)); Assert.Equal(game.Expected.Length, Hooks.Length); Assert.True(game.Program.Length <= 0x1E00); Assert.All(Hooks, h => { Assert.InRange(h.At, 0x02004000u, 0x02100000u); Assert.Equal(0u, h.At & 3); }); // toujours dans la partie fixe du jeu
        var m = FakeMemory.Ds(); Assert.False(DuoRam.Install(m)); System.Text.Encoding.ASCII.GetBytes(code).CopyTo(m.Raw(0), 0x3FFE0C); var before = (byte[])m.Raw(0).Clone(); Assert.False(DuoRam.Install(m)); Assert.Equal(before, m.Raw(0)); // code différent : rien n'est écrit
    }
    [Theory, InlineData("IREO"), InlineData("IRBF")] public void Pose_reprise_et_changement_de_version(string code)
    {
        var Hooks = HooksOf(Game(code)); var m = FakeMemory.Ds(); System.Text.Encoding.ASCII.GetBytes(code).CopyTo(m.Raw(0), 0x3FFE0C); var r = new Random(4); var orig = Hooks.Select(h => { var b = new byte[12]; r.NextBytes(b); m.Write(h.At, b); return b; }).ToArray();
        var sums = orig.Select(b => DuoRam.Sum(b)).ToArray(); m.Set(Place + 0x7000, 1); Assert.False(DuoRam.Install(m, sums)); m.Set(Place + 0x7000, 0);                                  // place prise : on n'y touche pas
        Assert.True(DuoRam.Install(m, sums)); Assert.True(DuoRam.Placed(m)); var placed = (byte[])m.Raw(0).Clone(); Assert.All(Hooks, h => Assert.NotEqual(orig[0], m.Bytes(h.At, 12)));
        m.Set32(Place + 0x1E00, 1); Assert.False(DuoRam.Placed(m)); m.Set32(Box, 0x354F5544); m.Set(Box + 4, (byte)DuoPhase.Battle); Assert.False(DuoRam.Install(m, sums));               // une autre version, en plein combat : plus tard
        m.Set(Box + 4, 0); Assert.True(DuoRam.Install(m, sums)); Assert.Equal(placed, m.Raw(0));                                                                                            // reposée sur le vrai code, jamais sur un détournement
        for (int i = 0; i < Hooks.Length; i++) m.Write(Hooks[i].At, orig[i]); Assert.False(DuoRam.Placed(m)); Assert.True(DuoRam.Install(m, sums)); Assert.Equal(placed, m.Raw(0));         // le jeu a redémarré tout seul
    }

    /// <summary>Sa mémoire va plus loin que celle de Noir 2 : à la place habituelle, un combat effacerait le programme et figerait le jeu.</summary>
    [Fact] public void Dans_la_copie_avec_tous_les_Pokémon_le_programme_se_pose_plus_haut()
    {
        var m = FakeMemory.Ds(); "IREO"u8.CopyTo(m.Raw(0).AsSpan(0x3FFE0C)); Assert.Same(DuoRam.Black2, DuoRam.Of(m)); Noir2Copie.Mark.CopyTo(m.Raw(0).AsSpan(0x3FFE00 + Noir2Copie.MarkAt)); Assert.Same(DuoRam.Black2All, DuoRam.Of(m));
        var hooks = HooksOf(DuoRam.Black2All); Assert.Equal(HooksOf(DuoRam.Black2).Select(h => (h.Kind, h.At)), hooks.Select(h => (h.Kind, h.At))); byte[] old = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]; foreach (var h in hooks) m.Write(h.At, old); uint[] sums = [.. hooks.Select(_ => DuoRam.Sum(old))];
        uint high = DuoRam.At(m); m.Set(high + 0x5073, 1); Assert.False(DuoRam.Install(m, sums)); m.Set(high + 0x5073, 0); m.Write(0x023D8000, [7, 7]); m.Write(0x023D8400, [8, 8]);                                  // expérience et voyage, déjà là
        Assert.True(DuoRam.Install(m, sums)); Assert.True(DuoRam.Placed(m)); Assert.Equal([7, 7], m.Bytes(0x023D8000, 2)); Assert.Equal([8, 8], m.Bytes(0x023D8400, 2));
        Assert.True(DuoRam.Black2All.Program.Length <= 0x1000); Assert.All(m.Bytes(0x023A9000, 0x023D3300 - 0x023A9000)!, b => Assert.Equal(0, b));
        m.Set32(high, 0x354F5544); Assert.True(DuoRam.Present(m)); DuoRam.Allow(m, DuoAllow.Trainers, 60, 300); Assert.Equal(60, m.U8(high + 8)); Assert.True(DuoRam.Give(m, Message(Duo5Type.Accept, []))); Assert.Equal(8u, m.U32(high + 100 + 8 + 8192));
    }

    // ---- Suivi ---------------------------------------------------------------------------------------------------
    [Theory, InlineData("IREO"), InlineData("IRBF")] public void Le_suivi_voit_un_combat_de_dresseur_et_jamais_les_pokemon_de_l_ami(string code)
    {
        var l = DsTracker.For(code)!; var m = FakeMemory.Ds(); const uint b = 0x02200000, setup = 0x02280000; uint tr = b + (uint)l.Trainer; for (int i = 0; i < 4; i++) m.Set16(tr + (uint)i * 2, i == 3 ? 0xFFFF : 'A' + i); m.Set32(tr + 0x10, 0x12345678);
        m.Write(b + (uint)l.Party, Team(Mon(100), Mon(101, 0), Mon(102), Mon(103))); m.Write(0x02290000, Team(Mon(900))); m.Write(0x02291000, Team(Mon(500, species: 7))); m.Write(0x02292000, Team(Mon(501, species: 8))); m.Set32(setup + 0x24, 0x02290000); m.Set32(setup + 0x28, 0x02291000); m.Set32(setup + 0x30, 0x02292000);
        m.Set32(Box, 0x354F5544); m.Set32(Box + 88, setup); var t = GameTrackers.Create(m, Synth.Rom(GameSystem.NintendoDS, code)); TrackerSnapshot s = null!; void Run(int n) { for (int i = 0; i < n; i++) s = t.Update(i); }
        Run(200); Assert.True(s.SaveLoaded); Assert.Null(s.Battle); m.Set(Box + 4, (byte)DuoPhase.Battle, (byte)DuoRole.Guest); Run(3);
        Assert.Equal((BattleKind.Trainer, BattleResult.None), (s.Battle!.Kind, s.Battle.Result)); Assert.Equal([500u, 501], s.Battle.Foes.Select(p => p.Key)); Assert.Equal([100u, 101, 102, 103], s.Party.Select(p => p.Key));
        m.Set(Box + 15, 2); m.Set(Box + 4, (byte)DuoPhase.Ending); Run(9); Assert.Equal(BattleResult.None, s.Battle!.Result);                                                                 // l’issue notée est encore celle du combat d’avant
        m.Set(Box + 15, 1); m.Set(Box + 4, 0); Run(1); Assert.Equal(BattleResult.Won, s.Battle!.Result); Run(200); Assert.Null(s.Battle);
        m.Set(Box + 4, (byte)DuoPhase.Battle); Run(2); m.Set(Box + 15, 2); m.Set(Box + 4, 0); Run(1); Assert.Equal(BattleResult.Lost, s.Battle!.Result); Run(200);
        m.Set(Box + 4, (byte)DuoPhase.Battle); Run(2); Assert.NotNull(s.Battle); m.Set(Box + 15, 6); m.Set(Box + 4, 0); Run(1); Assert.Null(s.Battle);                                       // liaison coupée : ni gagné ni perdu
    }
    [Fact] public void Une_fausse_equipe_vide_ne_remplace_pas_la_vraie()
    {
        var l = DsTracker.For("IREO")!; var m = FakeMemory.Ds(); void Card(uint b) { uint tr = b + (uint)l.Trainer; for (int i = 0; i < 4; i++) m.Set16(tr + (uint)i * 2, i == 3 ? 0xFFFF : 'A' + i); m.Set32(tr + 0x10, 0x12345678); }
        const uint real = 0x02200000, fake = 0x02180000; Card(real); m.Write(real + (uint)l.Party, Team(Mon(100), Mon(101))); var t = GameTrackers.Create(m, Synth.Rom(GameSystem.NintendoDS, "IREO")); TrackerSnapshot s = null!; void Run(int n) { for (int i = 0; i < n; i++) s = t.Update(i); }
        Run(100); Assert.Equal(2, s.Party.Count); Card(fake); m.Set32(fake + (uint)l.Party, 6); for (int i = 0; i < 100; i++) { Run(1); Assert.Equal(2, s.Party.Count); }
        m.Write(fake + (uint)l.Party, Team(Mon(100), Mon(101), Mon(102))); Run(100); Assert.Equal(3, s.Party.Count);                                     // une vraie partie chargée plus bas est bien suivie
    }
    [Fact] public void Des_PV_au_dela_du_maximum_ne_perdent_pas_l_equipe()
    {
        var m = Mon(100); Assert.True(MonCodec.TryDecodeDs(m)); BitConverter.GetBytes((ushort)36).CopyTo(m, 0x8E); BitConverter.GetBytes((ushort)33).CopyTo(m, 0x90);
        var p = MonCodec.ReadDs(MonCodec.EncodeDs(m), 5, true); Assert.Equal((33, 33), (p!.Hp, p.MaxHp));
    }
    [Fact] public void Une_fausse_fiche_de_position_est_ignoree()
    {
        var l = DsTracker.For("IREO")!; var m = FakeMemory.Ds(); void Name(uint a) { for (int i = 0; i < 4; i++) m.Set16(a + (uint)i * 2, i == 3 ? 0xFFFF : 'A' + i); }
        const uint save = 0x02200000, fake = 0x02180000, real = 0x02240000; Name(save + (uint)l.Trainer); m.Set32(save + (uint)l.Trainer + 0x10, 0x12345678); m.Write(save + (uint)l.Party, Team(Mon(100)));
        void Work(uint a, uint zone, uint x, uint z) { m.Set32(a, zone); m.Set32(a + 4, x); m.Set32(a + 12, z); Name(a + 0x20); }
        Work(fake, 262, 1540, 900); Work(real, 445, 19 * 65536 + 0x8000, 11 * 65536 + 0x8000);                                                             // la fausse, plus bas, est vue la première
        var t = GameTrackers.Create(m, Synth.Rom(GameSystem.NintendoDS, "IREO")); TrackerSnapshot s = null!; for (int i = 0; i < 200; i++) s = t.Update(i);
        Assert.Equal((445, 19f, 11f), (s.Position!.MapId, s.Position.X, s.Position.Y));
    }
}
