using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Gba;
using PokeCoop.Pokemon.Voyage;

namespace PokeCoop.Pokemon.Tests;

/// <summary>L'Émeraude anglaise n'a pas été essayée avec les programmes de la 0.6.0 : elle garde exactement ce qu'elle avait dans la 0.5.0.</summary>
public class EnglishEmeraldTests
{
    const uint CandyHook = 0x08FF8011;

    [Fact]
    public void Rien_de_neuf_n_est_propose_sur_l_anglaise()
    {
        var rom = Synth.EmeraldRom("BPEE"); var path = Path.Combine(AppContext.BaseDirectory, "anglaise.gba"); File.WriteAllBytes(path, rom);
        try
        {
            foreach (var sha in new[] { "00", "f3ae088181bf583e55daf962a92bb46f4f1d07b7" })
            {
                var id = Synth.Rom(GameSystem.GameBoyAdvance, "BPEE", path: path) with { Size = rom.Length, Sha1 = sha };
                Assert.False(EmeraldRom.Is(id)); Assert.NotNull(TravelGames.UnavailableReason(id, false)); Assert.Null(VoyageGen3.Create(id));
                Assert.NotNull(PermanentRepel.UnavailableReason(id, CoreCatalog.Get("mgba"), false, false)); Assert.Null(DuoGame.Create(id, true));
            }
        }
        finally { File.Delete(path); }
        Assert.False(MoveMenu.Searched("BPEE")); Assert.False(MoveMenu.Known("BPEE"));
        foreach (bool active in new[] { true, false }) { Assert.Null(EmeraldRom.Prepare(rom, active, out var none)); Assert.Null(none); }   // en-tête et routines d'Émeraude, mais pas l'empreinte d'origine
    }

    [Fact]
    public void La_francaise_recoit_tout()
    {
        var rom = Synth.EmeraldRom("BPEF"); var copy = EmeraldRom.Prepare(rom, true, out var xp)!; Assert.IsType<Gen3Experience>(xp); Assert.Equal("", xp.StateRevision);
        Assert.Equal(EmeraldRom.Install(rom, true, out _), copy); Assert.True(DuoRom.Known("BPEF")); Assert.True(MoveMenu.Known("BPEF") && MoveMenu.Searched("BPEF"));
    }

    [Fact]
    public void L_anglaise_garde_le_programme_de_la_0_5_0()
    {
        var program = GbaProgram.Load("experience.anglais.bin");
        Assert.Equal("8853C1507F633332A99115BA35654DA0202D208C", Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(program)));

        var rom = new byte[0x1000000];
        "BPEE"u8.CopyTo(rom.AsSpan(0xAC));
        rom.AsSpan(0xFF8000).Fill(0xFF);
        Synth.Put32(rom, 0x31BD9C, 0x0804A32D);
        Synth.Put32(rom, 0x0FDF44, 0x081B7405);
        Assert.Null(EnglishEmeraldExperience.Prepare(rom, out var unsupported));
        Assert.Null(unsupported);

        var copy = Assert.IsType<byte[]>(EnglishEmeraldExperience.Install(rom, program));
        Assert.Equal(BinaryPrimitives.ReadUInt32LittleEndian(program.AsSpan(4)), BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(0x31BD9C)));
        Assert.Equal(BinaryPrimitives.ReadUInt32LittleEndian(program.AsSpan(8)), BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(0x0FDF44)));
        Assert.Equal(program, copy.AsSpan(0xFF8000, program.Length).ToArray());
        Assert.Equal(0x0804A32Du, BinaryPrimitives.ReadUInt32LittleEndian(rom.AsSpan(0x31BD9C)));

        rom[^1] = 0;
        Assert.Null(EnglishEmeraldExperience.Install(rom, program));
        rom[^1] = 0xFF;
        Synth.Put32(rom, 0x0FDF40, 0x081B7405);
        Assert.Null(EnglishEmeraldExperience.Install(rom, program));
        IGameExperience same = new EnglishEmeraldExperience(new byte[0x324000], CandyHook);
        Assert.Equal("/xp1", same.StateRevision);
    }

    [Theory]
    [InlineData(12, 1000, 13, 30)]
    [InlineData(13, 1030, 13, 0)]
    [InlineData(15, 1100, 13, 0)]
    public void Un_gain_en_attente_reste_borne(int level, uint xp, int cap, int expected)
    {
        const uint party = 0x020244EC, task = 0x03005E00;
        var rom = new byte[0x324000];
        Synth.Put32(rom, 0x31F72C + 13 * 4, 1030);
        var patch = new EnglishEmeraldExperience(rom, CandyHook);
        var memory = FakeMemory.Gba();
        var mon = Synth.Mon3(7, 25, 16, 20, level: level);
        Synth.Put32(mon, 0x24, xp);
        var raw = MonCodec.EncodeGen3(mon);
        memory.Set(party, raw);
        memory.Set(0x030026F9, 2);
        memory.Set(0x02024490, 4);
        memory.Set32(0x02024068, 1);
        memory.Set(0x02023064, 25, 0, 0xB8, 0x0B);
        memory.Set32(task, 0x08059401);
        memory.Set(task + 4, 1);
        memory.Set16(task + 10, 3000);
        memory.Set32(0x03006328, 0x081B7405);

        Assert.True(patch.Apply(memory, 70, cap));
        Assert.Equal(expected, memory.U16(0x02023066));
        Assert.Equal(expected, memory.U16(task + 10));
        Assert.Equal(raw, memory.Bytes(party, raw.Length));
        Assert.Equal(CandyHook, memory.U32(0x03006328));
        Assert.Equal(0x58500000u | ((uint)cap << 8) | 70, memory.U32(0x0203FFEC));
    }
}
