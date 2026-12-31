using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace PokeCoop.App.Controls;

/// <summary>Icônes originales de 13 × 13 pixels, dessinées en texte.</summary>
public static class Icons
{
    static readonly Dictionary<char, int> Pal = new()
    {
        ['K'] = 0x0B1226, ['W'] = 0xFFFFFF, ['w'] = 0xC3CEE4, ['R'] = 0xE8364A, ['r'] = 0xA3202F, ['B'] = 0x3F8FF0, ['b'] = 0x2A5FB4, ['G'] = 0x4FC26A, ['g'] = 0x2E8447, ['Y'] = 0xFFD84A, ['y'] = 0xD79A21,
        ['O'] = 0xF08A3C, ['o'] = 0xB55A1E, ['P'] = 0xB07CF0, ['p'] = 0x7449B8, ['S'] = 0x9AA6BF, ['s'] = 0x5F6B87,
    };
    static readonly Dictionary<string, string> Art = new()
    {
        ["jouer"] = "...........|.KKK.......|.KGGKK.....|.KGGGGKK...|.KGGGGGGKK.|.KGGGGGGGGK|.KgggggggK.|.KgggggKK..|.KgggKK....|.KgKK......|.KK........",
        ["jeux"] = ".KKKKKKKKK.|KSSSSSSSSSK|KSwwwwwwwSK|KSwBBBBBwSK|KSwBYYBBwSK|KSwBYYGGwSK|KSwGGGGGwSK|KSwwwwwwwSK|KSSsssssSSK|KSSKKKKKSSK|.KKsssssKK.|..KKKKKKK..",
        ["coop"] = "..KK...KK..|.KRRK.KBBK.|.KRRK.KBBK.|..KK...KK..|.KRRKKKBBK.|KRRRRKBBBBK|KRRRRKBBBBK|KrrrrKbbbbK|KKKKKKKKKKK",
        ["des"] = "..KKKKKKKKK|.KWWWWWWWKK|KKKKKKKKKwK|KWWWWWWWKwK|KWRRWWWWKwK|KWRRWWWWKwK|KWWWRRWWKwK|KWWWRRWWKwK|KWWWWWRRKK.|KWWWWWRRK..|KKKKKKKKK..",
        ["boite"] = ".KKKKKKKKK.|KOOOOOOOOOK|KOOOOOOOOOK|KKKKKKKKKKK|KyYYKKKYYyK|KyYYKWKYYyK|KyYYKKKYYyK|KyYYYYYYYyK|KyyyyyyyyyK|KKKKKKKKKKK",
        ["reglages"] = "....KKK....|.KKKSSSKKK.|.KSSSSSSSK.|.KSSKKKSSK.|KKSKK.KKSKK|KSSK...KSSK|KKSKK.KKSKK|.KSSKKKSSK.|.KSSSSSSSK.|.KKKSSSKKK.|....KKK....",
        ["quitter"] = "KKKKKKK....|KoOOOOK....|KoOOOOK.KK.|KoOOOOK.KWK|KoOOYOKKKWWK|KoOOOOKWWWWWK|KoOOOOKKKWWK|KoOOOOK.KWK|KoOOOOK.KK.|KoOOOOK....|KKKKKKK....",
        ["retour"] = "...KK......|..KWK......|.KWWKKKKK..|KWWWWWWWWK.|.KWWKKKKWWK|..KWK...KWK|...KK...KWK|....KKKKWWK|....KWWWWK.|....KKKKK..",
        ["coeur"] = "..KKK.KKK..|.KRRRKRRRK.|KRWWRRRRRRK|KRWRRRRRRRK|KRRRRRRRRRK|.KRRRRRRRK.|..KRRRRRK..|...KRRRK...|....KRK....|.....K.....",
        ["cable"] = "KKKK...KKKK|KSSK...KSSK|KSSKKKKKSSK|KSSSwwwSSSK|KSSKKKKKSSK|KSSK...KSSK|KKKK...KKKK|.KBK...KBK.|.KBK...KBK.|.KBBKKKBBK.|..KBBBBBK..|...KKKKK...",
        ["oeil"] = "...KKKKK...|.KKWWWWWKK.|KWWWBBBWWWK|KWWBBKBBWWK|KWWBKKKBWWK|KWWBBKBBWWK|KWWWBBBWWWK|.KKWWWWWKK.|...KKKKK...",
        ["bulle"] = ".KKKKKKKKK.|KWWWWWWWWWK|KWKKWKKWKWK|KWWWWWWWWWK|KWKKKWKKKWK|KWWWWWWWWWK|.KKKWWKKKK.|...KWK.....|...KK......",
        ["defi"] = "KKKKKKKKKKK|KYYYYKYYYYK|KYYYKOKYYYK|KYYYKOKYYYK|KYYYKOKYYYK|KYYYYKYYYYK|KyyyKOKyyyK|.KyyyKyyyK.|..KyyyyyK..|...KyyyK...|....KKK....",
        ["etoile"] = ".....K.....|....KYK....|....KYK....|KKKKYYYKKKK|KYYYYYYYYYK|.KYYYYYYYK.|..KYYYYYK..|..KYYKYYK..|.KYYK.KYYK.|.KKK...KKK.",
        ["plus"] = "....KKK....|....KGK....|....KGK....|KKKKKGKKKKK|KGGGGGGGGGK|KKKKKGKKKKK|....KGK....|....KGK....|....KKK....",
        ["note"] = "KKKKKKKKK..|KWWWWWWWK..|KWssssWWK..|KWWWWWWWKK.|KWsssssKYYK|KWWWWWKYYK.|KWsssKYYKK.|KWWWWKYKWK.|KWWWWKKWWK.|KKKKKKKKKK.",
        ["globe"] = "...KKKKK...|.KKBGGBBKK.|.KBGGGBBBK.|KBGGGGBBGBK|KBBGGBBGGGK|KBBBGBBGGGK|KBBBBBBBGBK|.KBGGBBBBK.|.KKBGGBBKK.|...KKKKK...",
        ["maison"] = ".....K.....|....KRK....|...KRRRK...|..KRRRRRK..|.KRRRRRRRK.|KKKKKKKKKKK|.KWWWWWWWK.|.KWKKWKKWK.|.KWKKWKKWK.|.KWWWWKKWK.|.KKKKKKKKK.",
        ["crane"] = "..KKKKKKK..|.KWWWWWWWK.|KWWWWWWWWWK|KWKKWWWKKWK|KWKKWWWKKWK|KWWWWKWWWWK|.KWWWWWWWK.|..KWKWKWK..|..KWKWKWK..|...KKKKK...",
        ["cadenas"] = "...KKKKK...|..KSSSSSK..|..KSKKKSK..|..KSK.KSK..|.KKKKKKKKK.|.KYYYYYYYK.|.KYYKKKYYK.|.KYYYKYYYK.|.KyyyyyyyK.|.KKKKKKKKK.",
        ["manette"] = "..KKKKKKK..|.KSSSSSSSK.|KSKSSSSSRSK|KKKKSSSRSRK|KSKSSSSSRSK|KSSSSSSSSSK|KSSKKKKKSSK|KsK.....KsK|.K.......K.",
        ["ecran"] = "KKKKKKKKKKK|KBBBBBBBBBK|KBWWBBBBBBK|KBWBBBBBBBK|KBBBBBBBBBK|KbbbbbbbbbK|KKKKKKKKKKK|....KSK....|..KKKSKKK..|..KSSSSSK..|..KKKKKKK..",
        ["son"] = "....KK...K.|...KWK....K|KKKWWK.K..K|KWWWWK..K.K|KWWWWK..K.K|KWWWWK..K.K|KKKWWK.K..K|...KWK....K|....KK...K.",
        ["duo"] = "KKK.....KKK|KWWK...KWWK|KWwWK.KWwWK|.KWwWKWwWK.|..KWwWwWK..|...KWwWK...|KK.KwWwK.KK|KYKwWKWwKYK|.KYYK.KYYK.|KRKYYKYYKRK|KRRKK.KKRRK|.KK.....KK.",
        ["oui"] = ".........KK|........KGK|.......KGGK|KK....KGGK.|KGK..KGGK..|KGGKKGGK...|.KGGGGK....|..KGGK.....|...KK......",
        ["non"] = "KK......KK|KsK....KsK|KssK..KssK|.KssKKssK.|..KssssK..|..KssssK..|.KssKKssK.|KssK..KssK|KsK....KsK|KK......KK",
        ["loupe"] = "..KKKK.....|.KwwwwK....|KwBBBBwK...|KwBWBBwK...|KwBBBBwK...|KwBBBBwK...|.KwwwwKK...|..KKKKyYK..|......KYYK.|.......KYYK|........KK.",
        ["seul"] = "...KKKKK...|..KRRRRRK..|..KRRRRRK..|..KKKKKKK..|...KWWWK...|...KWWWK...|..KKKKKKK..|.KBBBBBBBK.|KBBBBBBBBBK|KbbbbbbbbbK|KKKKKKKKKKK",
        ["dossier"] = ".KKKK......|KYYYYK.....|KYYYYYKKKKK|KYYYYYYYYYK|KyyyyyyyyyK|KYYYYYYYYYK|KYYYYYYYYYK|KYYYYYYYYYK|KKKKKKKKKKK",
    };
    static readonly Dictionary<string, BitmapSource> Cache = [];
    public static BitmapSource Get(string name)
    {
        if (Cache.TryGetValue(name, out var b)) return b;
        var rows = Art[name].Split('|'); int s = 13, ox = (s - rows.Max(r => r.Length)) / 2, oy = (s - rows.Length) / 2; var px = new int[s * s];
        for (int y = 0; y < rows.Length; y++) for (int x = 0; x < rows[y].Length; x++) if (rows[y][x] != '.') px[(y + oy) * s + x + ox] = unchecked((int)0xFF000000) | Pal[rows[y][x]];
        b = BitmapSource.Create(s, s, 96, 96, PixelFormats.Bgra32, null, px, s * 4); b.Freeze(); return Cache[name] = b;
    }
}
