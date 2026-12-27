using PokeCoop.App.Services;
using PokeCoop.Core.Emulation;
namespace PokeCoop.App.Tests;

public sealed class ControlsTests
{
    static string Play(RapidFire r, PadButtons held, int frames)
    {
        var s = ""; for (int i = 0; i < frames; i++) { s += r.Next(held) == 0 ? '.' : 'X'; r.Tick(); }
        return s;
    }
    [Fact] public void Tenir_la_touche_appuie_en_rafale_des_la_premiere_image()
    {
        var r = new RapidFire(); Assert.Equal("..", Play(r, 0, 2)); Assert.Equal("XXXX....XXXX....XX", Play(r, PadButtons.A, 18));
        Assert.Equal(".", Play(r, 0, 1)); Assert.Equal("XXXX.", Play(r, PadButtons.B, 5)); // relâcher repart du début
    }
    [Fact] public void Relire_la_meme_image_ne_change_pas_la_rafale()
    {
        var r = new RapidFire(); for (int i = 0; i < 20; i++) Assert.Equal(PadButtons.A, r.Next(PadButtons.A));
        for (int i = 0; i < 4; i++) r.Tick(); for (int i = 0; i < 20; i++) Assert.Equal(PadButtons.None, r.Next(PadButtons.A));
    }
    [Fact] public void Le_bouton_de_rafale_est_reserve_meme_relache()
    {
        var map = new Dictionary<PadButtons, PadButtons> { [PadButtons.A] = PadButtons.X, [PadButtons.B] = PadButtons.R2 };
        Assert.Equal(PadButtons.A, RapidFire.Pressed(PadButtons.X | PadButtons.Up, map, out var used)); Assert.Equal(PadButtons.X | PadButtons.R2, used);
        Assert.Equal(PadButtons.None, RapidFire.Pressed(PadButtons.Up, map, out used)); Assert.Equal(PadButtons.X | PadButtons.R2, used);
    }
    [Fact] public void Le_choix_attend_que_le_bouton_de_validation_soit_relache()
    {
        var c = new PadCapture(); Assert.Null(c.Feed(PadButtons.A)); Assert.Null(c.Feed(PadButtons.A | PadButtons.L)); Assert.Null(c.Feed(0));
        Assert.Null(c.Feed(PadButtons.L3)); Assert.Null(c.Feed(PadButtons.R3)); // réservés au menu
        Assert.Equal(PadButtons.L2, c.Feed(PadButtons.L2));
    }
    [Fact] public void Choisir_un_bouton_deja_pris_echange_les_deux()
    {
        var s = new AppSettings(); s.BindPad(PadButtons.A, PadButtons.B); Assert.Equal((PadButtons.B, PadButtons.A), (s.PadFor(PadButtons.A), s.PadFor(PadButtons.B)));
        Assert.Equal(PadButtons.A, Gamepad.Remap(PadButtons.B, s.Pad)); Assert.Equal(PadButtons.B, Gamepad.Remap(PadButtons.A, s.Pad));
        var (a, b) = (s.KeyFor(PadButtons.A), s.KeyFor(PadButtons.B)); s.BindKey(PadButtons.A, b); Assert.Equal((b, a), (s.KeyFor(PadButtons.A), s.KeyFor(PadButtons.B)));
    }
    [Fact] public void Une_touche_ne_sert_jamais_a_deux_rafales_et_le_dernier_choix_gagne()
    {
        var s = new AppSettings(); s.BindRapidKey(PadButtons.A, "C"); s.BindRapidKey(PadButtons.B, "C"); Assert.Equal("C", Assert.Single(s.RapidKeys).Value); Assert.True(s.RapidKeys.ContainsKey(PadButtons.B));
        s.BindRapidPad(PadButtons.A, PadButtons.X); s.BindRapidPad(PadButtons.B, PadButtons.X); Assert.Equal(PadButtons.B, Assert.Single(s.RapidPad).Key);
        s.BindKey(PadButtons.L, "C"); Assert.Empty(s.RapidKeys); s.BindPad(PadButtons.L, PadButtons.X); Assert.Empty(s.RapidPad);
        s.BindRapidKey(PadButtons.A, "V"); s.BindRapidKey(PadButtons.A, null); Assert.Empty(s.RapidKeys);
    }
    [Fact] public void Une_disposition_toute_prete_reprend_ses_touches()
    {
        var s = new AppSettings(); s.BindRapidKey(PadButtons.A, "L"); s.BindRapidKey(PadButtons.B, "V"); s.BindRapidPad(PadButtons.A, PadButtons.Y);
        s.ApplyKeys(new Dictionary<PadButtons, string> { [PadButtons.A] = "L" }); Assert.Equal("V", Assert.Single(s.RapidKeys).Value); Assert.Single(s.RapidPad);
        s.ResetControls(); Assert.Empty(s.Keys); Assert.Empty(s.RapidKeys); Assert.Empty(s.RapidPad);
    }
}
