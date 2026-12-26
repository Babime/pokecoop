using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;

namespace PokeCoop.Pokemon.Tests;

public class PermanentRepelTests
{
    const uint GameSystemPtr = 0x021410F4, SystemWork = 0x02200000, RepelCheck = PermanentRepel.RepelCheck;

    static FakeMemory FieldMemory()
    {
        var memory = FakeMemory.Ds();
        memory.Set32(GameSystemPtr, SystemWork);
        memory.Set32(SystemWork + 0x10, 0x0218185D);
        memory.Set32(SystemWork + 0x20, 0x02210000);
        memory.Set32(RepelCheck, 0xF978F66D);
        memory.Set16(RepelCheck + 4, PermanentRepel.CompareWithZero);
        memory.Set16(RepelCheck + 6, 0xD103);
        return memory;
    }

    [Fact]
    public void Repousse_applique_et_restaure_en_vidant_le_jit_une_seule_fois()
    {
        var memory = FieldMemory();
        var before = memory.Bytes(RepelCheck, 8);
        int flushes = 0;
        bool Flush() { flushes++; return true; }

        PermanentRepel.Sync(memory, true, Flush);
        Assert.Equal(PermanentRepel.CompareWithSelf, memory.U16(RepelCheck + 4));
        Assert.Equal(1, flushes);

        // Déjà en place : aucun vidage JIT supplémentaire aux images suivantes, même pendant un menu.
        memory.Set32(SystemWork + 0x18, 0x02220000);
        PermanentRepel.Sync(memory, true, Flush);
        Assert.Equal(PermanentRepel.CompareWithSelf, memory.U16(RepelCheck + 4));
        Assert.Equal(1, flushes);

        // Coupure : restauration immédiate + un seul vidage JIT.
        PermanentRepel.Sync(memory, false, Flush);
        Assert.Equal(before, memory.Bytes(RepelCheck, 8));
        Assert.Equal(2, flushes);

        PermanentRepel.Sync(memory, false, Flush);
        Assert.Equal(2, flushes);
    }

    [Fact]
    public void Repousse_annule_si_le_vidage_jit_echoue()
    {
        var memory = FieldMemory();
        PermanentRepel.Sync(memory, true, () => false);
        Assert.Equal(PermanentRepel.CompareWithZero, memory.U16(RepelCheck + 4));
    }

    [Fact]
    public void Etat_enregistre_ne_garde_pas_la_modification_du_repousse()
    {
        var memory = FieldMemory();
        PermanentRepel.Sync(memory, true, () => true);
        Assert.Equal(PermanentRepel.CompareWithSelf, memory.U16(RepelCheck + 4));

        // Capture d'état (F5 ou reprise) pendant que le Repousse est actif.
        ushort capturedCmp = 0;
        byte[]? saved = PermanentRepel.CleanSaveState(memory, () =>
        {
            capturedCmp = memory.U16(RepelCheck + 4);
            return memory.Bytes(RepelCheck, 8);
        });

        Assert.NotNull(saved);
        Assert.Equal(PermanentRepel.CompareWithZero, capturedCmp);
        // La RAM active conserve le Repousse en cours.
        Assert.Equal(PermanentRepel.CompareWithSelf, memory.U16(RepelCheck + 4));

        // Rechargement de cet état dans une séance où le Repousse est coupé : aucune trace de la modification.
        var reloaded = FieldMemory();
        reloaded.Set(RepelCheck, saved!);
        int flushes = 0;
        PermanentRepel.Sync(reloaded, false, () => { flushes++; return true; });
        Assert.Equal(PermanentRepel.CompareWithZero, reloaded.U16(RepelCheck + 4));
        Assert.Equal(0, flushes);
    }

    [Fact]
    public void Repousse_ignore_les_evenements_et_refuse_un_code_inattendu()
    {
        var memory = FieldMemory();
        memory.Set32(SystemWork + 0x18, 0x02220000);
        PermanentRepel.Sync(memory, true, () => true);
        Assert.Equal(PermanentRepel.CompareWithZero, memory.U16(RepelCheck + 4));

        memory.Set32(SystemWork + 0x18, 0);
        memory.Set16(RepelCheck + 6, 0xD105);
        PermanentRepel.Sync(memory, true, () => true);
        Assert.Equal(PermanentRepel.CompareWithZero, memory.U16(RepelCheck + 4));
    }

    [Fact]
    public void Repousse_explique_pourquoi_il_est_indisponible()
    {
        var rom = Synth.Rom(GameSystem.NintendoDS, "IREO") with { Sha1 = "e51e6dfb8678a3d19dcd2a10691b96a569ca0abb" };
        var desmume = CoreCatalog.Get("desmume");

        Assert.Null(PermanentRepel.UnavailableReason(rom, desmume, false, null, false));
        Assert.Null(PermanentRepel.UnavailableReason(rom, desmume, false, new(ChallengeMode.None), false));
        Assert.True(PermanentRepel.Supports(rom, desmume));

        Assert.Contains("partagée", PermanentRepel.UnavailableReason(rom, desmume, true, null, false));
        Assert.Contains("défi", PermanentRepel.UnavailableReason(rom, desmume, false, new(ChallengeMode.Nuzlocke), false));
        Assert.Contains("défi", PermanentRepel.UnavailableReason(rom, desmume, false, new(ChallengeMode.SoulLink), false));
        Assert.Contains("triche", PermanentRepel.UnavailableReason(rom, desmume, false, null, true));
        Assert.Contains("version", PermanentRepel.UnavailableReason(rom with { Revision = 1 }, desmume, false, null, false));
        Assert.Contains("version", PermanentRepel.UnavailableReason(rom with { Sha1 = "" }, desmume, false, null, false));
        Assert.Contains("moteur", PermanentRepel.UnavailableReason(rom, CoreCatalog.Get("melondsds"), false, null, false));
    }
}
