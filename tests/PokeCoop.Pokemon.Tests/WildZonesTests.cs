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
    [Theory, InlineData("BPEE", false), InlineData("BPEE", true), InlineData("BPEF", false), InlineData("BPEF", true)]
    public void Emeraude_se_lit_dans_la_ROM_melangee_ou_non(string code, bool mixed)
    {
        var e = PokeCoop.Pokemon.Gba.EmeraldRom.ByCode(code)!; var r = Synth.EmeraldRom(code); int place = Enumerable.Range(1, 200).First(i => GameData.Location(3, i) == "Route 101"); int free = 0xF00000; int New(int n) { int at = free; free += n; return at; }
        void Ptr(int at, int to) => Synth.Put32(r, at, 0x08000000u + (uint)to);
        int maps = New(16); Ptr(e.Groups, maps); for (int i = 0; i < 3; i++) { int map = New(28); Ptr(maps + i * 4, map); r[map + 20] = (byte)(i == 2 ? place + 1 : place); }
        int row = 0; void Row(int map, int pointer, params (int Min, int Max, int Id)[] mons)
        {
            int at = e.Wild + 20 * row++, info = New(8), list = New(mons.Length * 4); r.AsSpan(at, 20).Clear(); r[at + 1] = (byte)map; r[at + 20] = 255; Ptr(at + pointer, info); r[info] = 20; Ptr(info + 4, list);
            for (int i = 0; i < mons.Length; i++) { r[list + i * 4] = (byte)mons[i].Min; r[list + i * 4 + 1] = (byte)mons[i].Max; Synth.Put16(r, list + i * 4 + 2, mons[i].Id); }
        }
        Row(0, 4, [(2, 3, 288), .. Enumerable.Repeat((4, 4, 25), 11)]); Row(1, 16, [(5, 10, 129), (5, 10, 129), .. Enumerable.Repeat((20, 25, 130), 8)]); Row(2, 4, [.. Enumerable.Repeat((9, 9, 1), 12)]); Row(0, 4, [.. Enumerable.Repeat((9, 9, 1), 12)]); // la même carte une seconde fois
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, r); if (code == "BPEE") { Assert.Equal(mixed ? null : false, WildZones.Read(path, code, "Route 101", mixed)?.Exact); return; } // l'anglaise n'a pas été essayée : journal ou tables, comme en 0.5.0
            var z = WildZones.Read(path, code, "Route 101", mixed)!; Assert.True(z.Exact); Assert.Equal(["Hautes herbes et grottes", "Canne", "Super Canne", "Méga Canne"], z.Groups.Select(g => g.Method));
            Assert.Equal([new(25, "Pikachu", 4, 4, 80), new(263, "Zigzaton", 2, 3, 20)], z.Groups[0].Mons); Assert.Equal([new(129, "Magicarpe", 5, 10, 100)], z.Groups[1].Mons); Assert.Equal([new(130, "Léviator", 20, 25, 100)], z.Groups[3].Mons);
        }
        finally { File.Delete(path); }
    }
    [RomFact] public void Les_rencontres_d_une_vraie_Emeraude_sont_celles_de_la_version_d_origine()
    {
        foreach (var f in Directory.GetFiles(RomFactAttribute.Folder!, "*.gba", SearchOption.AllDirectories))
        {
            if (PokeCoop.Core.Roms.RomFile.Identify(f) is not { Sha1: "f3ae088181bf583e55daf962a92bb46f4f1d07b7" or "ca666651374d89ca439007bed54d839eb7bd14d0" } rom) continue;
            foreach (var place in Enumerable.Range(1, 212).Select(i => GameData.Location(3, i)).Where(p => p.Length > 0).Distinct())
            {
                static string Text(WildZone? z) => z == null ? "" : string.Join(" ; ", z.Groups.Select(g => (Method: g.Method is "Apparition massive" or "Pêche, sur six cases tirées au sort" ? "Barpau" : g.Method, g.Mons)).OrderBy(g => g.Method, StringComparer.Ordinal).Select(g => g.Method + " " + string.Join(", ", g.Mons.OrderBy(m => m.Dex).Select(m => $"{m.Species} {m.MinLevel}-{m.MaxLevel}"))));
                Assert.Equal((place, Text(WildZones.Read("absent.rom", rom.GameCode, place, false))), (place, Text(WildZones.Read(f, rom.GameCode, place, true))));
            }
        }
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
