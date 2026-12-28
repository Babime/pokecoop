using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon.Tests;

/// <summary>La langue vaut pour toute l'application : ces essais ne tournent pas en même temps que les autres.</summary>
[CollectionDefinition("langue", DisableParallelization = true)] public class LanguageCollection;

[Collection("langue")]
public class NamesTests : IDisposable
{
    public NamesTests() => Names.English = true;
    public void Dispose() => Names.English = false;

    [Fact] public void Les_noms_connus_se_traduisent_et_les_autres_restent()
    {
        Assert.Equal("Pidove", Names.Species("Poichigeon")); Assert.Equal("Electric", Names.Type("Électrik")); Assert.Equal("Floccesy Ranch", Names.Place("Ranch d'Amaillide"));
        Assert.Equal("Fakemon", Names.Species("Fakemon")); Assert.Equal("Zone d'un hack", Names.Place("Zone d'un hack")); Assert.Equal("", Names.Species(null)); Assert.Equal("Normal / Flying", Names.Types(["Normal", "Vol"]));
        Names.English = false; Assert.Equal("Poichigeon", Names.Species("Poichigeon"));
    }
    [Fact] public void Un_pokemon_sans_surnom_prend_le_nom_choisi()
    {
        Assert.Equal("Pidove", Names.Mon("Poichigeon", "Poichigeon", 519)); Assert.Equal("Pidove", Names.Mon("PIDOVE", "Poichigeon", 519)); Assert.Equal("Pidove", Names.Mon("", "Poichigeon", 519)); Assert.Equal("Coco", Names.Mon("Coco", "Poichigeon", 519));
        Names.English = false; Assert.Equal("Poichigeon", Names.Mon("Pidove", "Poichigeon", 519));
    }
    [Fact] public void Le_tableau_partage_reste_en_francais()
    {
        long now = 0; var e = new ChallengeEngine(() => ++now); e.Start("moi", new(ChallengeMode.Nuzlocke)); var sent = new List<EncounterEntry>(); var said = new List<ChallengeNotice>();
        var foe = Synth.Mon(70, 519) with { Nickname = "" }; MapPosition ranch = new("unova", 0, 1, 0, 0, Facing.Down, false, 17, "Ranch d'Amaillide"); PartyMon[] party = [Synth.Mon(1, 495), Synth.Mon(2, 498)];
        void See(BattleState? b) { for (int i = 0; i < 4; i++) e.Observe(new("Test", 5, TrackerSupport.Full, true, "Nico", 1, 0, 0, 0, 5, b == null, ranch, party, b), sent, said); }
        See(null); See(new(BattleKind.Wild, false, [foe], BattleResult.None));
        var entry = Assert.Single(e.Entries, x => x.Species == 519); Assert.Equal("Ranch d'Amaillide", entry.SlotName); Assert.Equal("Poichigeon", entry.SpeciesName);
        Assert.Contains(said, n => n.Text.Contains("Floccesy Ranch") && n.Text.Contains("Pidove"));
    }
}
