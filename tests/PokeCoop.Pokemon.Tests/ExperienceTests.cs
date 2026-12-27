using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon.Experience;

namespace PokeCoop.Pokemon.Tests;

public class ExperienceTests
{
    const uint Mailbox = 0x0203FFEC, Party = 0x020244EC, Task = 0x03005E00;
    const uint CandyHook = 0x08FF8011;

    [Fact]
    public void Cartridge_header_and_hook_signatures_do_not_identify_a_modified_game()
    {
        var rom = new byte[0x1000000];
        "BPEE"u8.CopyTo(rom.AsSpan(0xAC));
        rom.AsSpan(0xFF8000).Fill(0xFF);
        Synth.Put32(rom, 0x31BD9C, 0x0804A32D);
        Synth.Put32(rom, 0x0FDF44, 0x081B7405);
        var program = new byte[20];
        Synth.Put32(program, 0, 0x31505850);
        Synth.Put32(program, 4, 0x08FF800D);
        Synth.Put32(program, 8, CandyHook);

        Assert.Null(Gen3Experience.Prepare(rom, out var unsupported));
        Assert.Null(unsupported);

        var copy = Assert.IsType<byte[]>(Gen3Experience.Install(rom, program));
        Assert.Equal(0x08FF800Du, BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(0x31BD9C)));
        Assert.Equal(CandyHook, BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(0x0FDF44)));
        Assert.Equal(0x0804A32Du, BinaryPrimitives.ReadUInt32LittleEndian(rom.AsSpan(0x31BD9C)));
        Assert.Equal(0xFF, rom[0xFF8000]);

        rom[^1] = 0;
        Assert.Null(Gen3Experience.Install(rom, program));
        rom[^1] = 0xFF;
        Synth.Put32(rom, 0x0FDF40, 0x081B7405);
        Assert.Null(Gen3Experience.Install(rom, program));
    }

    [Theory]
    [InlineData(12, 1000, 13, 30)]
    [InlineData(13, 1030, 13, 0)]
    [InlineData(15, 1100, 13, 0)]
    public void Pending_native_award_is_bounded_without_editing_the_party(int level, uint xp, int cap, int expected)
    {
        var rom = new byte[0x324000];
        Synth.Put32(rom, 0x31F72C + 13 * 4, 1030);
        var patch = new Gen3Experience(rom, CandyHook);
        var memory = FakeMemory.Gba();
        var mon = Synth.Mon3(7, 25, 16, 20, level: level);
        Synth.Put32(mon, 0x24, xp);
        var party = MonCodec.EncodeGen3(mon);
        memory.Set(Party, party);
        memory.Set(0x030026F9, 2);
        memory.Set(0x02024490, 4);
        memory.Set32(0x02024068, 1);
        memory.Set(0x02023064, 25, 0, 0xB8, 0x0B);
        memory.Set32(Task, 0x08059401);
        memory.Set(Task + 4, 1);
        memory.Set16(Task + 10, 3000);
        memory.Set32(0x03006328, 0x081B7405);

        Assert.True(patch.Apply(memory, 70, cap));
        Assert.Equal(expected, memory.U16(0x02023066));
        Assert.Equal(expected, memory.U16(Task + 10));
        Assert.Equal(party, memory.Bytes(Party, party.Length));
        Assert.Equal(CandyHook, memory.U32(0x03006328));
        Assert.Equal(0x58500000u | ((uint)cap << 8) | 70, memory.U32(Mailbox));

        Assert.True(patch.Apply(memory, 0, 0));
        Assert.Equal(0u, memory.U32(Mailbox));
        Assert.Equal(expected, memory.U16(Task + 10));
    }

    [Fact]
    public void Cable_and_other_tasks_do_not_receive_writes()
    {
        var patch = new Gen3Experience(new byte[0x324000], CandyHook);
        var memory = FakeMemory.Gba();
        memory.Set(0x030026F9, 2);
        memory.Set32(0x02022FEC, 2);
        memory.Set32(Task, 0x080591B9);
        memory.Set(Task + 4, 1);
        memory.Set16(Task + 10, 100);
        Assert.True(patch.Apply(memory, 50, 1));
        Assert.Equal(100, memory.U16(Task + 10));

        memory.Set32(0x02022FEC, 0);
        memory.Set32(Task, 0x08059403);
        Assert.True(patch.Apply(memory, 50, 1));
        Assert.Equal(100, memory.U16(Task + 10));
    }

    [Fact]
    public void Cap_uses_the_current_badges_and_only_uses_peers_in_a_room()
    {
        var memory = FakeMemory.Gba();
        memory.Set32(0x03005D8C, 0x02030000);
        memory.Set16(0x0203137C, 0x380);
        int badges = Gen3Experience.Badges(memory);
        Assert.Equal(3, badges);
        var rules = new ChallengeRules(ChallengeMode.Nuzlocke, LevelCaps: "5, 6, 8, 12");
        var solo = new ChallengeEngine { SharedLevelCap = false };
        var room = new ChallengeEngine();
        foreach (var engine in new[] { solo, room })
        {
            engine.Start("local", rules);
            engine.Meet("peer", "Partenaire", 1);
        }
        Assert.Equal(12, solo.LevelCapFor(Gen3Experience.GameName, badges));
        Assert.Equal(6, room.LevelCapFor(Gen3Experience.GameName, badges));
        Assert.Equal(5, room.LevelCapFor(Gen3Experience.GameName, 0));
    }
}
