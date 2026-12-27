using PokeCoop.Core.Emulation;
using PokeCoop.Pokemon.Experience;

namespace PokeCoop.Pokemon.Tests;

public class Gen5ExperienceTests
{
    const uint Place = Gen5Experience.Place, Config = Place + 4, Main = 0x02010000, Overlay = 0x021A0000, Site = Overlay + 0x100;
    const uint Original = 0xEC96F6DE;
    static readonly byte[] Program = Gen5Experience.LoadProgram();

    static byte[] Code(int length, int seed)
    {
        var code = new byte[length];
        new Random(seed).NextBytes(code);
        return code;
    }

    /// <summary>A console whose code is made up, and an adapter expecting exactly that code.</summary>
    static (FakeMemory Memory, Gen5Experience Adapter) Game()
    {
        var memory = FakeMemory.Ds();
        memory.Set(0x023FFE0C, "IREO"u8.ToArray());
        memory.Set(Main, Code(64, 1));
        LoadOverlay(memory);
        Gen5Experience.Section main = new(0, 0, [(Main, 64)], []);
        Gen5Experience.Section overlay = new(0, Overlay, [(Overlay + 0x80, 0x100)], [(Site, Original, 8)]);
        main = main with { Sum = Gen5Experience.Sum(memory, main) };
        overlay = overlay with { Sum = Gen5Experience.Sum(memory, overlay) };
        return (memory, new(Program, main, [overlay]));
    }
    static void LoadOverlay(FakeMemory memory)
    {
        memory.Set(Overlay, Code(0x200, 2));
        memory.Set32(Site, Original);
    }

    [Fact]
    public void Embedded_program_fits_its_place_and_every_entry_is_inside()
    {
        Assert.InRange(Program.Length, 20, 0x400);
        Assert.Equal(0u, BitConverter.ToUInt32(Program, 4));
        foreach (int entry in new[] { 8, 12, 16 })
        {
            uint at = BitConverter.ToUInt32(Program, entry);
            Assert.Equal(1u, at & 1);
            Assert.InRange(at, Place + 20, Place + (uint)Program.Length);
        }
    }

    [Fact]
    public void Calls_are_encoded_like_the_game_does()
    {
        // Two original calls of IREO: battle to main program, party menu to main program.
        Assert.Equal(0xFBBEF664, Gen5Experience.Call(0x021AF070, 0x020137F1));
        Assert.Equal(0xFBE7F67A, Gen5Experience.Call(0x021A2526, 0x0201CCF9));
        Assert.Equal(0xF802F000, Gen5Experience.Call(0x02000000, 0x02000009));
    }

    [Fact]
    public void Only_the_exact_game_is_changed()
    {
        Assert.Null(Gen5Experience.Create("IRDO"));
        Assert.Null(Gen5Experience.Create("IREF"));
        Assert.NotNull(Gen5Experience.Create("IREO"));

        void Untouched(Action<FakeMemory> change)
        {
            var (memory, adapter) = Game();
            change(memory);
            var before = (byte[])memory.Raw(0).Clone();
            for (int i = 0; i < 5; i++)
                Assert.False(adapter.Apply(memory, 70, 20));
            Assert.Equal(before, memory.Raw(0));
        }
        Untouched(m => m.Set(0x023FFE0F, (byte)'F'));      // another language
        Untouched(m => m.Set(0x023FFE1E, 1));              // another revision
        Untouched(m => m.Set(Main + 5, 0xAA, 0x55));       // modified main program
        Untouched(m => m.Set(Place + 0x3F0, 1));           // memory already used by something else
    }

    [Fact]
    public void Calls_are_redirected_once_the_overlay_is_whole_and_again_after_each_reload()
    {
        var (memory, adapter) = Game();
        uint hook = Gen5Experience.Call(Site, BitConverter.ToUInt32(Program, 8));
        for (int battle = 0; battle < 2; battle++)
        {
            LoadOverlay(memory);
            byte final = memory.U8(Overlay);
            memory.Set(Overlay, 0);
            Assert.True(adapter.Apply(memory, 70, 20));
            Assert.Equal(Original, memory.U32(Site));      // first sight: maybe still being unpacked
            memory.Set(Overlay, final);
            Assert.True(adapter.Apply(memory, 70, 20));
            Assert.Equal(Original, memory.U32(Site));      // it moved since
            Assert.True(adapter.Apply(memory, 70, 20));
            Assert.Equal(hook, memory.U32(Site));
        }
        var placed = (byte[])memory.Raw(0).Clone();
        Assert.True(adapter.Apply(memory, 70, 20));
        Assert.Equal(placed, memory.Raw(0));

        // A state from another version of the program: same place, other entries.
        memory.Set32(Place + 8, Place + 0x101);
        memory.Set32(Site, Gen5Experience.Call(Site, Place + 0x101));
        for (int i = 0; i < 3; i++)
            Assert.True(adapter.Apply(memory, 70, 20));
        Assert.Equal(placed, memory.Raw(0));
    }

    [Fact]
    public void A_modified_overlay_is_left_alone_and_reported()
    {
        var (memory, adapter) = Game();
        memory.Set(Overlay + 0x90, 1, 2, 3);
        bool ready = true;
        for (int i = 0; i < 100; i++)
            ready = adapter.Apply(memory, 70, 20);
        Assert.False(ready);
        Assert.Equal(Original, memory.U32(Site));
    }

    [Theory]
    [InlineData(70, 13, 0x58500D46u)]
    [InlineData(0, 13, 0x58500D00u)]
    [InlineData(100, 0, 0x58500064u)]
    [InlineData(30, 0, 0u)]
    [InlineData(0, 0, 0u)]
    public void Rules_are_rewritten_before_every_frame(int share, int cap, uint expected)
    {
        var (memory, adapter) = Game();
        memory.Set32(Config, 0);
        Assert.True(adapter.Apply(memory, share, cap));
        Assert.Equal(expected, memory.U32(Config));
        memory.Set32(Config, 0x58506464);                  // old state
        Assert.True(adapter.Apply(memory, share, cap));
        Assert.Equal(expected, memory.U32(Config));
    }

    [Fact]
    public void Synchronized_games_get_nothing_installed()
    {
        var (memory, adapter) = Game();
        var before = (byte[])memory.Raw(0).Clone();
        adapter.Silence(memory);
        Assert.Equal(before, memory.Raw(0));
        adapter.Apply(memory, 70, 20);
        adapter.Silence(memory);
        Assert.Equal(0u, memory.U32(Config));
    }

    [Fact]
    public void Badges_come_from_the_loaded_save()
    {
        var memory = FakeMemory.Ds();
        Assert.Equal(-1, Gen5Experience.Badges(memory));
        memory.Set32(0x02140F60, 0x02200000);
        memory.Set32(0x02200010, 0x02200100);
        Assert.Equal(-1, Gen5Experience.Badges(memory));
        memory.Set32(0x02200134, 0x02210000);
        memory.Set(0x02210000 + 0x21104, 0b0000_0111);
        Assert.Equal(3, Gen5Experience.Badges(memory));
    }
}
