using PokeCoop.Core.Emulation;
using PokeCoop.Pokemon.Experience;

namespace PokeCoop.Pokemon.Tests;

public class Gen5ExperienceTests
{
    const uint Place = Gen5Experience.Place, Config = Place + 4, Main = 0x02010000, Overlay = 0x021A0000, Site = Overlay + 0x100;
    const uint Original = 0xEC96F6DE;
    static readonly byte[] Program = Gen5Experience.LoadProgram(Gen5Experience.Black2);
    static Gen5Experience.Edition Edition(string code) => code == "IREO" ? Gen5Experience.Black2 : Gen5Experience.Black;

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
        return (memory, new(Program, Gen5Experience.Black2 with { Main = main, Overlays = [overlay] }));
    }
    static void LoadOverlay(FakeMemory memory)
    {
        memory.Set(Overlay, Code(0x200, 2));
        memory.Set32(Site, Original);
    }

    [Theory]
    [InlineData("IREO")]
    [InlineData("IRBF")]
    public void Embedded_program_fits_its_place_and_every_entry_is_inside(string code)
    {
        var program = Gen5Experience.LoadProgram(Edition(code));
        Assert.InRange(program.Length, 20, 0x400);
        Assert.Equal(0u, BitConverter.ToUInt32(program, 4));
        foreach (int entry in new[] { 8, 12, 16 })
        {
            uint at = BitConverter.ToUInt32(program, entry);
            Assert.Equal(1u, at & 1);
            Assert.InRange(at, Place + 20, Place + (uint)program.Length);
        }
    }

    [Theory]
    [InlineData("IREO")]
    [InlineData("IRBF")]
    public void Every_game_function_called_by_the_program_is_checked_before(string code)
    {
        var game = Edition(code);
        var program = Gen5Experience.LoadProgram(game);
        var called = Enumerable.Range(5, program.Length / 4 - 5).Select(i => BitConverter.ToUInt32(program, i * 4)).Where(a => a is >= 0x02000000 and < Place).Distinct().ToList();
        Assert.Equal(8, called.Count);
        var known = game.Overlays[0].Code.Concat(game.Main.Code).ToList();
        Assert.All(called, a => Assert.Contains(known, c => a >= c.At && a < c.At + c.Length));
        Assert.All(game.Overlays, o => Assert.All(o.Calls, c => Assert.Contains(o.Code, p => c.At >= p.At && c.At + 4 <= p.At + p.Length)));
    }

    [Fact]
    public void Calls_are_encoded_like_the_game_does()
    {
        // Two original calls of IREO: battle to main program, party menu to main program.
        Assert.Equal(0xFBBEF664, Gen5Experience.Call(0x021AF070, 0x020137F1));
        Assert.Equal(0xFBE7F67A, Gen5Experience.Call(0x021A2526, 0x0201CCF9));
        // The same ones in IRBF.
        Assert.Equal(0xFE6BF645, Gen5Experience.Call(0x021CB48E, 0x02011169));
        Assert.Equal(0xFFF1F659, Gen5Experience.Call(0x021BDE36, 0x02017E1D));
        Assert.Equal(0xFD52F659, Gen5Experience.Call(0x021BE374, 0x02017E1D));
        Assert.Equal(0xF802F000, Gen5Experience.Call(0x02000000, 0x02000009));
    }

    [Fact]
    public void Only_the_exact_game_is_changed()
    {
        Assert.Null(Gen5Experience.Create("IRDO"));
        Assert.Null(Gen5Experience.Create("IREF"));
        Assert.Null(Gen5Experience.Create("IRBO"));
        Assert.Null(Gen5Experience.Create("IRAF"));
        Assert.Equal("Pokémon Noir 2", Gen5Experience.Create("IREO")!.GameName);
        Assert.Equal("Pokémon Noir", Gen5Experience.Create("IRBF")!.GameName);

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
    public void The_challenge_cap_of_Black_follows_its_own_gym_leaders()
    {
        var name = Gen5Experience.Create("IRBF")!.GameName;
        Assert.Equal([14, 20, 23, 27, 31, 35, 39, 43, 54], Enumerable.Range(0, 9).Select(b => LevelCaps.For(LevelCaps.Auto, name, b)));
    }

    [Theory]
    [InlineData("IREO", 0x02140F60u, 0x21104u)]
    [InlineData("IRBF", 0x021460E8u, 0x21204u)]
    public void Badges_come_from_the_loaded_save(string code, uint control, uint badge)
    {
        var memory = FakeMemory.Ds();
        var game = Gen5Experience.Create(code)!;
        Assert.Equal(-1, game.ReadBadges(memory));
        memory.Set32(control, 0x02200000);
        memory.Set32(0x02200010, 0x02200100);
        Assert.Equal(-1, game.ReadBadges(memory));
        memory.Set32(0x02200134, 0x02210000);
        memory.Set(0x02210000 + badge, 0b0000_0111);
        Assert.Equal(3, game.ReadBadges(memory));
    }
}
