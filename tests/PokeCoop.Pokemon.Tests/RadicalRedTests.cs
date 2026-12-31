using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Jeux;

namespace PokeCoop.Pokemon.Tests;

public class RadicalRedTests
{
    static readonly RadicalRed Game = new();

    [Fact]
    public void Un_autre_hack_de_Rouge_Feu_ne_recoit_pas_les_adresses()
    {
        var other = new RomIdentity("", GameSystem.GameBoyAdvance, "", "BPRE", 0, 1 << 25, new string('0', 40));
        Assert.False(Game.Matches(other));
        Assert.Null(Game.Tracker(FakeMemory.Gba(), other));
    }

    [Fact]
    public void Numero_national_des_formes_et_des_noms_abreges()
    {
        string path = Path.GetTempFileName();
        try
        {
            using (var f = File.OpenWrite(path))
            {
                f.Position = 0x18218F0 + (1374 - 1) * 2;
                f.Write(BitConverter.GetBytes((ushort)1020));
                f.Write(BitConverter.GetBytes((ushort)162));
            }
            using var image = new RomImage(path);
            Assert.Equal(1020, RadicalRed.National(image, 1374));
            Assert.Equal(0, RadicalRed.National(image, 1375));
            Assert.Equal(0, RadicalRed.National(image, 0));
        }
        finally { File.Delete(path); }
    }
}
