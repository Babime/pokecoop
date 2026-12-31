using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon.Gba;
using PokeCoop.Pokemon.Voyage;

namespace PokeCoop.Pokemon.Tests;

public class VoyageGen3Tests
{
    const uint Sb1 = 0x02025A00, Main = 0x030022C0, Avatar = 0x02037590, Me = 0x02037350 + 2 * 0x24;

    /// <summary>Toutes les cartes font 20 × 10, avec un mur en (0, 0) ; la 0.50 est sous l'eau.</summary>
    static VoyageGen3 Game(EmeraldRom.Edition? e = null)
    {
        var solid = new bool[200]; solid[0] = true;
        return new(e ?? EmeraldRom.French, [.. VoyageGen3.GroupSizes.Select((n, g) => Enumerable.Range(0, n).Select(i => (VoyageGen3.Map?)new VoyageGen3.Map(20, 10, (byte)(g == 0 && i == 50 ? 5 : 3), solid)).ToArray())]);
    }
    /// <summary>Le joueur est libre sur la carte 0.16, case (7, 5), tourné vers la gauche ; son dernier Centre est en 0.5.</summary>
    static FakeMemory Start(EmeraldRom.Edition? e = null)
    {
        e ??= EmeraldRom.French; var m = FakeMemory.Gba(); m.Set32(VoyageGen3.Box, 0x31524554); m.Set32(Main, e.FieldInput); m.Set32(Main + 4, e.FieldLoop); m.Set(0x03000E38, 2);
        m.Set32(0x03005D8C, Sb1); m.Set16(Sb1, 7); m.Set16(Sb1 + 2, 5); m.Set(Sb1 + 4, 0, 16); m.Set(Sb1 + 0x1C, 0, 5, 0xFF); m.Set16(Sb1 + 0x20, 4); m.Set16(Sb1 + 0x22, 6);
        m.Set(Avatar, 1); m.Set(Avatar + 5, 2); m.Set(Me + 0x0B, 0x33); m.Set(Me + 0x18, 0x33); return m;
    }

    [Fact]
    public void La_position_fait_l_aller_retour_entre_deux_langues()
    {
        var m = Start(); var g = Game(); var b = g.Here(m, out var why)!; Assert.Null(why); Assert.Equal([1, 3, 0, 16, 0x33, 0, 7, 0, 5, 0, 0, 0], b);
        var there = Start(EmeraldRom.English); var friend = Game(EmeraldRom.English); Assert.Equal(g.Id, friend.Id); Assert.True(friend.Valid(b)); Assert.True(friend.Go(there, b));
        Assert.Equal([0, 16, 3, 0x33, 7, 0, 5, 0], there.Bytes(VoyageGen3.Target, 8)); Assert.Equal(1, there.U8(VoyageGen3.Want)); Assert.Equal(TravelPhase.Asked, friend.Phase(there));
        there.Set(VoyageGen3.Want, 0); foreach (var (step, phase) in new[] { (1, TravelPhase.Moving), (2, TravelPhase.Moving), (3, TravelPhase.Arrived) }) { there.Set(VoyageGen3.Step, (byte)step); Assert.Equal(phase, friend.Phase(there)); }
        friend.Clear(there); Assert.Equal(TravelPhase.None, friend.Phase(there));
        there.Set(VoyageGen3.Step, 1); friend.Clear(there); Assert.Equal(TravelPhase.Moving, friend.Phase(there));      // jamais pendant le changement de carte
    }

    [Fact]
    public void Rien_ne_part_quand_le_jeu_est_occupe()
    {
        var g = Game(); void Busy(uint at, params byte[] v) { var m = Start(); Assert.True(g.Ready(m)); m.Set(at, v); Assert.False(g.Ready(m)); Assert.False(g.Go(m, null)); Assert.Null(g.Here(m, out var why)); Assert.Null(why); Assert.Equal(0, m.U8(VoyageGen3.Want)); }
        Busy(Main + 4, 1); Busy(Main, 1); Busy(0x03000F2C, 1); Busy(0x03000E38, 0); Busy(0x02037FD4 + 7, 0x80); Busy(Avatar + 3, 1); Busy(Avatar + 6, 1); Busy(VoyageGen3.Box, 0);
        var duo = Start(); duo.Set32(0x0203D000, 0x314F5544); Assert.True(g.Ready(duo)); duo.Set(0x0203D004, 3); Assert.False(g.Ready(duo));
        Assert.False(Game(EmeraldRom.English).Ready(Start()));                                                          // adresses d'une autre langue
    }

    [Fact]
    public void Un_endroit_fabrique_ou_ferme_est_refuse()
    {
        var g = Game(); var good = g.Here(Start(), out _)!; Assert.True(g.Valid(good)); Assert.False(g.Valid([])); Assert.False(g.Valid(good[..11])); Assert.False(g.Valid([.. good, 0]));
        void Bad(int at, params byte[] v) { var c = (byte[])good.Clone(); v.CopyTo(c, at); Assert.False(g.Valid(c), $"{at} = {Convert.ToHexString(v)}"); }
        Bad(0, 2); Bad(1, 0); Bad(1, 5); Bad(5, 1); Bad(10, 1); Bad(11, 1); Bad(6, 20); Bad(8, 10); Bad(7, 0xFF); Bad(9, 0x80); Bad(6, 0, 0, 0, 0);
        Bad(2, 34); Bad(3, 57); Bad(2, 255, 255);                                                                       // cartes absentes
        Bad(3, 50); Bad(2, 16, 0); Bad(2, 25, 60); Bad(2, 26, 0); Bad(2, 26, 58); Bad(2, 24, 94); Bad(2, 29, 3);        // sous l'eau, Ligue, salle Union, Parc Safari, île, Tour Mirage, Maison Piège
        void Ok(byte group, byte map) { var c = (byte[])good.Clone(); c[2] = group; c[3] = map; Assert.True(g.Valid(c)); }
        Ok(0, 26); Ok(5, 1); Ok(16, 10); Ok(24, 7); Ok(26, 60); Ok(29, 11);
        var rng = new Random(5); int fit = 0; for (int i = 0; i < 20_000; i++) { var c = new byte[12]; rng.NextBytes(c); if (g.Valid(c)) fit++; } Assert.Equal(0, fit);
    }

    [Fact]
    public void On_ne_quitte_pas_un_lieu_ferme_ni_le_parc_safari()
    {
        var g = Game(); var m = Start(); Assert.Null(g.Stuck(m)); m.Set(Sb1 + 0x1270 + 0x88C / 8, 1 << 0x88C % 8); Assert.NotNull(g.Stuck(m));
        m = Start(); m.Set(Sb1 + 4, 25, 40); Assert.NotNull(g.Stuck(m)); m.Set(Sb1 + 4, 26, 58); Assert.Null(g.Stuck(m));     // une île se quitte, on n'y arrive pas
        m = Start(); m.Set(Avatar, 0x10); Assert.Null(g.Here(m, out var why)); Assert.Contains("eau", why); Assert.True(g.Go(m, null));  // sous l'eau : Unstuck marche
    }

    [Fact]
    public void Le_dernier_centre_doit_exister()
    {
        var g = Game(); var m = Start(); Assert.True(g.HasHome(m)); m.Set(Sb1 + 0x1C, 90); Assert.False(g.HasHome(m));
        m = Start(); m.Set32(Sb1 + 0x20, 0); Assert.False(g.HasHome(m)); m = Start(); m.Set16(Sb1 + 0x20, 300); Assert.False(g.HasHome(m));
    }

    [Fact]
    public void Les_cartes_viennent_de_la_cartouche()
    {
        const string code = "BPEF";
        var e = EmeraldRom.ByCode(code)!; var rom = Synth.EmeraldRom(code); const uint list = 0x08400000, header = 0x08410000, layout = 0x08420000, blocks = 0x08430000; void P(uint at, uint v) => Synth.Put32(rom, (int)(at & 0xFFFFFF), v);
        for (int g = 0; g < 34; g++) Synth.Put32(rom, e.Groups + g * 4, list); for (uint i = 0; i < 120; i++) P(list + i * 4, header);
        P(header, layout); rom[0x410017] = 3; P(layout, 40); P(layout + 4, 140); P(layout + 12, blocks); Synth.Put16(rom, 0x430000 + (139 * 40 + 39) * 2, 0x0400);
        var path = Path.Combine(AppContext.BaseDirectory, $"cartes-{code}.gba"); File.WriteAllBytes(path, rom);
        var id = Synth.Rom(GameSystem.GameBoyAdvance, code, path: path) with { Size = rom.Length }; Assert.True(EmeraldRom.Is(id)); Assert.Null(TravelGames.UnavailableReason(id, false)); Assert.Contains("partagée", TravelGames.UnavailableReason(id, true));
        var game = Assert.IsType<VoyageGen3>(TravelGames.Create(id)); byte[] Spot(byte x, byte y) => [1, 1, 0, 26, 0, 0, x, 0, y, 0, 0, 0];
        Assert.True(game.Valid(Spot(38, 139))); Assert.False(game.Valid(Spot(39, 139))); Assert.False(game.Valid(Spot(40, 5))); Assert.False(game.Valid(Spot(5, 140)));
        Assert.NotEqual(0u, NativeFieldOverlay.EmeraldLock(id)); Assert.Null(PermanentRepel.UnavailableReason(id, CoreCatalog.Get("mgba"), false, true)); Assert.NotNull(PermanentRepel.UnavailableReason(id, CoreCatalog.Get("mgba"), true, false));
        Synth.Put32(rom, e.Groups, 0); for (int g = 0; g < 34; g++) Synth.Put32(rom, e.Groups + g * 4, 0); File.WriteAllBytes(path, rom); Assert.Null(TravelGames.Create(id));       // cartes illisibles : rien plutôt qu'à l'aveugle
        rom[e.LockControls] = 0; File.WriteAllBytes(path, rom); Assert.False(EmeraldRom.Is(id)); Assert.Contains("version", TravelGames.UnavailableReason(id, false)); File.Delete(path);
    }

    [Fact]
    public void Le_repousse_reste_hors_des_etats_enregistres()
    {
        var m = Start(); VoyageGen3.SetRepel(m, true); Assert.Equal(1, m.U8(VoyageGen3.Repel)); byte kept = 9;
        PermanentRepel.CleanSaveState(m, () => { kept = m.U8(VoyageGen3.Repel); return []; }, PermanentRepel.Black2); Assert.Equal(0, kept); Assert.Equal(1, m.U8(VoyageGen3.Repel));
        VoyageGen3.SetRepel(m, false); Assert.Equal(0, m.U8(VoyageGen3.Repel)); var other = FakeMemory.Gba(); VoyageGen3.SetRepel(other, true); Assert.All(other.Raw(0), b => Assert.Equal(0, b));   // un autre jeu GBA : rien n'est écrit
    }
}
