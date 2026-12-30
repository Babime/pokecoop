using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Voyage;

namespace PokeCoop.Pokemon.Tests;

public class VoyageTests
{
    const uint Place = VoyageGen5.Place, System = 0x02200000, Data = 0x02210000, Me = Data + 0x114, Save = 0x02220000, Grid = 0x0218185D;
    static readonly byte[] Program = VoyageGen5.LoadProgram();
    static readonly uint Entry = BitConverter.ToUInt32(Program, 4);

    /// <summary>Deux cartes : la zone 1 et la zone 2 partagent la première (un morceau vide au bout), la zone 3 a des rails, la zone 52 est un lieu fermé.</summary>
    static VoyageGen5.Maps Maps()
    {
        var of = new int[60]; of[3] = 1; of[52] = 1;
        return new(of, [new(3, 1, [7, 8, uint.MaxValue], [1, 2, 1]), new(1, 1, [9], null)], new Dictionary<int, int[]> { [3] = [10, 20] });
    }
    /// <summary>Le joueur est debout, libre, dans la zone 2, case (40, 5), tourné vers la gauche.</summary>
    static (FakeMemory M, VoyageGen5 Game) Start()
    {
        var m = FakeMemory.Ds(); m.Set(0x023FFE0C, "IREO"u8.ToArray()); m.Set32(VoyageGen5.GameSystem, System);
        m.Set32(System + 0x10, Grid); m.Set32(System + 0x1C, Data); m.Set32(System + 0x20, 0x02230000); m.Set32(Data + 0x15C, Save); m.Set16(Save + 0x70, 18);
        foreach (var at in VoyageGen5.Used) m.Set32(at, at * 31);
        At(m, 2, 40, 5); return (m, new(Program, Maps(), VoyageGen5.Sum(m)));
    }
    static void At(FakeMemory m, int zone, int x, int z) { m.Set32(Me, (uint)zone); m.Set32(Me + 4, (uint)(x << 16 | 0x8000)); m.Set32(Me + 8, 0x3002F); m.Set32(Me + 12, (uint)(z << 16 | 0x8000)); m.Set16(Me + 0x18, 0x4000); }
    static byte[] Here(FakeMemory m, VoyageGen5 g) { var b = g.Here(m, out var why); Assert.Null(why); Assert.NotNull(b); return b!; }

    [Fact]
    public void Le_programme_livre_tient_dans_sa_place()
    {
        Assert.InRange(Program.Length, 44, 0x400); Assert.Equal(1u, Entry & 1); Assert.InRange(Entry, Place + 44, Place + (uint)Program.Length);
        Assert.All(Program[8..44], b => Assert.Equal(0, b));                                           // rien n'est demandé d'avance
        Assert.Equal(VoyageGen5.Used.Length, VoyageGen5.Used.Distinct().Count());
    }

    [Fact]
    public void Seul_Noir_2_anglais_est_pris_en_charge()
    {
        var rom = Synth.Rom(GameSystem.NintendoDS, "IREO"); Assert.Null(TravelGames.UnavailableReason(rom, false)); Assert.Contains("partagée", TravelGames.UnavailableReason(rom, true));
        Assert.Contains("version", TravelGames.UnavailableReason(rom with { GameCode = "IREF" }, false)); Assert.Contains("version", TravelGames.UnavailableReason(rom with { Revision = 1 }, false));
        Assert.Null(VoyageGen5.Create(rom)); Assert.Null(VoyageGen5.Create(Synth.Rom(GameSystem.GameBoyAdvance, "BPEE")));   // cartes illisibles : rien plutôt qu'à l'aveugle
    }

    [Fact]
    public void La_position_donnee_est_celle_du_joueur_et_se_relit()
    {
        var (m, g) = Start(); var b = Here(m, g); Assert.True(g.Valid(b));
        Assert.Equal(2, BitConverter.ToUInt16(b, 8)); Assert.Equal(3, b[12]); Assert.Equal(0, b[1]); Assert.Equal(m.Bytes(Me + 4, 12), b[20..32]);
        m.Set32(Me + 0x40, 1); Assert.Equal(0, Here(m, g)[1]);                                         // à vélo : l'ami arrive à pied
        m.Set32(Me + 0x40, 2); Assert.Equal(2, Here(m, g)[1]);                                         // en surf : en surf
        m.Set32(Me + 0x40, 3); Assert.Null(g.Here(m, out var why)); Assert.Contains("eau", why);
    }

    [Fact]
    public void Sur_des_rails_c_est_le_rail_qui_est_donne()
    {
        var (m, g) = Start(); At(m, 3, 0, 0); m.Set(Me + 0x1B, 1); m.Set(Me + 0x10, 1, 0, 1, 3, 0xFE, 0xFF, 20, 0); var b = Here(m, g);
        Assert.Equal([1, 0, 0, 0, 1, 0, 1, 3, 0xFE, 0xFF, 20, 0, 0, 0, 0, 0], b[16..32]);
        void Bad(int at, byte v) { var c = (byte[])b.Clone(); c[at] = v; Assert.False(g.Valid(c)); }
        Bad(20, 2); Bad(26, 21); Bad(24, 100); Bad(22, 0); Bad(23, 5); Bad(28, 1); Bad(8, 2);          // rail absent, trop loin, trop large, croisement, sens, reste, zone sans rails
        m.Set(Me + 0x12, 0); Assert.Null(g.Here(m, out var why)); Assert.Null(why);                    // sur un croisement : attendre
    }

    [Fact]
    public void Un_endroit_fabrique_est_refuse()
    {
        var (m, g) = Start(); var good = Here(m, g); Assert.False(g.Valid([])); Assert.False(g.Valid(good[..31])); Assert.False(g.Valid([.. good, 0]));
        void Bad(int at, int v, int n = 4) { var c = (byte[])good.Clone(); BitConverter.GetBytes(v).AsSpan(0, n).CopyTo(c.AsSpan(at)); Assert.False(g.Valid(c), $"{at} = {v:X}"); }
        Bad(0, 2, 1); Bad(1, 1, 1); Bad(1, 3, 1); Bad(2, 1, 2); Bad(4, 0); Bad(10, 0, 2); Bad(12, 0, 2); Bad(12, 5, 2); Bad(14, 1, 2); Bad(16, 1); Bad(16, 2);
        Bad(8, 1, 2); Bad(8, 52, 2); Bad(8, 60, 2); Bad(8, 0xFFFF, 2);                                  // autre zone, lieu fermé, zones absentes
        Bad(20, 0x0048_0000 | 0x8000); Bad(20, 0x0060_8000); Bad(20, -0x8000); Bad(20, 0x0028_0000); Bad(24, 0x2000_0000); Bad(24, int.MinValue); Bad(28, 0x0028_8000);
        var rng = new Random(5); for (int i = 0; i < 20_000; i++) { var c = new byte[32]; rng.NextBytes(c); Assert.False(g.Valid(c)); }
    }

    [Fact]
    public void Rien_n_est_possible_tant_que_le_jeu_est_occupe()
    {
        void Busy(Action<FakeMemory> change)
        {
            var (m, g) = Start(); change(m); var before = (byte[])m.Raw(0).Clone(); Assert.False(g.Ready(m)); Assert.Null(g.Here(m, out var why)); Assert.Null(why); Assert.False(g.Go(m, null)); Assert.True(before.AsSpan().SequenceEqual(m.Raw(0)));
        }
        Busy(m => m.Set32(System + 0x18, 0x02240000));           // dialogue, menu, changement de carte
        Busy(m => m.Set(System + 0x35, 1));                      // un évènement se referme
        Busy(m => m.Set32(System + 0x20, 0));                    // combat ou sac : plus de carte
        Busy(m => m.Set32(System + 0x10, 0x021818CD));           // Salle Union
        Busy(m => { m.Set32(DuoRam.At, 0x354F5544); m.Set(DuoRam.At + 4, (byte)DuoPhase.Battle); });
        Busy(m => m.Set(0x023FFE0F, (byte)'F')); Busy(m => m.Set(0x023FFE1E, 1));
    }

    [Fact]
    public void Un_lieu_ferme_ne_se_quitte_pas_et_ne_se_donne_pas()
    {
        var (m, g) = Start(); Assert.Null(g.Stuck(m)); At(m, 52, 5, 5); Assert.NotNull(g.Stuck(m)); Assert.Null(g.Here(m, out var why)); Assert.NotNull(why);
        Assert.True(g.HasHome(m)); m.Set16(Save + 0x70, 0); Assert.False(g.HasHome(m)); m.Set16(Save + 0x70, 0x53); Assert.False(g.HasHome(m));
    }

    [Fact]
    public void Le_depart_ne_change_qu_un_pointeur_et_s_annule_sans_trace()
    {
        var (m, g) = Start(); var spot = Here(m, g); var before = (byte[])m.Raw(0).Clone(); Assert.Equal(TravelPhase.None, g.Phase(m)); Assert.True(g.Go(m, spot));
        Assert.Equal(TravelPhase.Asked, g.Phase(m)); Assert.Equal(Entry, m.U32(System + 0x10)); Assert.Equal(Grid, m.U32(Place + 8)); Assert.Equal(spot[4..], m.Bytes(Place + 16, 28)!);
        Assert.True(g.Ready(m)); g.Clear(m); Assert.Equal(TravelPhase.None, g.Phase(m)); var after = m.Raw(0);
        Array.Clear(after, 0x3D8400, 0x400); Array.Clear(before, 0x3D8400, 0x400); Assert.True(before.AsSpan().SequenceEqual(after));
    }

    [Fact]
    public void Les_etapes_du_jeu_se_lisent_et_un_autre_depart_reste_possible()
    {
        var (m, g) = Start(); Assert.True(g.Go(m, null)); Assert.Equal(2, m.U8(Place + 12));
        void Game(byte want, byte step) { m.Set(Place + 12, want, step); m.Set32(System + 0x10, Grid); }
        Game(0, 1); Assert.Equal(TravelPhase.Moving, g.Phase(m)); g.Clear(m); Assert.Equal(TravelPhase.Moving, g.Phase(m));     // en route : on n'y touche plus
        Game(0, 2); Assert.Equal(TravelPhase.Arrived, g.Phase(m)); g.Clear(m); Assert.Equal(TravelPhase.None, g.Phase(m));
        Assert.True(g.Go(m, null)); m.Set32(System + 0x10, 0x02181A29); Assert.Equal(TravelPhase.None, g.Phase(m));             // la carte a changé entre-temps
        Assert.True(g.Go(m, null)); Assert.Equal(TravelPhase.Asked, g.Phase(m)); Assert.Equal(0x02181A29u, m.U32(Place + 8));
    }

    [Fact]
    public void Un_jeu_modifie_ou_une_place_prise_ne_sont_pas_touches()
    {
        void Untouched(Action<FakeMemory> change) { var (m, g) = Start(); change(m); var before = (byte[])m.Raw(0).Clone(); Assert.False(g.Go(m, null)); Assert.True(before.AsSpan().SequenceEqual(m.Raw(0))); }
        foreach (var at in VoyageGen5.Used) Untouched(m => m.Set32(at, 0xBADC0DE)); Untouched(m => m.Set(Place + 0x3F0, 1));
        var (n, h) = Start(); Assert.True(h.Go(n, null)); h.Clear(n); n.Set(Place + 100, 0xFF); Assert.True(h.Go(n, null)); Assert.Equal(Program[44..], n.Bytes(Place + 44, Program.Length - 44)!);   // autre version restée dans un état
    }

    [Fact]
    public void Les_cartes_de_la_cartouche_sont_lues_avec_prudence()
    {
        byte[] Bytes(params uint[] v) => [.. v.SelectMany(BitConverter.GetBytes)];
        var g = VoyageGen5.ReadGrid(Bytes(1, 2 | 1 << 16, 5, uint.MaxValue, 10, 0))!; Assert.Equal((2, 1), (g.Width, g.Height)); Assert.Equal([5u, uint.MaxValue], g.Parts); Assert.Equal([10u, 0u], g.Zones!);
        Assert.Null(VoyageGen5.ReadGrid(Bytes(0, 1 | 1 << 16, 5))!.Zones); Assert.Null(VoyageGen5.ReadGrid(Bytes(1, 2 | 1 << 16, 5, 6, 7))); Assert.Null(VoyageGen5.ReadGrid(Bytes(0, 0xFFFFFFFF, 5))); Assert.Null(VoyageGen5.ReadGrid([1, 2]));
        var rail = new byte[28 + 144]; BitConverter.GetBytes(28).CopyTo(rail, 12); BitConverter.GetBytes(28 + 144).CopyTo(rail, 16); rail[28 + 20] = 9; rail[28 + 92] = 4; Assert.Equal([9, 4], VoyageGen5.ReadRail(rail)!);
        rail[17] = 9; Assert.Null(VoyageGen5.ReadRail(rail)); Assert.Null(VoyageGen5.ReadRail(new byte[8]));
    }
}
