using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;

namespace PokeCoop.Pokemon.Tests;

public class NativeFieldOverlayTests
{
    /// <summary>Fausse cartouche d'Émeraude sur le disque ; mélangée, son empreinte n'est pas connue.</summary>
    static RomIdentity Emerald(string code, string name, bool changed = false)
    {
        var bytes = Synth.EmeraldRom(code); if (changed) bytes[Gba.EmeraldRom.ByCode(code)!.LockControls] = 0;
        Synth.Put32(bytes, 0x120, 0x08000201); var path = Path.Combine(AppContext.BaseDirectory, name); File.WriteAllBytes(path, bytes); return Synth.Rom(GameSystem.GameBoyAdvance, code, path: path);
    }

    [Theory]
    [InlineData("BPEE")]
    [InlineData("BPEF")]
    public void Emeraude_masque_pendant_le_verrouillage_des_controles(string code)
    {
        var rom = Emerald(code, $"menus-{code}.gba");
        if (code == "BPEE") { Assert.Equal(0u, NativeFieldOverlay.EmeraldLock(rom)); rom = rom with { Sha1 = "F3AE088181BF583E55DAF962A92BB46F4F1D07B7" }; } // l'anglaise : seulement celle d'origine, comme en 0.5.0
        var memory = FakeMemory.Gba();
        uint controls = NativeFieldOverlay.EmeraldLock(rom);

        Assert.Equal(0x03000F2Cu, controls);
        Assert.True(NativeFieldOverlay.EmeraldIsClear(memory, controls));
        memory.Set(controls, 1);
        Assert.False(NativeFieldOverlay.EmeraldIsClear(memory, controls));
        Assert.False(NativeFieldOverlay.EmeraldIsClear(FakeMemory.Ds(), controls));
        Assert.Equal(0u, NativeFieldOverlay.EmeraldLock(rom with { Revision = 1 }));
        Assert.Equal(0u, NativeFieldOverlay.EmeraldLock(rom with { GameCode = "BPED" }));
        Assert.Equal(0u, NativeFieldOverlay.EmeraldLock(Emerald(code, $"menus-autre-{code}.gba", true)));
    }

    [Fact]
    public void Noir2_exige_la_carte_et_masque_pendant_un_evenement()
    {
        const uint system = 0x02200000;
        var memory = FakeMemory.Ds();
        Assert.False(NativeFieldOverlay.Black2IsClear(memory));

        memory.Set32(0x021410F4, system);
        memory.Set32(system + 0x10, 0x0218185D);
        Assert.False(NativeFieldOverlay.Black2IsClear(memory));

        memory.Set32(system + 0x20, 0x02210000);
        Assert.True(NativeFieldOverlay.Black2IsClear(memory));

        memory.Set32(system + 0x18, 0x02220000);
        Assert.False(NativeFieldOverlay.Black2IsClear(memory));
        memory.Set32(system + 0x18, 0);
        memory.Set(system + 0x35, 1);
        Assert.False(NativeFieldOverlay.Black2IsClear(memory));
    }

    [Fact]
    public void Noir_exige_la_carte_et_masque_pendant_un_evenement()
    {
        const uint system = 0x02200000;
        var memory = FakeMemory.Ds(); var noir = new Jeux.Noir();
        Assert.False(noir.FieldClear(memory));

        memory.Set32(0x021461C8, system);
        memory.Set32(system + 0x10, 0x02189FF5);
        Assert.False(noir.FieldClear(memory));

        memory.Set32(system + 0x20, 0x02210000);
        memory.Set32(system + 0x34, 0x5544); // là où Noir 2 garde eventRunning, Noir a autre chose
        Assert.True(noir.FieldClear(memory));

        memory.Set32(system + 0x18, 0x02220000);
        Assert.False(noir.FieldClear(memory));
        memory.Set32(system + 0x18, 0);
        memory.Set(system + 0x31, 1);
        Assert.False(noir.FieldClear(memory));
    }

    [Fact]
    public void Jeux_sans_detecteur_natif_conservent_la_surimpression_sur_la_carte()
    {
        var a = GbTracker.Red;
        var gb = FakeMemory.Gb();
        gb.Set(a.Name, Synth.Gb("Red")); gb.Set(a.Id, 0x12, 0x34); gb.Set(a.Party, 1, 0x54, 0xFF); gb.Set(a.Nicks, Synth.Gb("PIKA"));
        gb.Set(a.Party + 8, 0x54, 0, 18); gb.Set(a.Party + 8 + 0x1B, 0xA0, 0xAA); gb.Set(a.Party + 8 + 0x21, 7, 0, 22);
        gb.Set(a.MapId, 12); gb.Set(a.X, 5); gb.Set(a.Y, 6);
        var gbTracker = GameTrackers.Create(gb, Synth.Rom(GameSystem.GameBoy, "", "POKEMON RED"));
        TrackerSnapshot s = null!;
        for (int i = 0; i < 40; i++) s = gbTracker.Update(i);
        Assert.True(s.InOverworld);
        Assert.True(s.FieldOverlayClear);

        // Émeraude reconstruite, aux adresses inconnues : pas de détecteur natif -> retombe sur InOverworld
        var em = Gen3Tracker.Emerald.Known;
        var gba = FakeMemory.Gba();
        const uint sb1 = 0x02010000, sb2 = 0x02018000;
        gba.Set32(em.Sb1Ptr, sb1); gba.Set32(em.Sb2Ptr, sb2); gba.Set(sb2, Synth.Gba("Nico", 8)); gba.Set32(sb2 + 0xA, 0x12345678);
        gba.Set(sb1 + 4, 3, 0); gba.Set(sb1 + 0x234, 1); gba.Set(em.PartyCount, 1); gba.Set(em.Party, MonCodec.EncodeGen3(Synth.Mon3(111, 25, 15, 33)));
        gba.Set32(em.Main, 0x08000101); gba.Set32(em.Main + 4, 0x08000201);
        gba.Set(em.Objects, 1); gba.Set(em.Objects + 8, 0xFF, 0, 3); gba.Set16(em.Objects + 0x10, 17); gba.Set16(em.Objects + 0x12, 15);
        gba.Set(em.Sprites + 0x3E, 1); gba.Set32(em.Header, 0x08300000); // une carte est chargée
        gba.Set(0x03000F2C, 1); // verrouillé en mémoire

        var unknownEmerald = GameTrackers.Create(gba, Emerald("BPEE", "overlay-autre.gba", true));
        Assert.True(unknownEmerald.Update(1).FieldOverlayClear);

        foreach (var known in new[] { Emerald("BPEF", "overlay.gba"), Emerald("BPEE", "overlay-us.gba") with { Sha1 = "f3ae088181bf583e55daf962a92bb46f4f1d07b7" } })
        {
            gba.Set(0x03000F2C, 1);
            var emerald = GameTrackers.Create(gba, known);
            Assert.False(emerald.Update(1).FieldOverlayClear);
            gba.Set(0x03000F2C, 0);
            Assert.True(emerald.Update(2).FieldOverlayClear);
        }
    }
}
