namespace PokeCoop.Pokemon.Tests;

public class WildZonesTests
{
    static byte[] Narc(params byte[][] files)
    {
        int size = files.Sum(f => f.Length); var b = new byte[16 + 12 + files.Length * 8 + 16 + 8 + size]; "NARC"u8.CopyTo(b); Synth.Put32(b, 8, (uint)b.Length); Synth.Put16(b, 12, 16); Synth.Put16(b, 14, 3); int o = 16;
        "BTAF"u8.CopyTo(b.AsSpan(o)); Synth.Put32(b, o + 4, (uint)(12 + files.Length * 8)); Synth.Put32(b, o + 8, (uint)files.Length); int at = 0;
        for (int i = 0; i < files.Length; i++) { Synth.Put32(b, o + 12 + i * 8, (uint)at); at += files[i].Length; Synth.Put32(b, o + 16 + i * 8, (uint)at); }
        o += 12 + files.Length * 8; "BTNF"u8.CopyTo(b.AsSpan(o)); Synth.Put32(b, o + 4, 16); o += 16; "GMIF"u8.CopyTo(b.AsSpan(o)); Synth.Put32(b, o + 4, (uint)(8 + size)); o += 8; foreach (var f in files) { f.CopyTo(b, o); o += f.Length; } return b;
    }
    /// <summary>Un lieu : la même espèce dans toutes les cases d'une méthode, sauf la première.</summary>
    static byte[] Zone(int method, int first, int count, ushort common, ushort start, int seasons = 1, ushort winter = 0)
    {
        var b = new byte[232 * seasons];
        for (int s = 0; s < seasons; s++) { b[s * 232 + method] = 10; for (int i = 0; i < count; i++) { int at = s * 232 + 8 + (first + i) * 4; Synth.Put16(b, at, (i == 0 ? s == 3 && winter != 0 ? winter : start : common) | (i == 1 ? 1 << 11 : 0)); b[at + 2] = (byte)(5 + i); b[at + 3] = (byte)(5 + i); } }
        return b;
    }
    static WildZone? Read(string place, byte[] headers, params byte[][] files) => WildZones.Gen5(Narc(headers), Narc(files), GameData.Location(5, 0) == place ? 0 : Enumerable.Range(0, 200).First(i => GameData.Location(5, i) == place));
    static byte[] Headers(params (int Zone, int File)[] l) { var b = new byte[l.Length * 48]; for (int i = 0; i < l.Length; i++) { b[i * 48 + 26] = (byte)l[i].Zone; b[i * 48 + 20] = (byte)l[i].File; } return b; }

    [Fact] public void Generation_5_reunit_les_etages_et_les_saisons()
    {
        int route = Enumerable.Range(0, 200).First(i => GameData.Location(5, i) == "Route 20"), other = route + 1; var headers = Headers((route, 0), (other, 1), (route, 2), (route, 255));
        var z = Read("Route 20", headers, Zone(0, 0, 12, 504, 519), Zone(0, 0, 12, 1, 2), Zone(3, 36, 5, 550, 118, 4, 119))!; Assert.True(z.Exact); Assert.Equal(["Hautes herbes et grottes", "Surf"], z.Groups.Select(g => g.Method));
        var grass = z.Groups[0].Mons; Assert.Equal([new(504, "Ratentif", 6, 16, 80), new(519, "Poichigeon", 5, 5, 20)], grass); // la forme, dans les bits hauts, ne change pas l'espèce
        var surf = z.Groups[1].Mons; Assert.Equal(new(118, "Poissirène", 5, 5, 60, true, "printemps, été, automne"), surf.Single(m => m.Dex == 118)); Assert.Equal("hiver", surf.Single(m => m.Dex == 119).Seasons); Assert.Equal(new(550, "Bargantua", 6, 9, 40), surf.Single(m => m.Dex == 550));
        Assert.Null(Read(GameData.Location(5, other + 1), headers, Zone(0, 0, 12, 504, 519), Zone(0, 0, 12, 1, 2), Zone(0, 0, 12, 1, 2)));
    }
    [Theory, InlineData("BPEF", "Route 101", "Zigzaton"), InlineData("AXVF", "Route 101", "Zigzaton"), InlineData("AXPF", "Route 101", "Zigzaton"), InlineData("BPRF", "Route 1", "Roucool"), InlineData("BPGF", "Route 1", "Rattata"),
        InlineData("CPUF", "Route 201", "Étourmi"), InlineData("ADAF", "Route 201", "Étourmi"), InlineData("APAF", "Route 201", "Étourmi"), InlineData("IPKF", "Route 29", "Roucool"), InlineData("IPGF", "Route 29", "Fouinette")]
    public void Un_jeu_d_origine_se_lit_dans_les_tables(string code, string place, string want)
    {
        var z = WildZones.Read("absent.rom", code, place, false)!; Assert.False(z.Exact); Assert.Contains(z.Groups.Single(g => g.Method == "Hautes herbes et grottes").Mons, m => m.Species == want && m.MinLevel is > 0 and < 10); Assert.Null(WildZones.Read("absent.rom", code, "Lieu inventé", false));
    }
    [Fact] public void Un_jeu_melange_se_lit_dans_son_journal()
    {
        string[] log = ["( Static Pokemon {STPK} )", "Area #9 - Route 1 Grass/Cave (rate=20)", "Mew Lv5", "( Wild Pokemon {WDPK} )", "", "Area #1 - Route 1 Grass/Cave (rate=21)", "Mewtwo Lv3", "Pikachu Lvs2-4", "Mewtwo Lv5", "", "Area #2 - Route 10 Surfing (rate=2)", "Abra Lv9", "", "Area #3 - Route 1 Old Rod (rate=2)", "Farfetch'd Lvs5-10", "( Trainers {TRPK} )", "Area #1 - Route 1 Surfing (rate=1)", "Seel Lv5"];
        var z = WildZones.FromLog(log, 3, "Route 1")!; Assert.True(z.Exact); Assert.Equal(["Hautes herbes et grottes", "Canne"], z.Groups.Select(g => g.Method)); Assert.Equal([new(150, "Mewtwo", 3, 5), new(25, "Pikachu", 2, 4)], z.Groups[0].Mons); Assert.Equal("Canarticho", z.Groups[1].Mons[0].Species);
        Assert.Null(WildZones.FromLog(log, 3, "Route 2")); Assert.Null(WildZones.Read("absent.rom", "BPEF", "Route 101", true)); Assert.Null(WildZones.Read("absent.rom", "", "Route 1", false));
    }
}
