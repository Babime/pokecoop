using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
namespace PokeCoop.Tests;

/// <summary>Vitesse commune calée sur le PC le plus lent.</summary>
public sealed class SpeedTests
{
    static double After(SpeedBalance b, int seconds, double wanted, params (int, double)[] can) { for (int i = 0; i < seconds; i++) b.Next(wanted, can); return b.Limit; }

    [Fact] public void Le_plus_lent_donne_le_rythme_avec_une_petite_marge()
    {
        var b = new SpeedBalance(); Assert.Equal(2.5, After(b, 2, 3, (1, 8), (2, 2.7))); Assert.Equal(2, b.Slowest);
        Assert.Equal(1, After(b, 2, 3, (1, 8), (2, 0.4))); // jamais plus lent que la vitesse normale
    }
    [Fact] public void Si_tout_le_monde_suit_rien_ne_change() { var b = new SpeedBalance(); Assert.Equal(0, After(b, 30, 3, (1, 8), (2, 4))); Assert.Equal(0, b.Slowest); }
    [Fact] public void Un_a_coup_d_une_seconde_ne_ralentit_personne() { var b = new SpeedBalance(); After(b, 5, 3, (1, 8), (2, 4)); Assert.False(b.Next(3, [(1, 8), (2, 1.1)])); Assert.Equal(0, After(b, 5, 3, (1, 8), (2, 4))); }
    [Fact] public void La_vitesse_remonte_lentement()
    {
        var b = new SpeedBalance(); After(b, 2, 4, (1, 2.2)); Assert.Equal(2, b.Limit); Assert.Equal(2, After(b, 5, 4, (1, 3.3))); Assert.Equal(2.5, After(b, 1, 4, (1, 3.3))); Assert.Equal(3, After(b, 6, 4, (1, 3.3)));
        Assert.Equal(0, After(b, 12, 4, (1, 9)));
    }
    /// <summary>Un PC qui ne tient pas ×2,5 mais paraît capable de mieux dès qu'on ralentit.</summary>
    [Fact] public void Une_remontee_qui_echoue_n_est_pas_retentee_sans_arret()
    {
        var b = new SpeedBalance(); int changes = 0; for (int i = 0; i < 300; i++) if (b.Next(3, [(1, b.Limit is 0 or >= 2.5 ? 2.2 : 3.2)])) changes++;
        Assert.InRange(changes, 3, 14); Assert.Equal(2, b.Limit);
    }
    static DrawBudget Budget(int seconds, double wanted, Func<int, double> can) { var b = new DrawBudget(); for (int i = 0; i < seconds; i++) b.Next(wanted, new(wanted, wanted, 0, can(b.Skip))); return b; }
    [Fact] public void Un_PC_a_l_aise_garde_toutes_ses_images() => Assert.Equal(1, Budget(60, 3, _ => 4).Skip);
    [Fact] public void Un_PC_trop_juste_dessine_moins_au_lieu_de_ralentir() { Assert.Equal(3, Budget(1, 3, _ => 2.8).Skip); Assert.Equal(5, Budget(60, 3, _ => 2).Skip); Assert.Equal(3, Budget(60, 3, s => s == 1 ? 2.8 : 4).Skip); }
    [Fact] public void Les_images_reviennent_quand_le_PC_respire() { var b = Budget(1, 3, _ => 2.8); for (int i = 0; i < 5; i++) b.Next(3, new(3, 3, 3, 6)); Assert.Equal(1, b.Skip); }
    [Fact] public void Un_PC_a_la_limite_ne_change_pas_d_image_sans_arret()
    {
        var b = new DrawBudget(); int changes = 0, last = b.Skip; for (int i = 0; i < 600; i++) { b.Next(3, new(3, 3, 0, b.Skip == 1 ? 2.8 : 5)); if (b.Skip != last) { changes++; last = b.Skip; } }
        Assert.InRange(changes, 3, 20);
    }
    [Fact] public void A_vitesse_normale_ou_sans_limite_rien_ne_change() { Assert.Equal(1, Budget(9, 1, _ => 0.5).Skip); Assert.Equal(1, Budget(9, 0, _ => 2).Skip); }
    [Fact] public void L_affichage_reste_vers_60_images() { Assert.Equal((1, 2, 1, 4), (DrawBudget.ShowEvery(3, 1), DrawBudget.ShowEvery(4, 1), DrawBudget.ShowEvery(4, 3), DrawBudget.ShowEvery(0, 1))); }
    [Fact] public void Un_PC_en_retard_vaut_ce_qu_il_tient() { Assert.Equal(2.2, SpeedReading.Of(3, 3, 2.2, 3.2).Capacity); Assert.Equal(4.6, SpeedReading.Of(3, 3, 2.99, 4.6).Capacity); }
    [Fact] public void Une_mesure_absente_ou_fausse_ne_compte_pas() { var b = new SpeedBalance(); Assert.Equal(0, After(b, 9, 3, (1, 0), (2, double.NaN), (3, -4))); Assert.Equal(2, After(b, 2, 3, (1, 0), (2, 2.2))); }
    [Fact] public void Revenir_a_la_normale_oublie_le_plafond() { var b = new SpeedBalance(); After(b, 2, 3, (1, 2.2)); Assert.True(b.Next(1, [])); Assert.Equal(0, b.Limit); }
    [Fact] public void Le_plafond_du_salon_s_ajoute_a_la_vitesse_demandee()
    {
        Assert.Equal((3, 2.5, 1, 2.5), (SpeedReading.Under(3, 0), SpeedReading.Under(3, 2.5), SpeedReading.Under(1, 2.5), SpeedReading.Under(0, 2.5)));
        Assert.True(new SpeedReading(3, 3, 2.4, 2.4).Late); Assert.False(new SpeedReading(3, 3, 2.95, 4).Late); Assert.False(new SpeedReading(3, 3, 0, 0).Late); Assert.False(SpeedReading.Normal.Fast);
    }
}
