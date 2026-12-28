using PokeCoop.Core.Emulation;
using Xunit;
namespace PokeCoop.Tests;

/// <summary>Musique à vitesse normale en accéléré : tempo GBA, alarme DS, étirement et vitesse mesurée, sans ROM ni moteur.</summary>
public sealed class SteadyMusicTests
{
    const uint Info = 0x03001000, Effects = 0x03002000, Music = 0x03003000, Tracks = 0x02010000, Magic = 0x68736D53;
    sealed class Ram : IGameMemory
    {
        readonly byte[] _w = new byte[0x40000], _i = new byte[0x8000]; public IReadOnlyList<MemoryRegion> Regions => [];
        Span<byte> At(uint a, int n) => a >> 24 == 2 ? _w.AsSpan((int)(a - 0x02000000), n) : a >> 24 == 3 ? _i.AsSpan((int)(a - 0x03000000), n) : default;
        public bool Read(uint a, Span<byte> d) { var s = At(a, d.Length); if (s.IsEmpty) { d.Clear(); return false; } s.CopyTo(d); return true; }
        public bool Write(uint a, ReadOnlySpan<byte> v) { var s = At(a, v.Length); if (s.IsEmpty) return false; v.CopyTo(s); return true; }
        public void W32(uint a, uint v) => Write(a, BitConverter.GetBytes(v));
    }
    static Ram Gba(int tempo = 100)
    {
        var m = new Ram(); m.W32(0x03007FF0, Info); m.W32(Info, Magic); m.W8(Info + 6, 5); m.W32(Info + 36, Effects); m.W32(Effects + 60, Music);
        foreach (var p in new[] { Effects, Music }) { m.W32(p + 52, Magic); m.W16(p + 28, (ushort)tempo); m.W16(p + 30, 256); m.W16(p + 32, (ushort)tempo); }
        m.W32(Music + 44, Tracks); m.W8(Music + 8, 4); return m;
    }

    [Theory] [InlineData(3)] [InlineData(2)] [InlineData(4.7)] [InlineData(0.5)]
    public void Le_tempo_gba_ralentit_sans_deriver(double speed)
    {
        var m = Gba(); var t = new M4aTempo(); long total = 0; for (int i = 0; i < 6000; i++) { Assert.True(t.Apply(m, speed)); total += m.U16(Music + 32); }
        Assert.InRange(total, 6000 * 100 / speed - 2, 6000 * 100 / speed + 2); Assert.Equal(100, m.U16(Effects + 32));
        t.Release(m); Assert.Equal(100, m.U16(Music + 32));
    }
    [Fact] public void Un_jeu_gba_sans_ce_lecteur_n_est_pas_modifie()
    {
        var m = Gba(); m.W32(Info, 0x12345678); Assert.False(new M4aTempo().Apply(m, 3)); Assert.Equal(100, m.U16(Music + 32)); Assert.False(new M4aTempo().Apply(new Ram(), 3));
    }
    [Fact] public void Une_note_gba_met_trois_fois_plus_d_images_a_s_eteindre()
    {
        var m = Gba(); var t = new M4aTempo(); uint c = Info + 80, fx = c + 64; foreach (var x in new[] { c, fx }) { m.W8(x, 2); m.W8(x + 9, 200); } m.W32(c + 44, Tracks + 80); m.W32(fx + 44, 0x02020000);
        for (int i = 0; i < 31; i++) { t.Apply(m, 3); foreach (var x in new[] { c, fx }) m.W8(x + 9, (byte)(m.U8(x + 9) - 1)); }
        t.Apply(m, 3); Assert.InRange(m.U8(c + 9), 189, 191); Assert.Equal(169, m.U8(fx + 9));   // le bruitage garde son rythme
    }
    [Fact] public void L_alarme_du_son_ds_est_reconnue_parmi_des_leurres()
    {
        var m = new uint[4096]; m[100] = 0x02000000; m[107] = 2728; m[109] = 5; m[200] = 0x03800690; m[207] = 2728; m[208] = 1; m[209] = 5; Assert.Equal(-1, DsSoundClock.FindAlarm(m));
        m[300] = 0x03800690; m[307] = 2728; m[309] = 5; Assert.Equal(300, DsSoundClock.FindAlarm(m)); Assert.Equal(-1, DsSoundClock.FindAlarm(default)); Assert.Equal(-1, DsSoundClock.FindAlarm(m.AsSpan(0, 309)));
    }
    [Theory] [InlineData(3)] [InlineData(1.5)] [InlineData(0.5)]
    public void L_etirement_change_la_duree_mais_pas_la_hauteur(double ratio)
    {
        const int rate = 32768; const double hz = 440; var s = new TimeStretch(rate); var o = new List<short>(); int frames = (int)(8 * ratio * rate / 548);
        for (int f = 0, n = 0; f < frames; f++) { var b = new short[548 * 2]; for (int i = 0; i < 548; i++, n++) b[i * 2] = b[i * 2 + 1] = (short)(9000 * Math.Sin(2 * Math.PI * hz * n / rate)); o.AddRange(s.Process(b, ratio)); }
        int made = o.Count / 2, up = 0; Assert.InRange(made / (double)rate, 7.7, 8.1); for (int i = 1; i < made; i++) if (o[i * 2 - 2] < 0 && o[i * 2] >= 0) up++;
        Assert.InRange(up * (double)rate / made, hz * 0.99, hz * 1.01); for (int i = 1; i < made; i++) Assert.True(Math.Abs(o[i * 2] - o[i * 2 - 2]) < 1500, "claquement au raccord");
    }
    [Fact] public void La_vitesse_entendue_suit_un_pc_trop_lent_et_reste_a_un_sans_acceleration()
    {
        var p = new Pace(); double t = 0, v = 0; for (int i = 0; i < 600; i++, t += 1 / 180.0) v = p.Next(t, 5, 60); Assert.InRange(v, 2.9, 3.1);
        for (int i = 0; i < 600; i++, t += 1 / 298.0) v = p.Next(t, 5, 60); Assert.Equal(5, v);
        for (int i = 0; i < 600; i++, t += 1 / 40.0) v = p.Next(t, 1, 60); Assert.Equal(1, v);
        for (int i = 0; i < 900; i++, t += 1 / 420.0) v = p.Next(t, 0, 60); Assert.InRange(v, 6.8, 7.2);
    }
}
