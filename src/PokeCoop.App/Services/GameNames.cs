using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Jeux;
namespace PokeCoop.App.Services;

/// <summary>Le nom d'un jeu, sa langue et sa nature (d'origine ou hack), d'après sa ROM et le nom de son fichier.</summary>
public static partial class GameNames
{
    static readonly Dictionary<string, string> ByCode = new()
    {
        ["BPR"] = "Pokémon Rouge Feu", ["BPG"] = "Pokémon Vert Feuille", ["BPE"] = "Pokémon Émeraude", ["AXV"] = "Pokémon Rubis", ["AXP"] = "Pokémon Saphir",
        ["ADA"] = "Pokémon Diamant", ["APA"] = "Pokémon Perle", ["CPU"] = "Pokémon Platine", ["IPK"] = "Pokémon Or HeartGold", ["IPG"] = "Pokémon Argent SoulSilver",
        ["IRB"] = "Pokémon Noir", ["IRA"] = "Pokémon Blanc", ["IRE"] = "Pokémon Noir 2", ["IRD"] = "Pokémon Blanc 2",
    };
    /// <summary>Game Boy : pas de code de jeu, seulement un titre dans l'en-tête.</summary>
    static readonly (string Header, string Name)[] ByHeader = [("POKEMON RED", "Pokémon Rouge"), ("POKEMON BLUE", "Pokémon Bleu"), ("POKEMON YELLOW", "Pokémon Jaune"), ("POKEMON YELAPSF", "Pokémon Jaune"), ("POKEMON_GLD", "Pokémon Or"), ("POKEMON_SLV", "Pokémon Argent"), ("PM_CRYSTAL", "Pokémon Cristal")];
    /// <summary>Mots qu'un fichier d'origine peut porter. Un seul autre mot, et c'est le nom d'un hack.</summary>
    static readonly HashSet<string> Plain = [.. "pokemon pokmon pocket monsters version versions rouge red feu fire vert verte leaf green feuille emeraude meraude emerald rubis ruby saphir sapphire diamant diamond perle pearl platine platinum or gold heartgold heart argent silver soulsilver soul noir noire black blanc blanche white bleu blue jaune yellow cristal crystal edition special pikachu the et and rev usa europe france french english eur fr en us ndsi enhanced nds gba gb gbc rom clean 1 2 0 v1 v0 11 10".Split(' ')];

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]")] private static partial Regex Notes();
    [GeneratedRegex(@"^\s*\d{3,5}\s*-\s*")] private static partial Regex Number();
    [GeneratedRegex(@"[\s_]+")] private static partial Regex Spaces();
    [GeneratedRegex(@"\s*[-–]\s*$")] private static partial Regex Tail();

    static string Fold(string s) => new([.. s.Normalize(NormalizationForm.FormD).Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).Select(char.ToLowerInvariant)]);
    /// <summary>Nom de fichier sans numéro de liste, ni « (USA) », ni « [!] ».</summary>
    internal static string Clean(string file) { var s = Tail().Replace(Spaces().Replace(Number().Replace(Notes().Replace(file, " "), ""), " ").Trim(), ""); return s.Length > 0 ? char.ToUpper(s[0]) + s[1..] : file.Trim(); }
    static bool Ordinary(string file) => Clean(file).Length < 3 || Fold(Clean(file)).Split([' ', '-', '.', ',', '&', '_', '\''], StringSplitOptions.RemoveEmptyEntries).All(Plain.Contains);
    static string? Official(GameSystem s, string code, string header) => code.Length == 4 && ByCode.TryGetValue(code[..3], out var n) ? n : s is GameSystem.GameBoy or GameSystem.GameBoyColor ? ByHeader.FirstOrDefault(h => header.StartsWith(h.Header, StringComparison.OrdinalIgnoreCase)).Name : null;
    /// <summary>Le jeu dont la cartouche porte l'en-tête, même pour un hack ; null : jeu inconnu.</summary>
    public static string? Official(GameEntry g) => Official(g.System, g.GameCode, g.Header);
    /// <summary>Une cartouche GBA de Pokémon fait 16 Mo. Plus grande, c'est un jeu modifié.</summary>
    static bool Enlarged(GameSystem s, string code, long size) => s == GameSystem.GameBoyAdvance && size > 0x1000000 && code.Length == 4 && ByCode.ContainsKey(code[..3]);

    /// <summary>Hacks qui ont leur nom et leur affiche. Beaucoup de hacks ont la même taille et le même code : seul le nom du fichier les distingue.</summary>
    static readonly string[] Hacks = ["Pokémon Radical Red", "Pokémon Emerald Imperium"];
    /// <summary>Un hack que PokeCoop connaît, reconnu au nom de son fichier : une autre version garde son nom et son affiche, sans les fonctions réglées pour la version connue.</summary>
    static string? KnownHack(GameSystem s, string code, long size, string file) => !Enlarged(s, code, size) ? null
        : Hacks.FirstOrDefault(n => Fold(Clean(file)).Contains(Fold(Short(n))));
    /// <summary>Nom du jeu que PokeCoop connaît sous cette ROM, même dans une version qu'il ne prend pas entièrement en charge ; ou null.</summary>
    public static string? Known(GameEntry g) => Support(g) ?? KnownHack(g.System, g.GameCode, g.Size, Path.GetFileNameWithoutExtension(g.Source != "" ? g.Source : g.RomPath));

    /// <summary>Nom donné à une ROM : celui que PokeCoop lui connaît, celui du jeu d'origine, ou celui du fichier pour un hack ou un jeu inconnu.</summary>
    public static string For(RomIdentity r, string? file = null)
    {
        if (GameSupports.For(r)?.Name is { } own) return own;
        file = file != null ? Path.GetFileNameWithoutExtension(file) : Path.GetFileNameWithoutExtension(r.Path); if (KnownHack(r.System, r.GameCode, r.Size, file) is { } hack) return hack; var name = Clean(file);
        return Official(r.System, r.GameCode, r.Title) is { } official && !Enlarged(r.System, r.GameCode, r.Size) && Ordinary(file) ? official : name.Length > 1 ? name : r.Title.Length > 0 ? r.Title : "Jeu sans nom";
    }
    /// <summary>Titre que les versions d'avant donnaient toutes seules : lui seul est corrigé, jamais un nom choisi par le joueur.</summary>
    internal static string Before(string path, string code, string header)
    {
        var old = code.Length == 4 ? code[..3] switch { "IPK" => "Pokémon HeartGold", "IPG" => "Pokémon SoulSilver", var c => ByCode.GetValueOrDefault(c) } : null; var file = Path.GetFileNameWithoutExtension(path).Trim();
        if (old != null && (file.Contains("pok", StringComparison.OrdinalIgnoreCase) && (file.Contains("version", StringComparison.OrdinalIgnoreCase) || file.Contains('(')) || file.Length < 3)) return old;
        return file.Length > 0 ? char.ToUpper(file[0]) + file[1..] : header;
    }
    /// <summary>Remplace un titre automatique d'avant par le bon. Vrai s'il a changé.</summary>
    internal static bool Correct(GameEntry g)
    {
        if (g.Randomized || g.Title != Before(g.RomPath, g.GameCode, g.Header)) return false;
        var name = For(g.Identity()); if (name == g.Title) return false; g.Title = name; return true;
    }

    /// <summary>Nom du fichier de <see cref="GameSupports"/> qui s'occupe de ce jeu, ou null.</summary>
    public static string? Support(GameEntry g) => GameSupports.For(g.Identity())?.Name;
    /// <summary>Un jeu refait par des fans : son nom n'est pas celui de la cartouche dont il part.</summary>
    public static bool IsHack(GameEntry g)
    {
        if (Official(g.System, g.GameCode, g.Header) is not { } official || g.Randomized) return false;
        return Enlarged(g.System, g.GameCode, g.Size) || Support(g) is { } own && own != official || Support(g) == null && !Ordinary(Path.GetFileNameWithoutExtension(g.Source != "" ? g.Source : g.RomPath));
    }
    /// <summary>« Émeraude » plutôt que « Pokémon Émeraude » quand la place manque et que tout le monde est un Pokémon.</summary>
    public static string Short(string title)
    {
        foreach (var p in new[] { "Pokémon ", "Pokemon " }) if (title.Length > p.Length + 1 && title.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { var s = title[p.Length..]; s = s.StartsWith("Version ", StringComparison.OrdinalIgnoreCase) && s.Length > 9 ? s[8..] : s; return char.ToUpper(s[0]) + s[1..]; }
        return title;
    }
    /// <summary>Langue de la cartouche, en deux lettres et en clair. Vide quand l'en-tête ne la donne pas.</summary>
    public static (string Tag, string Name) Language(GameEntry g) => g.GameCode.Length != 4 ? ("", "") : g.GameCode[3] switch { 'F' => ("FR", "français"), 'E' or 'O' => ("EN", "anglais"), 'P' => ("EU", "Europe"), 'D' => ("DE", "allemand"), 'S' => ("ES", "espagnol"), 'I' => ("IT", "italien"), 'J' => ("JP", "japonais"), 'K' => ("KO", "coréen"), _ => ("", "") };
    /// <summary>« GBA · anglais · hack ».</summary>
    public static string Kind(GameEntry g) => string.Join(" · ", new[] { g.SystemName, Language(g).Name, g.Randomized ? "mélangé" : IsHack(g) ? "hack" : "" }.Where(x => x != ""));
}
