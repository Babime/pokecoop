using PKHeX.Core;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon.Tests;

public class MatchupTests
{
    static int T(string name) => GameData.TypeIds([name])[0];
    static byte Raw(int t) => (byte)(t < 9 ? t : t + 1); // les jeux GBA et de génération 4 ont un type de plus au milieu

    [Theory, InlineData("Feu", 2, "Plante"), InlineData("Eau", 4, "Sol", "Roche"), InlineData("Plante", .25, "Plante", "Poison"), InlineData("Électrik", 0, "Eau", "Sol"), InlineData("Normal", 1, "Vol"),
        InlineData("Spectre", .5, "Acier"), InlineData("Ténèbres", .5, "Acier"), InlineData("Dragon", 2, "Dragon"), InlineData("Normal", 0, "Spectre", "Vol")]
    public void La_table_donne_le_multiplicateur(string attack, double want, params string[] foe) => Assert.Equal(want, TypeChart.Against(T(attack), GameData.TypeIds(foe)));

    static byte[] List()
    {
        var l = new List<byte>(TypeChart.ListStart.ToArray());
        for (int pass = 0; pass < 2; pass++) // Combat et Normal contre Spectre viennent à la fin, après un repère
        {
            if (pass == 1) l.AddRange([0xFE, 0xFE, 0]);
            for (int a = 0; a < 17; a++) for (int d = 0; d < 17; d++) if (TypeChart.Of(a, d) is not 1 and var x && (x == 0 && d == 7) == (pass == 1)) l.AddRange([Raw(a), Raw(d), (byte)(x * 10)]);
        }
        l.AddRange([0xFF, 0xFF, 0]); return [.. l];
    }
    [Theory]
    [InlineData("Fée", 2, "Dragon")] [InlineData("Fée", 4, "Combat", "Ténèbres")] [InlineData("Fée", .25, "Feu", "Acier")] [InlineData("Fée", 1, "Fée")]
    [InlineData("Dragon", 0, "Fée")] [InlineData("Poison", 2, "Fée")] [InlineData("Acier", 2, "Fée")] [InlineData("Insecte", .5, "Fée")] [InlineData("Combat", .5, "Fée")] [InlineData("Ténèbres", .5, "Fée")]
    [InlineData("Spectre", 1, "Acier")] [InlineData("Ténèbres", 1, "Acier")] [InlineData("Électrik", 4, "Eau", "Vol")] [InlineData("Eau", 1, "Fée")]
    public void La_table_avec_la_Fée(string attack, double want, params string[] foe) => Assert.Equal(want, TypeChart.Against(Modern(attack), foe.Select(Modern).ToArray(), true));
    static int Modern(string name) => Enumerable.Range(0, TypeChart.ModernCount).Single(i => GameData.Type(i) == name);
    [Fact] public void La_table_d_origine_ne_connait_pas_la_Fée() { Assert.Equal(1, TypeChart.Against(Modern("Dragon"), [Modern("Fée")])); Assert.Equal(.5, TypeChart.Against(Modern("Spectre"), [Modern("Acier")])); }

    [Fact] public void Une_seule_regle_changee_se_remarque()
    {
        var l = List(); Assert.True(TypeChart.IsList(l)); Assert.False(TypeChart.IsList(l.AsSpan(0, 100)));
        for (int i = 14; i < l.Length - 6; i += 3) { if (l[i - 2] == 0xFE) continue; var bad = l.ToArray(); bad[i] = 10; if (!l.AsSpan(i - 2, 3).SequenceEqual(l.AsSpan(0, 3))) { Assert.False(TypeChart.IsList(bad), $"règle {i / 3}"); break; } }
        Assert.Equal(289, TypeChart.Square.Length); Assert.Equal(new byte[] { 4, 4, 4, 4, 4, 2, 4, 0, 2 }, TypeChart.Square[..9]);
    }

    const int Evolutions = 0x9000;
    static void Evolve(byte[] rom, ushort s)
    {
        int at = Evolutions + s * 40;
        foreach (var e in EvolutionTree.GetEvolutionTree(EntityContext.Gen3).Forward.GetForward(SpeciesConverter.GetNational3(s), 0).ToArray())
        {
            int method = (int)e.Method; Synth.Put16(rom, at, method > 7 ? method - 1 : method); Synth.Put16(rom, at + 2, e.Argument); Synth.Put16(rom, at + 4, SpeciesConverter.GetInternal3(e.Species)); at += 8;
        }
    }
    /// <summary>ROM factice avec les vraies espèces et attaques ; change permet d'y modifier un type.</summary>
    static string GbaRom(string name, Action<byte[]>? change = null)
    {
        const int Moves = 0x2000, Info = 0x4000, Chart = 0x8000; var rom = new byte[0xD100]; Synth.Put32(rom, 0x120, 0x08000201); Synth.Put32(rom, 0x1CC, 0x08000000 + Moves); Synth.Put32(rom, 0x1BC, 0x08000000 + Info);
        for (ushort i = 1; i <= 354; i++) { rom[Moves + i * 12 + 1] = (byte)(i is 45 ? 0 : 40); rom[Moves + i * 12 + 2] = i == 174 ? (byte)9 : Raw(MoveInfo.GetType(i, EntityContext.Gen3)); }
        new byte[] { 0, 40, 0, 100, 35 }.CopyTo(rom, Moves + 12);
        for (ushort s = 1; s <= 411; s++) { if (s is > 251 and < 277) continue; var p = PersonalTable.E.GetFormEntry(SpeciesConverter.GetNational3(s), 0); new[] { (byte)p.HP, (byte)p.ATK, (byte)p.DEF, (byte)p.SPE, (byte)p.SPA, (byte)p.SPD, Raw(p.Type1), Raw(p.Type2) }.CopyTo(rom, Info + s * 28); Evolve(rom, s); }
        List().CopyTo(rom, Chart); change?.Invoke(rom); var path = Path.Combine(AppContext.BaseDirectory, name + ".gba.bin"); File.WriteAllBytes(path, rom); return path;
    }
    static BattleRules? Rules(string name, Action<byte[]>? change = null) { using var rom = new RomImage(GbaRom(name, change)); return BattleRules.Read(rom, 3, "BPR", false); }

    [Fact] public void Des_types_modifies_coupent_l_indicateur()
    {
        Assert.NotNull(Rules("origine"));
        Assert.Null(Rules("attaque", r => r[0x2000 + 33 * 12 + 2] = 10)); Assert.Null(Rules("espece", r => r[0x4000 + 25 * 28 + 6] = 10)); Assert.Null(Rules("table", r => r[0x8002] = 20)); Assert.Null(Rules("sans-table", r => r.AsSpan(0x8000).Clear()));
    }
    [Fact] public void Les_attaques_particulieres_ont_leur_propre_regle()
    {
        var r = Rules("attaques")!; double[]? Of(int move, params string[] foe) => r.Rate(move, null, [GameData.TypeIds(foe)])!.Against;
        Assert.Null(Of(45, "Normal"));                                      // statut
        Assert.Equal([2.0], Of(52, "Plante")); Assert.Equal([1.0], Of(82, "Dragon")); Assert.Equal([0.0], Of(49, "Spectre"));  // dégâts fixes
        Assert.Null(Of(311, "Eau")); Assert.Null(Of(248, "Combat")); Assert.Null(r.Rate(0, null, [])); Assert.Null(r.Rate(9999, null, []));
        Assert.Null(r.Rate(237, null, [[0]])!.Against); Assert.Equal("Ténèbres", r.Rate(237, new(31, 31, 31, 31, 31, 31), [[0]])!.Type); Assert.Equal("Combat", r.Rate(237, new(30, 30, 30, 30, 30, 30), [[0]])!.Type);
    }

    [Fact] public void La_fiche_adverse_se_limite_a_ce_que_le_jeu_n_a_pas_change()
    {
        MatchupFoe Of(BattleRules r, ushort dex, params string[] types) => r.Describe(new(GameData.Species(dex), GameData.TypeIds(types), [], null, dex));
        var r = Rules("fiche")!; var bulbi = Of(r, 1, "Plante", "Poison"); Assert.Equal([45, 49, 49, 65, 65, 45], bulbi.BaseStats!); Assert.Equal([new("Herbizarre", "niveau 16")], bulbi.Evolutions!);
        Assert.Equal(["Vol", "Feu", "Psy", "Glace"], bulbi.Taken.Where(t => t.Times == 2).Select(t => t.Type)); Assert.Equal(["Plante"], bulbi.Taken.Where(t => t.Times == .25).Select(t => t.Type)); Assert.DoesNotContain(bulbi.Taken, t => t.Times == 1);
        Assert.Contains(new("Sol", 2), Of(r, 109, "Poison").Taken); Assert.Empty(Of(r, 3, "Plante", "Poison").Evolutions!); // Lévitation ne se devine pas ; Florizarre n'évolue plus
        Assert.Equal(["Pierre Eau", "échange, avec Roche Royale"], Of(r, 61, "Eau").Evolutions!.Select(e => e.How));
        var changed = Rules("fiche-changee", x => { x[0x4000 + 28 + 1]++; Synth.Put16(x, Evolutions + 64 * 40, 4); Synth.Put16(x, Evolutions + 64 * 40 + 2, 37); })!;
        Assert.Null(Of(changed, 1, "Plante").BaseStats); Assert.NotNull(Of(changed, 1, "Plante").Evolutions); Assert.Null(Of(changed, 64, "Psy").Evolutions); Assert.NotNull(Of(changed, 64, "Psy").BaseStats);
        var lost = Rules("fiche-melangee", x => Synth.Put16(x, Evolutions + 40 + 4, 150))!; Assert.Null(Of(lost, 1, "Plante").Evolutions); Assert.Null(Of(lost, 4, "Feu").Evolutions); // table introuvable : on se tait partout
        Assert.Null(Of(r, 0, "Eau").BaseStats); Assert.Null(Of(r, 0, "Eau").Evolutions);
    }
    [Theory, InlineData("IREO", "Thunder Shock"), InlineData("IREF", "Éclair"), InlineData("IRED", "Donnerschock"), InlineData("", "Éclair")]
    public void Les_attaques_portent_le_nom_du_jeu(string code, string want) => Assert.Equal(want, GameData.Move(84, code));

    static int[] Menu(int color, params int[] buttons) => MenuAt(53, color, buttons);
    static int[] MenuAt(int left, int color, params int[] buttons)
    {
        var px = new int[256 * 384]; Array.Fill(px, 0x292929); string[] p = ["####", "#...#", "#...#", "#...#", "#...#", "####", "#", "#", "#", "#"];
        foreach (int b in buttons) foreach (int x0 in new[] { left, left + 6 }) for (int y = 0; y < 10; y++) for (int x = 0; x < p[y].Length; x++) if (p[y][x] == '#') px[(252 + 48 * (b / 2) + y) * 256 + x0 + 128 * (b % 2) + x] = color;
        return px;
    }
    [Fact] public void Le_menu_d_attaque_se_reconnait_a_ses_PP()
    {
        foreach (int color in new[] { 0xFFFFFF, 0xFF7100, 0xFF084A }) Assert.Equal(15, MoveMenu.Read(Menu(color, 0, 1, 2, 3), 256, 384)); // blanc, orange quand il en reste peu, rouge à zéro
        Assert.Equal(3, MoveMenu.Read(Menu(0xFFFFFF, 0, 1), 256, 384)); Assert.Equal(0, MoveMenu.Read(Menu(0xFFFFFF), 256, 384)); Assert.Equal(0, MoveMenu.Read(Enumerable.Repeat(0xFFFFFF, 256 * 384).ToArray(), 256, 384));
        Assert.Equal(0, MoveMenu.Read(Menu(0xFFFFFF, 0), 512, 768)); Assert.Equal(0, MoveMenu.Read([], 256, 384));
    }

    [Fact] public void Noir_ecrit_ses_PP_deux_pixels_plus_a_gauche()
    {
        var menu = new Jeux.Noir().Moves; foreach (int color in new[] { 0xFFFFFF, 0xFF7100, 0xFF084A }) Assert.Equal(15, menu.Read(MenuAt(51, color, 0, 1, 2, 3), 256, 384, 4));
        Assert.Equal(5, menu.Read(MenuAt(51, 0xFFFFFF, 0, 2), 256, 384, 2)); Assert.Equal(0, menu.Read(MenuAt(48, 0xFFFFFF, 0, 1, 2, 3), 256, 384, 4)); Assert.Equal(0, menu.Read([], 256, 384, 4));
        Assert.Equal(MoveMenu.Tag(false, 3), menu.Tag(3)); Assert.True(MoveMenu.Searched("IRAF")); Assert.False(MoveMenu.Searched("CPUE"));
    }

    static int[] GbaMenu(int color, int left = 168)
    {
        var px = new int[240 * 160]; Array.Fill(px, 0xFFFBFF); string[] p = ["###", "#..#", "#..#", "#..#", "#..#", "###", "#", "#", "#"];
        foreach (int x0 in new[] { left, left + 5 }) for (int y = 0; y < 9; y++) for (int x = 0; x < p[y].Length; x++) if (p[y][x] == '#') { px[(125 + y) * 240 + x0 + x + 1] = 0xDEDBDE; }
        foreach (int x0 in new[] { left, left + 5 }) for (int y = 0; y < 9; y++) for (int x = 0; x < p[y].Length; x++) if (p[y][x] == '#') px[(124 + y) * 240 + x0 + x] = color;
        return px;
    }
    [Fact] public void Le_menu_d_attaque_gba_se_reconnait_a_son_PP()
    {
        foreach (int color in new[] { 0x4A494A, 0xFF7100, 0xE60000 }) Assert.True(MoveMenu.ReadGba(GbaMenu(color), 240, 160));
        Assert.False(MoveMenu.ReadGba(GbaMenu(0x4A494A, 160), 240, 160)); Assert.False(MoveMenu.ReadGba(Enumerable.Repeat(0xFFFFFF, 240 * 160).ToArray(), 240, 160)); Assert.False(MoveMenu.ReadGba(new int[240 * 160], 240, 160));
        Assert.False(MoveMenu.ReadGba(GbaMenu(0x4A494A), 256, 384)); Assert.False(MoveMenu.ReadGba([], 240, 160));
    }

    static byte[] Sheet(ActiveSheet k, uint pid, int species, int hp, int max, string[] types, params int[] moves)
    {
        var b = new byte[k.Stride]; Synth.Put16(b, 0, species); for (int i = 0; i < moves.Length; i++) Synth.Put16(b, 0xC + i * 2, moves[i]);
        var t = GameData.TypeIds(types); b[k.Types] = Raw(t[0]); b[k.Types + 1] = Raw(t[^1]); Synth.Put16(b, k.Hp, hp); Synth.Put16(b, k.Max, max); Synth.Put32(b, k.Pid, pid); return b;
    }
    [Fact] public void Emeraude_suit_les_changements_et_ignore_une_fiche_perimee()
    {
        var a = Gen3Tracker.Emerald.Known; var m = FakeMemory.Gba(); const uint sb1 = 0x02010000, sb2 = 0x02018000; var k = ActiveSheet.Gen3;
        m.Set32(a.Sb1Ptr, sb1); m.Set32(a.Sb2Ptr, sb2); m.Set(sb2, Synth.Gba("Nico", 8)); m.Set32(sb2 + 0xA, 0x12345678); m.Set(sb1 + 0x234, 2);
        m.Set(a.PartyCount, 2); m.Set(a.Party, MonCodec.EncodeGen3(Synth.Mon3(111, 25, 15, 33))); m.Set(a.Party + 100, MonCodec.EncodeGen3(Synth.Mon3(222, 4, 9, 20)));
        m.Set32(a.BattleType, 4); m.Set(a.Enemy, MonCodec.EncodeGen3(Synth.Mon3(999, 16, 10, 10))); m.Set(a.Main + 0x439, 2);
        var t = GameTrackers.Create(m, Synth.Rom(GameSystem.GameBoyAdvance, "BPEF", path: GbaRom("emeraude")));
        TrackerSnapshot Run(int n) { TrackerSnapshot s = null!; for (int i = 0; i < n; i++) s = t.Update(i); return s; }
        m.Set(a.Active, Sheet(k, 111, 25, 15, 33, ["Électrik"], 84, 45)); m.Set(a.Active + 0x58, Sheet(k, 12345, 74, 9, 9, ["Roche", "Sol"])); // adversaire du combat d'avant
        Assert.Null(Run(12).Matchup); m.Set(a.Active + 0x58, Sheet(k, 999, 16, 10, 10, ["Normal", "Vol"]));
        Matchup? now = null; for (int i = 0; i < 200 && now == null; i++) { now = Run(6).Matchup; if (now == null) Thread.Sleep(10); } // les règles se lisent à part
        Assert.Equal(["Normal", "Vol"], now!.Foes[0].Types); Assert.Equal("Roucool", now.Foes[0].SpeciesName); var mine = Assert.Single(now.Mine); Assert.Equal("Pikachu", mine.SpeciesName); Assert.Equal([2.0], mine.Moves[0].Against!); Assert.Null(mine.Moves[1].Against); Assert.Equal(2, mine.Moves.Count);
        Assert.Same(now, Run(12).Matchup); // rien n'a changé : rien à redessiner
        m.Set(a.Active, Sheet(k, 222, 4, 9, 20, ["Feu"], 52)); Assert.Equal("Salamèche", Run(6).Matchup!.Mine[0].SpeciesName);
        m.Set16(a.Active + 0x58 + (uint)k.Hp, 0); Assert.NotNull(Run(6).Matchup); Assert.Null(Run(150).Matchup);  // K.O. : gardé un instant, puis effacé
        m.Set16(a.Active + 0x58 + (uint)k.Hp, 5); Assert.NotNull(Run(6).Matchup); m.Set(a.Main + 0x439, 0); Assert.Null(Run(1).Matchup);
    }

    static ReadOnlySpan<int> Words(FakeMemory m) => System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(m.Raw(0));
    [Fact] public void Generation_4_retrouve_le_terrain_par_sa_forme()
    {
        var m = FakeMemory.Ds(); var k = ActiveSheet.Gen4; const uint at = 0x02123400; PartyMon[] party = [Synth.Mon(7), Synth.Mon(8, 6)], foes = [Synth.Mon(70, 9)]; var d = new DsActive(m, 4);
        m.Set(at, Sheet(k, 7, 25, 12, 20, ["Électrik"], 84)); m.Set(at + 0xC0, Sheet(k, 70, 9, 20, 20, ["Eau"], 55)); d.Look(Words(m), 0x100000, 0x02000000, party, foes, []);
        Assert.True(d.Searching); Assert.Empty(d.Read(party, foes, [], 0).Mine);      // terrain trouvé, mais aucune table des types : on se tait
        m.Set(0x02300000, List()); d.Look(Words(m), 0x100000, 0x02000000, party, foes, []); Assert.False(d.Searching);
        var (mine, others) = d.Read(party, foes, [], 0); Assert.Equal("Pikachu", Assert.Single(mine).Name); Assert.Equal(84, mine[0].Moves[0]); Assert.Equal("Tortank", Assert.Single(others).Name);
        m.Set(at, new byte[0x300]); Assert.Empty(d.Read(party, foes, [], 0).Mine); Assert.True(d.Searching); // le combat est fini, la mémoire a servi à autre chose
    }
    [Fact] public void Generation_5_suit_l_ordre_du_combat()
    {
        var m = FakeMemory.Ds(); const uint ours = 0x02220000, theirs = 0x02221000, sheets = 0x02257000, order = 0x02258000; PartyMon[] party = [Synth.Mon(7), Synth.Mon(8, 6)], foes = [Synth.Mon(70, 9), Synth.Mon(71, 3)];
        void Team(uint a, PartyMon[] l) { m.Set32(a, 6); m.Set32(a + 4, (uint)l.Length); for (int i = 0; i < l.Length; i++) { var b = Synth.MonDs(5, l[i].Key, l[i].Species, 20, 20); Synth.Put16(b, 0x28, 84 + i); m.Set(a + 8 + (uint)i * 220, MonCodec.EncodeDs(b)); } }
        void Put(uint table, uint first, uint team, PartyMon[] l, int[] seq) { for (int i = 0; i < l.Length; i++) { uint s = first + (uint)i * 0x200; m.Set32(s, team + 8 + (uint)i * 220); m.Set16(s + 0xC, l[i].Species); m.Set16(s + 0xE, 20); m.Set16(s + 0x10, 20); m.Set(s + 0x18, 5); } for (int i = 0; i < seq.Length; i++) m.Set32(table + (uint)i * 4, first + (uint)seq[i] * 0x200); m.Set(table + 0x18, (byte)l.Length); }
        Team(ours, party); Team(theirs, foes); Put(order, sheets, ours, party, [1, 0]); Put(order + 0x1C, sheets + 0x800, theirs, foes, [0, 1]); m.Set(0x02100000, TypeChart.Square); var d = new DsActive(m, 5); uint[] teams = [ours, theirs];
        d.Look(Words(m), 0x100000, 0x02000000, party, foes, teams); Assert.False(d.Searching); var (mine, others) = d.Read(party, foes, teams, 1);
        Assert.Equal("Dracaufeu", Assert.Single(mine).Name); Assert.Equal(85, mine[0].Moves[0]); Assert.Equal("Tortank", Assert.Single(others).Name);
        Put(order, sheets, ours, party, [0, 1]); Assert.Equal("Pikachu", d.Read(party, foes, teams, 1).Mine[0].Name); Assert.Equal(["Tortank", "Florizarre"], d.Read(party, foes, teams, 2).Foes.Select(f => f.Name));
        // Illusion : l'adversaire a l'allure du dernier de son équipe, et rien ne trahit qui il est.
        var fox = Synth.MonDs(5, 70, 9, 20, 20); fox[0x15] = 149; m.Set(theirs + 8, MonCodec.EncodeDs(fox)); Assert.Equal("Florizarre", Assert.Single(d.Read(party, foes, teams, 1).Foes).Name);
        m.Set16(sheets + 0x800 + 0x10, 12); Assert.Empty(d.Read(party, foes, teams, 1).Foes); m.Set16(sheets + 0x800 + 0x10, 20); // blessé : l'illusion est peut-être levée
        m.Set16(sheets + 0xA00 + 0x10, 0); Assert.Equal("Tortank", Assert.Single(d.Read(party, foes, teams, 1).Foes).Name);         // seul debout : aucune illusion possible
        m.Set32(order, 0); Assert.Empty(d.Read(party, foes, teams, 1).Mine); Assert.True(d.Searching);
    }
}
