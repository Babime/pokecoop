using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Gba;

namespace PokeCoop.Pokemon.Tests;

public class ExperienceTests
{
    const uint Mailbox = 0x0203FFEC, Party = 0x020244EC, Task = 0x03005E00;

    [Theory]
    [InlineData("BPEE")]
    [InlineData("BPEF")]
    public void Both_languages_are_patched_even_when_the_game_data_is_randomized(string code)
    {
        var rom = Synth.EmeraldRom(code);
        new Random(4).NextBytes(rom.AsSpan(EmeraldRom.ByCode(code)!.Species, 412 * 28));          // a randomizer rewrites data, never these routines
        var before = (byte[])rom.Clone();
        var copy = Assert.IsType<byte[]>(Gen3Experience.Prepare(rom, true, out var experience));
        Assert.NotNull(experience);
        Assert.Equal(before, rom);
        var entry = BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(Synth.EmeraldExp(code)));
        Assert.InRange(entry, 0x08FF8000u, 0x08FF9FFFu);

        var quiet = Gen3Experience.Prepare(rom, false, out _)!;
        Assert.True(quiet.AsSpan(0, 0xFF8000).SequenceEqual(rom.AsSpan(0, 0xFF8000)));

        rom[0xFF8000] = 0;
        Assert.Null(Gen3Experience.Prepare(rom, true, out var none));
        Assert.Null(none);
    }

    [Fact]
    public void Another_game_built_from_the_same_code_is_refused()
    {
        var rom = Synth.EmeraldRom("BPEF");
        rom[EmeraldRom.French.LockControls + 8] ^= 4;                                              // the same function, with its variable elsewhere
        Assert.Null(Gen3Experience.Prepare(rom, true, out _));
        rom = Synth.EmeraldRom("BPEF");
        Synth.Put32(rom, Synth.EmeraldExp("BPEF"), 0x0804A331);
        Assert.Null(Gen3Experience.Prepare(rom, true, out _));
        rom = Synth.EmeraldRom("BPEF");
        rom[0xBC] = 1;
        Assert.Null(Gen3Experience.Prepare(rom, true, out _));
        Assert.Null(Gen3Experience.Prepare(rom[..0x800000], true, out _));
    }

    [Theory]
    [InlineData("BPEE")]
    [InlineData("BPEF")]
    public void A_two_player_battle_keeps_calling_the_experience_program(string code)
    {
        var rom = Synth.EmeraldRom(code);
        var xp = Gen3Experience.Prepare(rom, true, out _)!;
        uint award = BinaryPrimitives.ReadUInt32LittleEndian(xp.AsSpan(Synth.EmeraldExp(code)));
        var all = EmeraldRom.Install(rom, true, out var experience)!;
        Assert.NotNull(experience);
        uint first = BinaryPrimitives.ReadUInt32LittleEndian(all.AsSpan(Synth.EmeraldExp(code)));
        Assert.InRange(first, 0x08FF4000u, 0x08FF7FFFu);
        // The two-player program keeps the function it displaced and calls it for each of its player's Pokémon.
        var hook = Enumerable.Range(0, 20).Select(n => 0xFF4010 + n * 16).Single(at => BinaryPrimitives.ReadInt32LittleEndian(all.AsSpan(at)) == 3);
        Assert.Equal(award, BinaryPrimitives.ReadUInt32LittleEndian(all.AsSpan((int)(BinaryPrimitives.ReadUInt32LittleEndian(all.AsSpan(hook + 12)) & 0xFFFFFF))));
        Assert.Equal(0x31524554u, BinaryPrimitives.ReadUInt32LittleEndian(all.AsSpan(0xFFA000)));

        var quiet = EmeraldRom.Install(rom, false, out _)!;
        Assert.True(quiet.AsSpan(0, 0xFF4000).SequenceEqual(rom.AsSpan(0, 0xFF4000)));
    }

    [Theory]
    [InlineData(12, 1000, 13, 30)]
    [InlineData(13, 1030, 13, 0)]
    [InlineData(15, 1100, 13, 0)]
    public void Pending_native_award_is_bounded_without_editing_the_party(int level, uint xp, int cap, int expected)
    {
        var rom = new byte[0x324000];
        Synth.Put32(rom, 0x31F72C + 13 * 4, 1030);
        var patch = new Gen3Experience(rom, EmeraldRom.English);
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
        memory.Set32(0x03006328, 0x08FF8011);                                                       // left by a quick state from version 0.5.0

        Assert.True(patch.Apply(memory, 70, cap));
        Assert.Equal(expected, memory.U16(0x02023066));
        Assert.Equal(expected, memory.U16(Task + 10));
        Assert.Equal(party, memory.Bytes(Party, party.Length));
        Assert.Equal(0x081B7405u, memory.U32(0x03006328));
        Assert.Equal(0x58500000u | ((uint)cap << 8) | 70, memory.U32(Mailbox));

        Assert.True(patch.Apply(memory, 0, 0));
        Assert.Equal(0u, memory.U32(Mailbox));
        Assert.Equal(expected, memory.U16(Task + 10));
    }

    [Fact]
    public void Cable_and_other_tasks_do_not_receive_writes()
    {
        var patch = new Gen3Experience(new byte[0x324000], EmeraldRom.English);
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
