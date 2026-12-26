using PokeCoop.Core.Emulation;

namespace PokeCoop.Pokemon.Tests;

public class NativeFieldOverlayTests
{
    [Theory]
    [InlineData("BPEE", "f3ae088181bf583e55daf962a92bb46f4f1d07b7")]
    [InlineData("BPEF", "ca666651374d89ca439007bed54d839eb7bd14d0")]
    public void Emeraude_masque_pendant_le_verrouillage_des_controles(string code, string sha)
    {
        var rom = Synth.Rom(GameSystem.GameBoyAdvance, code) with { Sha1 = sha };
        var memory = FakeMemory.Gba();
        uint controls = NativeFieldOverlay.EmeraldLock(rom);

        Assert.Equal(0x03000F2Cu, controls);
        Assert.True(NativeFieldOverlay.EmeraldIsClear(memory, controls));
        memory.Set(controls, 1);
        Assert.False(NativeFieldOverlay.EmeraldIsClear(memory, controls));
        Assert.False(NativeFieldOverlay.EmeraldIsClear(FakeMemory.Ds(), controls));
        Assert.Equal(0u, NativeFieldOverlay.EmeraldLock(rom with { Revision = 1 }));
        Assert.Equal(0u, NativeFieldOverlay.EmeraldLock(rom with { Sha1 = "" }));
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
}
