using PKHeX.Core;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>
/// Numéros de Noir 2 agrandi, lus dans la copie : après 649, le numéro d'une espèce dans le jeu n'est plus son numéro national. Tout ce qui lit une espèce passe par ici.
/// </summary>
sealed class Noir2Numeros
{
    const int OldEnd = 650, First = 710, End = 1086, OldIcon = 8, FirstIcon = 1510, FormFile = 28, FormCount = 32; const uint National = 0x02206306;
    readonly ushort[] _national = new ushort[End]; readonly byte[] _palette = new byte[End]; readonly ushort[] _id = new ushort[1026]; readonly List<ArraySegment<byte>> _stats; readonly bool[] _moves;
    /// <summary>Numéro du dernier objet.</summary>
    public int Items { get; }

    Noir2Numeros(RomImage rom)
    {
        List<ArraySegment<byte>> Files(string name) => rom.NdsFile(name) is { } f ? RomImage.Narc(f) : throw new InvalidDataException("Copie de Noir 2 illisible : " + name);
        _stats = Files(Noir2Etendu.Stats); _moves = [.. Files(Noir2Attaques.Records).Select(m => m.Count > 5 && m[5] > 0)]; Items = Files("a/0/2/4").Count - 1;
        var main = rom.At(rom.U32(0x20), (int)rom.U32(0x2C)).ToArray(); int table = Noir2Etendu.Added(main, National);
        for (int id = 1; id < End; id++)
        {
            int word = id < First ? 0 : Noir2Etendu.U16(main, table + (id - First) * 2), dex = id < OldEnd ? id : word & 0x3FFF; if (dex is 0 or > 1025) continue;
            _national[id] = (ushort)dex; _palette[id] = (byte)(word >> 14); _id[dex] = (ushort)id;
        }
    }

    static readonly Dictionary<(string, DateTime), Noir2Numeros?> Read = [];
    /// <summary>Null si cette ROM n'est pas la copie agrandie.</summary>
    public static Noir2Numeros? Of(string path)
    {
        if (!Noir2Copie.Is(path)) return null; var key = (Path.GetFullPath(path), File.GetLastWriteTimeUtc(path));
        lock (Read) { if (Read.TryGetValue(key, out var known)) return known; using var rom = new RomImage(path); return Read[key] = new(rom); }
    }

    /// <summary>Numéro national ; 0 pour une fiche qui n'est pas un Pokémon.</summary>
    public ushort Dex(int id) => id > 0 && id < End ? _national[id] : (ushort)0;
    public ushort Id(int dex) => dex > 0 && dex < _id.Length ? _id[dex] : (ushort)0;
    public int Forms(int id) => Dex(id) == 0 ? 0 : Math.Max(1, (int)_stats[id][FormCount]);
    public bool Exists(int id, int form) => form < Forms(id);
    public bool Move(int move) => move == 0 || move > 0 && move < _moves.Length && _moves[move];
    /// <summary>Fiche d'une forme : PV, Attaque, Défense, Vitesse, Attaque Spéciale, Défense Spéciale, puis les deux types.</summary>
    public ArraySegment<byte> Sheet(int id, int form) => _stats[form > 0 && form < Forms(id) && Noir2Etendu.U16(_stats[id], FormFile) is > 0 and var at ? at + form - 1 : id];
    public string[] Types(int id, int form) { if (Dex(id) == 0) return []; var s = Sheet(id, form); return s[6] == s[7] ? [GameData.Type(s[6])] : [GameData.Type(s[6]), GameData.Type(s[7])]; }
    /// <summary>Fichier de l'icône, et sa palette si l'espèce est ajoutée.</summary>
    public (int File, int? Palette) Icon(int dex) => Id(dex) is var id && id < OldEnd ? (OldIcon + 2 * id, null) : (FirstIcon + 2 * (id - First), _palette[id]);

    /// <summary>La fiche officielle la plus récente ; null si PKHeX ne l'a pas.</summary>
    internal static PersonalInfo? Official(int dex, int form)
    {
        foreach (IPersonalTable t in new IPersonalTable[] { PersonalTable.SV, PersonalTable.SWSH, PersonalTable.LA, PersonalTable.USUM }) if (dex <= t.MaxSpeciesID && t.IsPresentInGame((ushort)dex, (byte)form)) return t.GetFormEntry((ushort)dex, (byte)form);
        return null;
    }
}
