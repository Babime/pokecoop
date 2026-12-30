using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
namespace PokeCoop.Pokemon.Tests;

/// <summary>Combat à deux d'Émeraude : préparation de la ROM, contrôle des messages, équipes remises en place.</summary>
public class DuoTests
{
    const uint Box = DuoMailbox.At, Party = 0x020244EC;
    static byte[] Mon(uint pid, int hp = 20, int species = 25) => Whole(MonCodec.EncodeGen3(Synth.Mon3(pid, species, hp, 30)));
    static byte[] Whole(byte[] m) { m[0x13] = 2; return m; }
    static byte[] Message(DuoType t, byte[] body, byte battler = 0, byte battle = 1) { var b = new byte[12 + body.Length]; b[0] = (byte)t; b[1] = battle; b[2] = battler; Synth.Put16(b, 4, body.Length); body.CopyTo(b, 12); return b; }
    static byte[] Join(params byte[][] p) => [.. p.SelectMany(x => x)];
    static byte[] StartBody()
    {
        var d = new byte[DuoMailbox.StartSize]; Synth.Put16(d, 0, 9); Synth.Put16(d, 2, 11); d[4] = 1; Synth.Put32(d, 16, 0x08215913); Mon(1).CopyTo(d, 52); for (int i = 0; i < 4; i++) Mon((uint)(10 + i)).CopyTo(d, 352 + i * 100); d[952] = d[1208] = 0xFF; return d;
    }
    static byte[][] Good() =>
    [
        Message(DuoType.Order, [0x10, 0, 200, 0]), Message(DuoType.Order, [0x0F, 33, 0, 0]), Message(DuoType.Exp, new byte[356]), Message(DuoType.End, [1, 1]), Message(DuoType.Choice, [1, 0x12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
        Message(DuoType.ExpDone, Join(Mon(1), Mon(2), new byte[100], new byte[88])), Message(DuoType.Ask, new byte[8]), Message(DuoType.Accept, Join(new byte[28], Mon(1), new byte[200])), Message(DuoType.Refuse, []), Message(DuoType.Cancel, []), Message(DuoType.Fight, new byte[356]), Message(DuoType.Item, Join([5, 5, 0, 0], Mon(1), new byte[88])), Message(DuoType.Start, StartBody()),
    ];

    [Fact] public void Un_objet_ne_change_qu_un_Pokemon_entier()
    {
        bool Ok(byte place, byte mist, byte[] mon, Action<byte[]>? change = null) { var fighter = new byte[88]; change?.Invoke(fighter); return DuoGame.WellFormed(Message(DuoType.Item, Join([place, mist, 0, 0], mon, fighter))); }
        Assert.True(Ok(0, 0, Mon(5), f => f[0x18] = 12)); Assert.False(Ok(6, 0, Mon(5))); Assert.False(Ok(0, 6, Mon(5))); Assert.False(Ok(0, 0, new byte[100])); Assert.False(Ok(0, 0, Mon(5), f => f[0x1F] = 13));
        Assert.False(DuoGame.WellFormed(Message(DuoType.Fight, [.. new byte[352], 6, 0, 0, 0]))); Assert.False(DuoGame.WellFormed(Message(DuoType.Fight, new byte[352])));
    }
    [Fact] public void Les_messages_du_jeu_passent() { foreach (var m in Good()) Assert.True(DuoGame.WellFormed(m), ((DuoType)m[0]).ToString()); }
    [Fact] public void Taille_type_et_place_inattendus_sont_refuses()
    {
        foreach (var m in Good())
        {
            for (int n = 0; n < m.Length; n += Math.Max(1, m.Length / 40)) Assert.False(DuoGame.WellFormed(m.AsSpan(0, n)));
            Assert.False(DuoGame.WellFormed([.. m, 0])); var x = (byte[])m.Clone(); x[2] = 4; Assert.False(DuoGame.WellFormed(x)); x = (byte[])m.Clone(); x[3] = 16; Assert.False(DuoGame.WellFormed(x)); x = (byte[])m.Clone(); x[0] = 13; Assert.False(DuoGame.WellFormed(x)); x[0] = 0; Assert.False(DuoGame.WellFormed(x));
        }
        Assert.False(DuoGame.WellFormed(Message(DuoType.Order, new byte[0x201])));
    }
    [Theory] // ordre qui écrirait à côté, animation ou phrase hors des tables
    [InlineData(new byte[] { 0x1E, 0, 0, 0, 2, 0, 0, 255, 0 })] [InlineData(new byte[] { 0x37, 0, 0 })] [InlineData(new byte[] { 3, 90, 20, 0 })] [InlineData(new byte[] { 5, 6, 0 })] [InlineData(new byte[] { 0x0F, 255, 255 })] [InlineData(new byte[] { 0x10, 0, 255, 255 })] [InlineData(new byte[] { 0x10, 0, 8, 0 })] [InlineData(new byte[] { 0x34, 200 })] [InlineData(new byte[] { 0x39 })] [InlineData(new byte[] { 0x10 })]
    public void Ordre_dangereux_refuse(byte[] order) => Assert.False(DuoGame.WellFormed(Message(DuoType.Order, order)));
    [Fact] public void Pokemon_abime_ou_impossible_refuse()
    {
        bool Ok(byte[] m) => DuoGame.WellFormed(Message(DuoType.Accept, Join(new byte[28], m, new byte[200]))); Assert.True(Ok(Mon(5)));
        var x = Mon(5); x[0x25] ^= 1; Assert.False(Ok(x)); x = Mon(5); x[0x13] = 3; Assert.False(Ok(x)); x = Mon(5); x[0x54] = 0; Assert.False(Ok(x)); x = Mon(5); x[0x54] = 101; Assert.False(Ok(x)); x = Mon(5); Synth.Put16(x, 0x56, 31); Assert.False(Ok(x));
        Assert.False(Ok(Mon(5, species: 412))); Assert.False(Ok(Whole(MonCodec.EncodeGen3(Synth.Mon3(5, 25, 1, 2, item: 377))))); var m = Synth.Mon3(5, 25, 1, 2); Synth.Put16(m, 0x2E, 355); Assert.False(Ok(Whole(MonCodec.EncodeGen3(m)))); Assert.False(Ok(new byte[100]));
        Assert.False(Ok(Synth.Mon3(5, 25, 1, 2))); // format non chiffré : pas ce jeu
    }
    [Fact] public void Depart_incoherent_refuse()
    {
        void Bad(Action<byte[]> f) { var d = StartBody(); f(d); Assert.False(DuoGame.WellFormed(Message(DuoType.Start, d))); }
        Bad(d => Synth.Put16(d, 0, 0)); Bad(d => Synth.Put16(d, 2, 855)); Bad(d => d[5] = 1); Bad(d => d[6] = 9); Bad(d => d[7] = 10); Bad(d => d[8] = 42); Bad(d => Synth.Put32(d, 16, 0x02000000)); Bad(d => Synth.Put32(d, 16, 0x08FFFFF0)); Bad(d => d[952] = 0); Bad(d => d.AsSpan(352, 100).Clear()); Bad(d => d.AsSpan(652, 100).Clear()); Bad(d => d[700] ^= 1);
    }
    [Fact] public void Un_message_n_entre_que_dans_le_bon_combat_et_au_bon_moment()
    {
        var m = FakeMemory.Gba(); var g = DuoGame.Create(Synth.Rom(GameSystem.GameBoyAdvance, "BPEF"), true)!; Assert.Null(DuoGame.Create(Synth.Rom(GameSystem.GameBoyAdvance, "BPEF"), false)); Assert.Null(DuoGame.Create(Synth.Rom(GameSystem.GameBoyAdvance, "BPRE"), true)); Assert.False(g.Present(m));
        m.Set32(Box, 0x314F5544); Assert.True(g.Present(m)); m.Set(Box + 14, 1); void At(DuoPhase p, DuoRole r) => m.Set(Box + 4, (byte)p, (byte)r); DuoCheck C(DuoType t) => g.Check(m, Good().First(x => x[0] == (byte)t));
        At(DuoPhase.Free, DuoRole.None); foreach (var t in new[] { DuoType.Order, DuoType.Exp, DuoType.End, DuoType.Choice, DuoType.ExpDone, DuoType.Accept, DuoType.Refuse, DuoType.Start }) Assert.Equal(DuoCheck.Ignore, C(t)); Assert.Equal((DuoCheck.Ask, DuoCheck.Cancel), (C(DuoType.Ask), C(DuoType.Cancel)));
        At(DuoPhase.Asking, DuoRole.Lead); Assert.Equal((DuoCheck.Good, DuoCheck.Good, DuoCheck.Ignore, DuoCheck.Ignore), (C(DuoType.Accept), C(DuoType.Refuse), C(DuoType.Start), C(DuoType.Order)));
        At(DuoPhase.Battle, DuoRole.Lead); Assert.Equal((DuoCheck.Good, DuoCheck.Good, DuoCheck.Ignore, DuoCheck.Ignore), (C(DuoType.Choice), C(DuoType.ExpDone), C(DuoType.Order), C(DuoType.End))); Assert.Equal((DuoCheck.Good, DuoCheck.Ignore), (C(DuoType.Item), C(DuoType.Fight)));
        At(DuoPhase.Joining, DuoRole.None); Assert.Equal((DuoCheck.Good, DuoCheck.Good), (C(DuoType.Start), C(DuoType.Order))); At(DuoPhase.Battle, DuoRole.Guest); Assert.Equal((DuoCheck.Good, DuoCheck.Good, DuoCheck.Good, DuoCheck.Ignore, DuoCheck.Ignore), (C(DuoType.Order), C(DuoType.Exp), C(DuoType.End), C(DuoType.Choice), C(DuoType.Start)));
        m.Set(Box + 14, 2); Assert.Equal(DuoCheck.Ignore, C(DuoType.Order)); Assert.Equal(DuoCheck.Bad, g.Check(m, [1, 2, 3])); var no = g.Refusal(Message(DuoType.Ask, new byte[8], battle: 7)); Assert.True(DuoGame.WellFormed(no)); Assert.Equal((byte)7, no[1]);
    }

    [Fact] public void Les_anneaux_gardent_l_ordre_et_font_le_tour()
    {
        var m = FakeMemory.Gba(); m.Set32(Box, 0x314F5544); uint tx = Box + 2512, rx = Box + 6616; var r = new Random(3); var wait = new Queue<byte[]>(); int done = 0;
        for (int k = 0; k < 400; k++)
        {
            var b = Message(DuoType.Order, new byte[r.Next(1, 500)]); r.NextBytes(b.AsSpan(12)); if (DuoMailbox.Give(m, b)) wait.Enqueue(b); else Assert.True(wait.Sum(x => x.Length) + b.Length > 4095 - 1);
            if (r.Next(3) != 0) continue; // le jeu et PokeCoop utilisent la même forme : on relit par l'autre anneau
            m.Set32(tx, m.U32(rx)); m.Set32(tx + 4, m.U32(rx + 4)); m.Write(tx + 8, m.Bytes(rx + 8, 4096)!); foreach (var g in DuoMailbox.Take(m)) { Assert.Equal(wait.Dequeue(), g); done++; } Assert.Empty(wait); m.Set32(rx + 4, m.U32(rx));
        }
        Assert.True(done > 200); m.Set32(tx, 5000); Assert.Empty(DuoMailbox.Take(m)); m.Set32(rx, 5000); Assert.False(DuoMailbox.Give(m, Good()[0]));
    }

    /// <summary>Six Pokémon à moi, les places 1, 3 et 4 engagées ; en mémoire, le trio de l'ami est à côté.</summary>
    static FakeMemory InDuo(int own, out byte[][] mine)
    {
        var m = FakeMemory.Gba(); mine = [.. Enumerable.Range(0, 6).Select(i => Mon((uint)(100 + i), i is 0 or 2 ? 0 : 20))]; m.Set32(Box, 0x314F5544); m.Set(Box + 4, (byte)DuoPhase.Battle, (byte)(own == 0 ? DuoRole.Lead : DuoRole.Guest), 0, 1); m.Set(Box + 12, (byte)own); m.Set(Box + 16, 1, 3, 4, 6);
        for (int i = 0; i < 6; i++) m.Write(Box + 60 + (uint)i * 100, mine[i]); int[] used = [1, 3, 4];
        for (int i = 0; i < 3; i++) { m.Write(Party + (uint)(own + i) * 100, mine[used[i]]); m.Write(Party + (uint)((own ^ 3) % 6 + i) * 100, Mon((uint)(900 + i), 7)); } return m;
    }
    [Theory, InlineData(0), InlineData(3)] public void L_equipe_suivie_reste_la_mienne_avec_l_etat_du_combat(int own)
    {
        var m = InDuo(own, out var mine); m.Write(Party + (uint)(own + 1) * 100, Mon(103, 0)); var p = DuoMailbox.OwnParty(m, Party, out int n)!; Assert.Equal(6, n);
        for (int i = 0; i < 6; i++) Assert.Equal(i == 3 ? Mon(103, 0) : mine[i], p.AsSpan(i * 100, 100).ToArray());
        m.Set(Box + 7, 2); Assert.Equal(mine[3], DuoMailbox.OwnParty(m, Party, out _)!.AsSpan(300, 100).ToArray()); // en cours de remise en place : la copie fait foi
    }
    [Theory, InlineData(0), InlineData(3)] public void Le_suivi_voit_un_combat_de_dresseur_et_jamais_les_pokemon_de_l_ami(int own)
    {
        var m = InDuo(own, out _); uint sb1 = 0x02025A00, sb2 = 0x02024A54; m.Set32(0x03005D8C, sb1); m.Set32(0x03005D90, sb2); m.Write(sb2, Synth.Gba("ava", 8)); m.Set32(sb2 + 0xA, 0x12345678); m.Set(sb1 + 0x234, 6); m.Set(0x020244E9, 6);
        for (int i = 0; i < 2; i++) m.Write(0x02024744 + (uint)i * 100, Mon((uint)(500 + i))); m.Set32(0x02022FEC, 0x40804D); m.Set(0x030022C0 + 0x439, 2);
        var t = GameTrackers.Create(m, Synth.Rom(GameSystem.GameBoyAdvance, "BPEF")); TrackerSnapshot s = null!; for (int i = 0; i < 3; i++) s = t.Update(i);
        Assert.Equal([100u, 101, 102, 103, 104, 105], s.Party.Select(p => p.Key)); Assert.Equal(BattleKind.Trainer, s.Battle!.Kind);
        m.Write(Party + (uint)own * 100, Mon(101, 0)); s = t.Update(9); Assert.Equal(0, s.Party[1].Hp); Assert.False(t.TryFaint(103)); // rien ne s'écrit dans une équipe mêlée
    }

    // ---- ROM ----------------------------------------------------------------------------------------------------
    static byte[] FakeRom(string code = "BPEF") => Synth.EmeraldRom(code);
    [Fact] public void La_rom_du_joueur_n_est_jamais_touchee()
    {
        var r = FakeRom(); var before = (byte[])r.Clone(); var p = DuoRom.Prepare(r)!; Assert.NotNull(p); Assert.Equal(before, r); Assert.NotSame(r, p); int changed = 0; for (int i = 0; i < 0xFF4000; i++) if (r[i] != p[i]) changed++; Assert.InRange(changed, 40, 20 * 8);
        var q = DuoRom.Quiet(r)!; Assert.True(q.AsSpan(0, 0xFF4000).SequenceEqual(r.AsSpan(0, 0xFF4000))); Assert.True(q.AsSpan(0xFF4000).SequenceEqual(p.AsSpan(0xFF4000)) || q.AsSpan(0xFF4000, 4).SequenceEqual(p.AsSpan(0xFF4000, 4)));
    }
    [Fact] public void Une_rom_inattendue_reste_telle_quelle()
    {
        Assert.Null(DuoRom.Prepare([])); Assert.Null(DuoRom.Prepare(new byte[0x1000000])); var r = FakeRom(); "BPRE"u8.CopyTo(r.AsSpan(0xAC)); Assert.Null(DuoRom.Prepare(r)); Assert.NotNull(DuoRom.Prepare(FakeRom("BPEE"))); r = FakeRom(); r[0xFF5000] = 1; Assert.Null(DuoRom.Prepare(r)); Assert.Null(DuoRom.Quiet(r)); Assert.Null(DuoRom.Prepare(FakeRom()[..0x800000]));
        var p = DuoRom.Program("bpef.bin"); int at = (int)(BitConverter.ToUInt32(p, 16 + 4) & 0xFFFFFE); r = FakeRom(); r[at + 1] = 0; Assert.Null(DuoRom.Prepare(r)); // code différent au point d'accroche : jeu trop transformé
    }
}
