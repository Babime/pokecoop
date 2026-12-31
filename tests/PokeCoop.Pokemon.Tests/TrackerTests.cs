using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.Tests;

public class TrackerTests
{
    const uint Sb1 = 0x02010000, Sb2 = 0x02018000;

    static readonly Lazy<string> FakeRom = new(() => { var rom = new byte[0x1000]; Synth.Put32(rom, 0x120, 0x08000201); var p = Path.Combine(AppContext.BaseDirectory, "rom-factice.bin"); File.WriteAllBytes(p, rom); return p; });

    /// <summary>Partie de Rouge Feu minimale : fiche, équipe de deux, personnage en (10, 8) dehors.</summary>
    static (FakeMemory, IGameTracker) FireRed(bool cfru = false)
    {
        var a = Gen3Tracker.FrLg.Known; var m = FakeMemory.Gba();
        // ROM factice : la boucle de carte contient l'adresse de l'écran de carte.
        var path = FakeRom.Value;
        m.Set32(a.Sb1Ptr, Sb1); m.Set32(a.Sb2Ptr, Sb2); m.Set(Sb2, Synth.Gba("Nico", 8)); m.Set32(Sb2 + 0xA, 0x12345678); m.Set16(Sb2 + 0xE, 3); m.Set(Sb2 + 0x10, 20); m.Set32(Sb2 + 0xF20, 0xCAFE1234);
        m.Set32(Sb1 + 0x290, 5000 ^ 0xCAFE1234); m.Set16(Sb1 + 0x430, 4); m.Set16(Sb1 + 0x432, 7 ^ 0x1234); m.Set(Sb1 + 4, 3, 0); m.Set(Sb1 + 0x34, 2); m.Set(Sb1 + 0xEE0 + 0x104, 0b11);
        Func<byte[], byte[]> f = cfru ? x => x : x => MonCodec.EncodeGen3(x);
        m.Set(a.PartyCount, 2); m.Set(a.Party, f(Synth.Mon3(111, 25, 15, 33))); m.Set(a.Party + 100, f(Synth.Mon3(222, 4, 9, 20)));
        m.Set32(a.Main, 0x08000101); m.Set32(a.Main + 4, 0x08000201); m.Set(a.Header + 0x14, 88);
        m.Set(a.Objects, 1); m.Set(a.Objects + 8, 0xFF, 0, 3); m.Set16(a.Objects + 0x10, 17); m.Set16(a.Objects + 0x12, 15); m.Set16(a.Objects + 0x14, 17); m.Set16(a.Objects + 0x16, 15); m.Set(a.Objects + 0x18, 1);
        m.Set16(a.Sprites, 2 << 14); m.Set16(a.Sprites + 2, 2 << 14); m.Set16(a.Sprites + 0x20, 120); m.Set16(a.Sprites + 0x22, 72); m.Set(a.Sprites + 0x29, 0xF0); m.Set(a.Sprites + 0x3E, 1);
        m.Set(0x06010000, 0x21); m.Set16(a.Palette + 0x202, 0x1F); m.Set16(a.Palette + 0x204, 0x7C00);
        return (m, GameTrackers.Create(m, Synth.Rom(GameSystem.GameBoyAdvance, "BPRF", path: path)));
    }
    static TrackerSnapshot Run(FakeMemory m, IGameTracker t, int n = 3)
    {
        TrackerSnapshot s = null!; uint c = Gen3Tracker.FrLg.Known.Main + 0x24; bool gba = m.Regions.Count > 1;
        for (int i = 0; i < n; i++) { if (gba) m.Set32(c, m.U32(c) + 1); s = t.Update(i); }
        return s;
    }

    [Theory, InlineData(false), InlineData(true)]
    public void RougeFeu_instantane_complet(bool cfru)
    {
        var (m, t) = FireRed(cfru); var s = Run(m, t);
        Assert.Equal((TrackerSupport.Full, true, "Nico", 5000, 200, 7, 2, true), (s.Support, s.SaveLoaded, s.TrainerName, s.Money, s.PlayMinutes, s.BallCount, s.Badges, s.InOverworld));
        Assert.Equal(["Pikachu", "Salamèche"], s.Party.Select(p => p.SpeciesName)); Assert.Null(s.Battle);
        Assert.Equal(new MapPosition("kanto-gen3", 3, 0, 10, 8, Facing.Down, false, 88, "Bourg Palette"), s.Position);
    }
    /// <summary>Radical Red charge la sauvegarde et le personnage dès l'écran-titre, avant toute carte : sans ce contrôle, les amis le voyaient à Bourg-en-Vol.</summary>
    [Fact]
    public void Aucun_lieu_tant_qu_aucune_carte_n_est_chargee()
    {
        var (m, t) = FireRed(); var a = Gen3Tracker.FrLg.Known; m.Set(a.Header, new byte[0x1C]); var s = Run(m, t);
        Assert.True(s.SaveLoaded); Assert.False(s.InOverworld); Assert.Null(s.Position);
        m.Set(a.Header + 0x14, 88); Assert.Equal("Bourg Palette", Run(m, t).Position?.ZoneName);
    }
    [Fact]
    public void RougeFeu_projection_ancree_aux_pieds()
    {
        var (m, t) = FireRed(); var p = Run(m, t).Position!;
        Assert.True(t.TryProject(p, 16, 32, out var x, out var y)); Assert.Equal((112f, 56f), (x, y));
        Assert.True(t.TryProject(p with { X = 11.5f, Y = 7 }, 16, 32, out x, out y)); Assert.Equal((136f, 40f), (x, y));
        Assert.False(t.TryProject(p with { X = 60 }, 16, 32, out _, out _)); Assert.False(t.TryProject(p with { World = "sinnoh" }, 16, 32, out _, out _)); Assert.False(t.TryProject(p with { MapId = 9 }, 16, 32, out _, out _));
    }
    [Fact]
    public void RougeFeu_image_du_personnage()
    {
        var (m, t) = FireRed(); Run(m, t); var im = t.CaptureAvatar()!; Assert.Equal((16, 32), (im.Width, im.Height));
        Assert.Equal(unchecked((int)0xFFFF0000), im.Pixels[0]); Assert.Equal(unchecked((int)0xFF0000FF), im.Pixels[1]); Assert.Equal(0, im.Pixels[2]);
    }
    /// <summary>La marche avance d'un pixel par image ; parfois le moteur rend la main une image trop tard (pas de 2), puis revient (pas de 0).</summary>
    [Fact]
    public void RougeFeu_pas_de_tremblement_si_le_moteur_se_decale()
    {
        var (m, t) = FireRed(); var a = Gen3Tracker.FrLg.Known; var p = Run(m, t).Position!; uint c = m.U32(a.Main + 0x24); var shown = new List<float>();
        for (int f = 1; f <= 40; f++)
        {
            int px = f is >= 5 and < 12 ? f + 1 : f, tile = 10 + (px + 15) / 16, off = px % 16; // position réellement lue
            m.Set32(a.Main + 0x24, c + (uint)f); m.Set16(a.Objects + 0x10, tile + 7); m.Set16(a.Objects + 0x14, tile + (off == 0 ? 7 : 6)); m.Set32(a.Camera + 0x10, (uint)off); t.Update(f);
            Assert.True(t.TryProject(p, 16, 32, out var x, out _)); shown.Add(x);
        }
        for (int i = 1; i < shown.Count; i++) Assert.True(shown[i - 1] - shown[i] == 1 || i == 1, $"image {i} : {string.Join(" ", shown)}");
    }
    [Fact]
    public void RougeFeu_combat_du_debut_a_la_fin()
    {
        var (m, t) = FireRed(); var a = Gen3Tracker.FrLg.Known; Run(m, t); m.Set(a.Outcome, 1); // reste d'un combat précédent
        m.Set32(a.BattleType, 4); m.Set(a.Enemy, MonCodec.EncodeGen3(Synth.Mon3(999, 16, 10, 10))); m.Set(a.Main + 0x439, 2);
        var s = Run(m, t); Assert.Equal((BattleKind.Wild, BattleResult.None, "Roucool"), (s.Battle!.Kind, s.Battle.Result, s.Battle.Foes[0].SpeciesName)); Assert.False(s.InOverworld);
        Assert.False(t.TryFaint(222)); Assert.False(t.TryProject(s.Position ?? new("kanto-gen3", 3, 0, 10, 8, 0, false, 0, ""), 16, 32, out _, out _));
        m.Set(a.Outcome, 0); Run(m, t); m.Set(a.Outcome, 7); Assert.Equal(BattleResult.Caught, Run(m, t).Battle!.Result);
        m.Set(a.Main + 0x439, 0); Assert.Equal(BattleResult.Caught, Run(m, t).Battle!.Result); Assert.Null(Run(m, t, 200).Battle);
    }
    [Fact]
    public void RougeFeu_KO_force()
    {
        var (m, t) = FireRed(); Run(m, t); Assert.False(t.TryFaint(12345)); Assert.True(t.TryFaint(222)); Assert.Equal([15, 0], Run(m, t).Party.Select(p => p.Hp));
        Assert.False(t.TryFaint(111)); Assert.Equal(15, Run(m, t).Party[0].Hp); // jamais le dernier vivant
    }

    static (FakeMemory, IGameTracker, uint) Ds(string code)
    {
        var l = DsTracker.For(code)!; var m = FakeMemory.Ds(); const uint b = 0x02200000; uint tr = b + (uint)l.Trainer, pa = b + (uint)l.Party;
        for (int i = 0; i < 5; i++) m.Set16(tr + (uint)i * 2, i == 4 ? 0xFFFF : l.Gen == 4 ? 0x12B + "NICO"[i] - 'A' : "NICO"[i]);
        m.Set32(tr + 0x10, 4242); if (l.Gen == 4) m.Set32(b + (uint)l.Location, 343); m.Set32(b + (uint)l.Money, 777);
        m.Set32(pa, 6); m.Set32(pa + 4, 2); m.Set(pa + 8, MonCodec.EncodeDs(Synth.MonDs(l.Gen, 0x9111, 403, 21, 40))); m.Set(pa + 8 + (l.Gen == 4 ? 236u : 220u), MonCodec.EncodeDs(Synth.MonDs(l.Gen, 0x7222, 1, 11, 30)));
        return (m, GameTrackers.Create(m, Synth.Rom(GameSystem.NintendoDS, code)), pa);
    }
    [Theory, InlineData("CPUE"), InlineData("IREO")]
    public void Ds_la_vraie_sauvegarde_remplace_le_tampon_de_lecture(string code)
    {
        // Au démarrage à froid, le jeu lit la cartouche dans un tampon placé après l'original, qui n'est rempli que plus tard.
        var (m, t, party) = Ds(code); const uint start = 0x02200000, buffer = 0x02300000; var copy = m.Bytes(start, 0x8000)!; m.Set(start, new byte[0x8000]); m.Set(buffer, copy);
        Assert.Equal(2, Run(m, t, 200).Party.Count);
        m.Set(start, copy); Run(m, t, 200); m.Set32(party + 4, 1); // le tampon garde l'ancienne équipe
        Assert.Single(Run(m, t, 60).Party); // l'équipe suivie est bien celle du jeu, pas celle du tampon
    }
    [Theory, InlineData("CPUE", 4), InlineData("ADAF", 4), InlineData("IPKE", 4), InlineData("IRBO", 5), InlineData("IREO", 5)]
    public void Ds_equipe_retrouvee_par_signature_et_KO_force(string code, int gen)
    {
        var (m, t, party) = Ds(code); var s = Run(m, t, 200);
        Assert.Equal((true, "NICO", 777, gen), (s.SaveLoaded, s.TrainerName, s.Money, s.Generation)); Assert.Equal(["Lixy", "Bulbizarre"], s.Party.Select(p => p.SpeciesName)); Assert.Null(t.CaptureAvatar());
        // Le jeu est en train de déchiffrer : l'écriture attend que les données soient stables.
        m.Set(party + 8 + 4, 3); Assert.True(t.TryFaint(0x9111)); Run(m, t, 3); m.Set(party + 8 + 4, 0);
        Assert.Equal([0, 11], Run(m, t, 5).Party.Select(p => p.Hp)); Assert.False(t.TryFaint(0x7222));
    }

    /// <summary>La fiche de préparation de Noir est plus courte que celle de Noir 2 : des adresses de la sauvegarde y suivent les dresseurs, et le résultat est ailleurs.</summary>
    [Theory]
    [InlineData("IRBF", false, 1, BattleResult.Won), InlineData("IRBF", false, 3, BattleResult.Ran), InlineData("IRBF", false, 5, BattleResult.Caught), InlineData("IRBF", true, 1, BattleResult.Won), InlineData("IRBF", true, 2, BattleResult.Lost)]
    [InlineData("IREO", false, 1, BattleResult.Won), InlineData("IREO", false, 3, BattleResult.Ran), InlineData("IREO", true, 1, BattleResult.Won)]
    public void Ds_combat_de_la_generation_5(string code, bool trainer, int result, BattleResult expected)
    {
        var (m, t, party) = Ds(code); const uint mine = 0x02280000, foe = 0x02281000, card = 0x02282000, setup = 0x02283028, live = 0x02284028; bool second = code == "IREO"; Run(m, t, 200);
        m.Set(mine, m.Bytes(party, 0x534)!); m.Set32(foe, 6); m.Set32(foe + 4, 1); m.Set(foe + 8, MonCodec.EncodeDs(Synth.MonDs(5, 0xABCD, 506, 12, 12)));
        m.Set(card, m.Bytes(0x02200000 + (uint)DsTracker.For(code)!.Trainer, 0x28)!);
        m.Set32(setup - 4, mine); m.Set32(setup, foe); m.Set32(setup + 0xC, card); if (trainer) m.Set32(setup + 0x24, 0x02285000);
        for (uint i = 0; i < 7; i++) m.Set32(setup + (second ? 0x48u : 0x30u) + i * 4, 0x02286000 + i * 0x100);
        uint end = setup + (second ? 0x80u : 0x64u); m.Set32(end, 1); m.Set32(live - 4, mine); m.Set32(live, foe);
        var b = Run(m, t, 40).Battle; Assert.Equal((trainer ? BattleKind.Trainer : BattleKind.Wild, false, BattleResult.None), (b!.Kind, b.IsDouble, b.Result)); Assert.Equal(0xABCDu, Assert.Single(b.Foes).Key);
        m.Set32(end, (uint)result); m.Set32(live - 4, 0); m.Set32(live, 0); Assert.Equal(expected, Run(m, t, 3).Battle!.Result);
    }

    [Fact]
    public void Rouge_equipe_et_position()
    {
        var a = GbTracker.Red; var m = FakeMemory.Gb(); m.Set(a.Name, Synth.Gb("Red")); m.Set(a.Id, 0x12, 0x34); m.Set(a.Party, 2, 0x99, 0x54, 0xFF); m.Set(a.Nicks, [.. Synth.Gb("BULBI"), .. Synth.Gb("PIKA")]);
        foreach (var (i, sp) in new[] { (0u, (byte)0x99), (1u, (byte)0x54) }) { uint p = a.Party + 8 + i * 44; m.Set(p, sp, 0, 18); m.Set(p + 0x1B, (byte)(0xA0 + i), 0xAA); m.Set(p + 0x21, 7, 0, 22); }
        m.Set(a.Money, 0x00, 0x12, 0x34); m.Set(a.Bag, 1, 4, 5, 0xFF); m.Set(a.MapId, 12); m.Set(a.X, 5); m.Set(a.Y, 6);
        var t = GameTrackers.Create(m, Synth.Rom(GameSystem.GameBoy, "", "POKEMON RED")); var s = Run(m, t, 40);
        Assert.Equal(("Red", 1234, 5, 1), (s.TrainerName, s.Money, s.BallCount, s.Generation)); Assert.Equal([(1, 18), (25, 18)], s.Party.Select(p => ((int)p.NationalDex, p.Hp)));
        Assert.Equal(("Route 1", 5f, 6f), (s.Position!.ZoneName, s.Position.X, s.Position.Y)); Assert.True(t.TryFaint(s.Party[1].Key)); Assert.Equal(0, Run(m, t).Party[1].Hp);
    }

    [Theory]
    [InlineData(GameSystem.GameBoyAdvance, "BPRE", ""), InlineData(GameSystem.GameBoyAdvance, "BPEF", ""), InlineData(GameSystem.GameBoyAdvance, "AXVE", ""), InlineData(GameSystem.GameBoyAdvance, "ZZZZ", "")]
    [InlineData(GameSystem.NintendoDS, "CPUE", ""), InlineData(GameSystem.NintendoDS, "IREO", ""), InlineData(GameSystem.NintendoDS, "ZZZZ", "")]
    [InlineData(GameSystem.GameBoy, "", "POKEMON RED"), InlineData(GameSystem.GameBoyColor, "", "PM_CRYSTAL"), InlineData(GameSystem.GameBoy, "", "TETRIS"), InlineData(GameSystem.Unknown, "", "")]
    public void Memoire_vide_ou_aleatoire_sans_plantage(GameSystem sys, string code, string title)
    {
        foreach (int seed in new[] { 0, 1, 2 })
        {
            var m = sys == GameSystem.GameBoyAdvance ? FakeMemory.Gba() : sys == GameSystem.NintendoDS ? FakeMemory.Ds() : FakeMemory.Gb(); var r = new Random(seed);
            for (int i = 0; seed > 0 && i < m.Regions.Count; i++) r.NextBytes(m.Raw(i));
            var t = GameTrackers.Create(m, Synth.Rom(sys, code, title));
            for (int f = 0; f < 400; f++) { var s = t.Update(f); Assert.False(s.SaveLoaded && s.Party.Count == 0 && s.TrainerName == "" && s.Support == TrackerSupport.Full && seed == 0); }
            t.TryProject(new("kanto-gen3", 0, 0, 0, 0, 0, false, 0, ""), 16, 32, out _, out _); t.CaptureAvatar(); Assert.False(t.TryFaint(1));
        }
    }

    [RomFact]
    public void Roms_personnelles_reconnues()
    {
        foreach (var f in Directory.EnumerateFiles(RomFactAttribute.Folder!).Where(f => RomFile.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())))
        {
            var id = RomFile.Identify(f); var m = id.System == GameSystem.GameBoyAdvance ? FakeMemory.Gba() : id.System == GameSystem.NintendoDS ? FakeMemory.Ds() : FakeMemory.Gb();
            var t = GameTrackers.Create(m, id); for (int i = 0; i < 50; i++) Assert.False(t.Update(i).SaveLoaded);
            if (id.GameCode.StartsWith("BP") && id.System == GameSystem.GameBoyAdvance) { using var rom = new RomImage(f); var sp = new Gen3Species(rom, true); Assert.Equal("Pikachu", sp.Get(25).Name); Assert.Equal("Bulbizarre", sp.Get(1).Name); }
            if (DsTracker.For(id.GameCode) is { Gen: 5 }) { using var rom = new RomImage(f); Assert.True(RomImage.Narc(rom.NdsFile("a/0/1/2")!)[0].Count > 48 * 400); }
        }
    }
}
