using PKHeX.Core;
namespace PokeCoop.Pokemon;

/// <summary>Espèces d'une ROM GBA. Les ROM modifiées ont leur propre numérotation : on lit alors leurs tables de noms et de types.</summary>
sealed class Gen3Species
{
    readonly RomImage _rom; readonly uint _names, _info; readonly bool _custom, _national;
    readonly Dictionary<ushort, (ushort, string, string[])> _cache = [];
    /// <summary>Les hacks issus de pokeemerald-expansion rangent d'autres données dans les bits hauts.</summary>
    public ushort IdMask { get; } = 0xFFFF; public ushort ItemMask { get; } = 0xFFFF;

    readonly Func<ushort, ushort>? _dex;
    public Gen3Species(RomImage rom, bool header, Func<ushort, ushort>? dex = null)
    {
        _rom = rom; _dex = dex;
        if (rom.At(0x200, 0x100) is { IsEmpty: false } h && h.IndexOf("RHHEXP"u8) >= 0) { _national = true; IdMask = 0x7FF; ItemMask = 0x3FF; }
        if (header && !_national)
        {
            // En-tête « GF » présent dans Rouge Feu, Vert Feuille et Émeraude : pointeurs vers les tables.
            uint n = rom.Gba32(0x08000144), i = rom.Gba32(0x080001BC);
            if (rom.IsGba(n, 11 * 412) && Gen3Text.IsName(rom.Gba(n + 11, 11))) _names = n;
            if (rom.IsGba(i, 28 * 412)) _info = i;
            _custom = _names != 0 && (rom.Length > 16 << 20 || !Vanilla());
        }
    }
    bool Vanilla() => new ushort[] { 1, 25, 150, 277, 411 }.All(s => GameData.DexFromName(Name(s)) is var d && (d == 0 || d == SpeciesConverter.GetNational3(s)));
    string Name(ushort s) => _rom.Gba(_names + s * 11u, 11) is { IsEmpty: false } b ? Gen3Text.Decode(b) : "";

    public bool Exists(ushort s) => s != 0 && (_custom ? s < 2048 && Get(s).Item2.Length > 0 : _national ? s < 1600 : s < 440 && (s is < 252 or > 276));

    public (ushort Dex, string Name, string[] Types) Get(ushort s)
    {
        if (_cache.TryGetValue(s, out var r)) return r;
        ushort dex = 0; string name = ""; string[]? types = null;
        if (_national) dex = s <= GameData.MaxSpecies ? s : (ushort)0;
        else if (!_custom) dex = s <= 411 ? SpeciesConverter.GetNational3(s) : (ushort)0;
        else
        {
            var n = Name(s); bool ok = n.Length > 1 && _rom.Gba(_names + s * 11u, 11).IndexOf((byte)0xFF) > 0;
            dex = ok ? _dex?.Invoke(s) ?? GameData.DexFromName(n) : (ushort)0; name = ok ? n : "";
            if (_info != 0 && _rom.Gba(_info + s * 28u, 8) is { IsEmpty: false } b)
            {
                int a = GameData.TypeFromGen3(b[6]), c = GameData.TypeFromGen3(b[7]);
                if (a >= 0 && c >= 0) types = a == c ? [GameData.Type(a)] : [GameData.Type(a), GameData.Type(c)];
            }
        }
        if (dex != 0) { name = GameData.Species(dex); types ??= dex <= 386 ? GameData.Types(3, dex) : dex <= 649 ? GameData.Types(5, dex, 0, true) : []; }
        else if (name.Length == 0 && !_custom) name = $"N° {s}";
        return _cache[s] = (dex, name, types ?? []);
    }
}
