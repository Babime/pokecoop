using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;

namespace PokeCoop.Pokemon.Tests;

public class PermanentRepelTests
{
    const uint SystemWork = 0x02200000;
    // Adresses écrites en toutes lettres : pointeur de la carte, BL EncounterSave_IsRepelDepleted et ses quatre octets.
    const uint Black2Check = 0x021A0AEC, BlackCheck = 0x021A93A0;
    static PermanentRepel.Gen5 Game(uint check) => check == BlackCheck ? PermanentRepel.Black : PermanentRepel.Black2;

    static FakeMemory FieldMemory(uint repelCheck)
    {
        var memory = FakeMemory.Ds();
        memory.Set32(repelCheck == BlackCheck ? 0x021461C8u : 0x021410F4u, SystemWork);
        memory.Set32(SystemWork + 0x10, 0x0218185D);
        memory.Set32(SystemWork + 0x20, 0x02210000);
        memory.Set32(repelCheck, repelCheck == BlackCheck ? 0xF8F4F664 : 0xF978F66D);
        memory.Set16(repelCheck + 4, PermanentRepel.CompareWithZero);
        memory.Set16(repelCheck + 6, 0xD103);
        return memory;
    }

    [Theory, InlineData(Black2Check), InlineData(BlackCheck)]
    public void Repousse_applique_et_restaure_en_vidant_le_jit_une_seule_fois(uint repelCheck)
    {
        var memory = FieldMemory(repelCheck);
        var before = memory.Bytes(repelCheck, 8);
        int flushes = 0;
        bool Flush() { flushes++; return true; }

        PermanentRepel.Sync(memory, true, Flush, Game(repelCheck));
        Assert.Equal(PermanentRepel.CompareWithSelf, memory.U16(repelCheck + 4));
        Assert.Equal(1, flushes);

        // Déjà en place : aucun vidage JIT supplémentaire aux images suivantes, même pendant un menu.
        memory.Set32(SystemWork + 0x18, 0x02220000);
        PermanentRepel.Sync(memory, true, Flush, Game(repelCheck));
        Assert.Equal(PermanentRepel.CompareWithSelf, memory.U16(repelCheck + 4));
        Assert.Equal(1, flushes);

        // Coupure : restauration immédiate + un seul vidage JIT.
        PermanentRepel.Sync(memory, false, Flush, Game(repelCheck));
        Assert.Equal(before, memory.Bytes(repelCheck, 8));
        Assert.Equal(2, flushes);

        PermanentRepel.Sync(memory, false, Flush, Game(repelCheck));
        Assert.Equal(2, flushes);
    }

    [Theory, InlineData(Black2Check), InlineData(BlackCheck)]
    public void Repousse_annule_si_le_vidage_jit_echoue(uint repelCheck)
    {
        var memory = FieldMemory(repelCheck);
        PermanentRepel.Sync(memory, true, () => false, Game(repelCheck));
        Assert.Equal(PermanentRepel.CompareWithZero, memory.U16(repelCheck + 4));
    }

    [Theory, InlineData(Black2Check), InlineData(BlackCheck)]
    public void Etat_enregistre_ne_garde_pas_la_modification_du_repousse(uint repelCheck)
    {
        var memory = FieldMemory(repelCheck);
        PermanentRepel.Sync(memory, true, () => true, Game(repelCheck));
        Assert.Equal(PermanentRepel.CompareWithSelf, memory.U16(repelCheck + 4));

        // Capture d'état (F5 ou reprise) pendant que le Repousse est actif.
        ushort capturedCmp = 0;
        byte[]? saved = PermanentRepel.CleanSaveState(memory, () =>
        {
            capturedCmp = memory.U16(repelCheck + 4);
            return memory.Bytes(repelCheck, 8);
        }, Game(repelCheck));

        Assert.NotNull(saved);
        Assert.Equal(PermanentRepel.CompareWithZero, capturedCmp);
        // La RAM active conserve le Repousse en cours.
        Assert.Equal(PermanentRepel.CompareWithSelf, memory.U16(repelCheck + 4));

        // Rechargement de cet état dans une séance où le Repousse est coupé : aucune trace de la modification.
        var reloaded = FieldMemory(repelCheck);
        reloaded.Set(repelCheck, saved!);
        int flushes = 0;
        PermanentRepel.Sync(reloaded, false, () => { flushes++; return true; }, Game(repelCheck));
        Assert.Equal(PermanentRepel.CompareWithZero, reloaded.U16(repelCheck + 4));
        Assert.Equal(0, flushes);
    }

    [Theory, InlineData(Black2Check), InlineData(BlackCheck)]
    public void Repousse_ignore_les_evenements_et_refuse_un_code_inattendu(uint repelCheck)
    {
        var memory = FieldMemory(repelCheck);
        memory.Set32(SystemWork + 0x18, 0x02220000);
        PermanentRepel.Sync(memory, true, () => true, Game(repelCheck));
        Assert.Equal(PermanentRepel.CompareWithZero, memory.U16(repelCheck + 4));

        memory.Set32(SystemWork + 0x18, 0);
        memory.Set16(repelCheck + 6, 0xD105);
        PermanentRepel.Sync(memory, true, () => true, Game(repelCheck));
        Assert.Equal(PermanentRepel.CompareWithZero, memory.U16(repelCheck + 4));
    }

    [Fact]
    public void Repousse_explique_pourquoi_il_est_indisponible()
    {
        var rom = Synth.Rom(GameSystem.NintendoDS, "IREO") with { Sha1 = "e51e6dfb8678a3d19dcd2a10691b96a569ca0abb" };
        var desmume = CoreCatalog.Get("desmume");

        Assert.Null(PermanentRepel.UnavailableReason(rom, desmume, false, false));
        Assert.Null(PermanentRepel.UnavailableReason(rom with { Sha1 = "randomise" }, desmume, false, false));
        Assert.True(PermanentRepel.Supports(rom, desmume));

        Assert.Contains("partagée", PermanentRepel.UnavailableReason(rom, desmume, true, false));
        Assert.Contains("triche", PermanentRepel.UnavailableReason(rom, desmume, false, true));
        Assert.Contains("version", PermanentRepel.UnavailableReason(rom with { Revision = 1 }, desmume, false, false));
        Assert.Contains("version", PermanentRepel.UnavailableReason(rom with { GameCode = "IREF" }, desmume, false, false));
        Assert.Contains("moteur", PermanentRepel.UnavailableReason(rom, CoreCatalog.Get("melondsds"), false, false));
    }

    [Fact]
    public void Noir_a_les_memes_limites_que_Noir_2()
    {
        var rom = Synth.Rom(GameSystem.NintendoDS, "IRBF"); var desmume = CoreCatalog.Get("desmume");
        Assert.Null(PermanentRepel.UnavailableReason(rom, desmume, false, false));
        Assert.Contains("partagée", PermanentRepel.UnavailableReason(rom, desmume, true, false));
        Assert.Contains("triche", PermanentRepel.UnavailableReason(rom, desmume, false, true));
        Assert.Contains("moteur", PermanentRepel.UnavailableReason(rom, CoreCatalog.Get("melondsds"), false, false));
        Assert.Contains("version", PermanentRepel.UnavailableReason(rom with { Revision = 1 }, desmume, false, false));
    }

    [Fact]
    public void Repousse_de_Noir_ne_touche_pas_au_code_de_Noir_2()
    {
        var memory = FieldMemory(Black2Check); var before = memory.Bytes(BlackCheck, 8);
        PermanentRepel.Sync(memory, true, () => true, PermanentRepel.Black);
        Assert.Equal(before, memory.Bytes(BlackCheck, 8)); Assert.Equal(PermanentRepel.CompareWithZero, memory.U16(Black2Check + 4));
    }
}
