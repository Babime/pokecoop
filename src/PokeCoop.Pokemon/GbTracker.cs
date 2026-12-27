using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using PKHeX.Core;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon;

/// <summary>
/// Générations 1 et 2. Adresses des versions américaines (tables publiques de pret) ; les versions européennes décalent
/// toute la zone D000 du même nombre d'octets, retrouvé grâce à la forme de l'équipe.
/// </summary>
sealed class GbTracker : IGameTracker
{
    internal sealed record Map(int Gen, bool Alt, uint Party, uint Nicks, uint Name, uint Id, uint MapGroup, uint MapId, uint Y, uint X, uint Money, uint Badges, uint Hours, uint Minutes, uint Bag,
        uint Battle, uint Result, uint FoeCount, uint FoeNicks, uint Foe, uint BattleType, int GroupTable);
    internal static readonly Map Red = new(1, false, 0xD163, 0xD2B5, 0xD158, 0xD359, 0, 0xD35E, 0xD361, 0xD362, 0xD347, 0xD356, 0xDA41, 0xDA43, 0xD31D, 0xD057, 0xCF0B, 0xD89C, 0xD9EE, 0xCFE5, 0xD05A, 0);
    internal static readonly Map Yellow = new(1, true, 0xD162, 0xD2B4, 0xD157, 0xD358, 0, 0xD35D, 0xD360, 0xD361, 0xD346, 0xD355, 0xDA40, 0xDA42, 0xD31C, 0xD056, 0xCF0B, 0xD89B, 0xD9ED, 0xCFE4, 0xD059, 0);
    internal static readonly Map Gold = new(2, false, 0xDA22, 0xDB8C, 0xD1A3, 0xD1A1, 0xDA00, 0xDA01, 0xDA02, 0xDA03, 0xD573, 0xD57C, 0xD1EB, 0xD1ED, 0xD5FC, 0xD116, 0xCFE9, 0xDD55, 0xDEBF, 0xD0EF, 0xD119, 0x25 * 0x4000 + 0xED);
    internal static readonly Map Crystal = new(2, true, 0xDCD7, 0xDE41, 0xD47D, 0xD47B, 0xDCB5, 0xDCB6, 0xDCB7, 0xDCB8, 0xD84E, 0xD857, 0xD4C4, 0xD4C6, 0xD8D7, 0xD22D, 0xD0EE, 0xD280, 0xD3EA, 0xD206, 0xD230, 0x25 * 0x4000);

    readonly IGameMemory _m; readonly RomImage _rom; readonly Map _a; readonly string _name, _world; readonly int _mon;
    int _shift; bool _found; long _n; MapPosition? _pos; bool _overworld; BattleState? _battle; bool _in; int _hold, _stepMax;
    List<PartyMon> _party = [];

    public static GbTracker? TryCreate(IGameMemory m, RomIdentity r)
    {
        var t = r.Title.ToUpperInvariant();
        return t.Contains("YELLOW") || t.Contains("YELAPSF") ? new(m, Yellow, "Pokémon Jaune", r.Path) : t.StartsWith("POKEMON RED") || t.StartsWith("POKEMON BLUE") ? new(m, Red, t.Contains("RED") ? "Pokémon Rouge" : "Pokémon Bleu", r.Path)
            : t.StartsWith("POKEMON_GLD") ? new(m, Gold, "Pokémon Or", r.Path) : t.StartsWith("POKEMON_SLV") ? new(m, Gold, "Pokémon Argent", r.Path) : t.StartsWith("PM_CRYSTAL") ? new(m, Crystal, "Pokémon Cristal", r.Path) : null;
    }
    internal GbTracker(IGameMemory m, Map a, string name, string romPath) { _m = m; _a = a; _name = name; _rom = new(romPath); _world = a.Gen == 1 ? "kanto-gen1" : "johto-gen2"; _mon = a.Gen == 1 ? 44 : 48; _ = GameData.Species(1); }

    uint A(uint us) => us >= 0xD000 ? us + (uint)_shift : us;
    byte B(uint us) => _m.U8(A(us));
    static int Be(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16BigEndian(b[o..]);

    public TrackerSnapshot Update(long frame)
    {
        _n++; if (!_found) Find();
        var l = _found ? Read(_a.Party, _a.Nicks) : null;
        bool named = _found && Text(_m.Bytes(A(_a.Name), 11)) is { Length: > 0 };
        if (l == null || !named) { if (_found && _n % 300 == 0) _found = false; _overworld = false; if (!named || l == null) { _pos = null; _battle = null; _in = false; return GameTrackers.Empty(_name, _a.Gen, TrackerSupport.Full); } }
        _party = l!; ReadBattle(); ReadPosition();
        int balls = 0, n = B(_a.Bag); for (uint i = 0; i < Math.Min(n, 20); i++) { int id = B(_a.Bag + 1 + i * 2); if (id == 0xFF) break; if (_a.Gen == 1 ? id <= 4 : id is 1 or 2 or 4 or 5 or 157 or 159 or 160 or 161 or 164 or 165 or 166) balls += Math.Min((int)B(_a.Bag + 2 + i * 2), 99); }
        var mo = _m.Bytes(A(_a.Money), 3)!; int money = _a.Gen == 1 ? Bcd(mo[0]) * 10000 + Bcd(mo[1]) * 100 + Bcd(mo[2]) : mo[0] << 16 | mo[1] << 8 | mo[2];
        int hours = _a.Gen == 1 ? B(_a.Hours) : Be(_m.Bytes(A(_a.Hours), 2)!, 0), badges = _a.Gen == 1 ? BitOperations.PopCount(B(_a.Badges)) : BitOperations.PopCount(_m.U16(A(_a.Badges)));
        return new(_name, _a.Gen, TrackerSupport.Full, true, Text(_m.Bytes(A(_a.Name), 11)), (uint)Be(_m.Bytes(A(_a.Id), 2)!, 0), badges, money, hours * 60 + B(_a.Minutes), balls, _overworld, _pos, _party, _battle)
        {
            FieldOverlayClear = _overworld
        };
    }
    static int Bcd(byte b) => (b >> 4) * 10 + (b & 15);

    void Find()
    {
        if (_n % 30 != 0) return;
        foreach (int s in (ReadOnlySpan<int>)[0, 5, 1, -1, 2, 3, 4, 6, 7, 8, 9, 10])
        {
            _shift = s; if (Read(_a.Party, _a.Nicks) is not { } l) continue;
            if (l.Count == 0 && (s != 0 || Text(_m.Bytes(A(_a.Name), 11)).Length == 0 || B(_a.Party + 1) != 0xFF)) continue;
            _found = true; return;
        }
        _shift = 0;
    }

    /// <summary>Équipe : nombre, liste d'espèces terminée par FF, puis les structures. Tout doit concorder.</summary>
    List<PartyMon>? Read(uint party, uint nicks)
    {
        var h = _m.Bytes(A(party), 8 + 6 * _mon); var ni = _m.Bytes(A(nicks), 66); if (h == null || ni == null || h[0] > 6 || h[1 + h[0]] != 0xFF) return null;
        var l = new List<PartyMon>(h[0]);
        for (int i = 0; i < h[0]; i++)
        {
            bool egg = _a.Gen == 2 && h[1 + i] == 0xFD; var m = h.AsSpan(8 + i * _mon, _mon); if (!egg && h[1 + i] != m[0]) return null;
            if (Mon(m, Text(ni[(i * 11)..(i * 11 + 11)]), egg) is not { } p) return null; l.Add(p);
        }
        return l;
    }
    PartyMon? Mon(ReadOnlySpan<byte> m, string nick, bool egg)
    {
        int lv, hp, max, dv, ot, st; ushort dex, item = 0;
        if (_a.Gen == 1) { dex = SpeciesConverter.GetNational1(m[0]); hp = Be(m, 1); st = m[4]; ot = Be(m, 0xC); dv = Be(m, 0x1B); lv = m[0x21]; max = Be(m, 0x22); }
        else { dex = m[0]; item = m[1]; ot = Be(m, 6); dv = Be(m, 0x15); lv = m[0x1F]; st = m[0x20]; hp = Be(m, 0x22); max = Be(m, 0x24); }
        if (dex is 0 or > 251 || lv is 0 or > 100 || max is 0 or > 999 || hp > max) return null;
        // Pas de valeur de personnalité avant la génération 3 : dresseur d'origine + gènes, stables à l'évolution.
        int atk = dv >> 12, def = dv >> 8 & 15, spe = dv >> 4 & 15, spc = dv & 15; byte r = GameData.GenderRatio(_a.Gen, dex); uint key = (uint)ot << 16 | (uint)dv; if (key == 0) key = 1;
        bool shiny = _a.Gen == 2 && def == 10 && spe == 10 && spc == 10 && (atk & 2) != 0, none = _a.Gen == 1 || r == 255, female = !none && (r == 254 || r != 0 && atk * 17 < r);
        return new(key, m[0], dex, GameData.Species(dex), egg ? "Œuf" : nick, lv, hp, max, GameData.Status((uint)st), item, shiny, egg, female, none, _a.Gen == 2 ? m[0x1E] & 0x7F : 0, GameData.Types(_a.Gen, dex, 0, _a.Alt)) { IVs = ReadDvs(dv) };
    }

    PartyMon? ActiveFoe()
    {
        var b = _m.Bytes(A(_a.Foe), 0x24); if (b == null) return null; int lv, hp, max, dv, st; ushort dex;
        // La structure de combat de Rouge/Jaune enjambe D000 : elle ne suit pas le décalage européen au-dessous.
        if (_a.Gen == 1) { dex = SpeciesConverter.GetNational1(b[0]); hp = Be(b, 1); st = b[4]; dv = Be(b, 0xC); lv = b[0xE]; max = Be(b, 0xF); }
        else { dex = b[0]; dv = Be(b, 6); lv = b[0xD]; st = b[0xE]; hp = Be(b, 0x10); max = Be(b, 0x12); }
        if (dex is 0 or > 251 || lv is 0 or > 100 || max is 0 or > 999 || hp > max) return null;
        int atk = dv >> 12; bool shiny = _a.Gen == 2 && (dv & 0xFFF) == 0xAAA && (atk & 2) != 0; byte r = GameData.GenderRatio(_a.Gen, dex); bool none = _a.Gen == 1 || r == 255;
        // Un sauvage capturé reçoit notre numéro de dresseur : la clé est donc déjà celle qu'il aura en équipe.
        uint key = (uint)Be(_m.Bytes(A(_a.Id), 2)!, 0) << 16 | (uint)dv;
        return new(key, b[0], dex, GameData.Species(dex), GameData.Species(dex), lv, hp, max, GameData.Status((uint)st), 0, shiny, false, !none && (r == 254 || r != 0 && atk * 17 < r), none, 0, GameData.Types(_a.Gen, dex, 0, _a.Alt)) { IVs = ReadDvs(dv) };
    }

    static IndividualValues ReadDvs(int word)
    {
        int attack = word >> 12, defense = word >> 8 & 15, speed = word >> 4 & 15, special = word & 15;
        int hp = (attack & 1) << 3 | (defense & 1) << 2 | (speed & 1) << 1 | special & 1;
        return new(hp, attack, defense, special, special, speed, UsesDvs: true);
    }

    void ReadBattle()
    {
        int b = B(_a.Battle); bool now = b is 1 or 2;
        if (now)
        {
            if (!_in) { _battle = null; _in = true; }
            List<PartyMon> foes = b == 2 && Read(_a.FoeCount, _a.FoeNicks) is { Count: > 0 } l ? l : ActiveFoe() is { } f ? [f] : [];
            if (foes.Count == 0) return; if (_battle != null && _battle.Kind == BattleKind.Wild && _battle.Foes[0].Key != foes[0].Key) foes = [_battle.Foes[0]]; // Métamorph / Morphing
            _battle = new(b == 2 ? BattleKind.Trainer : BattleKind.Wild, false, foes, BattleResult.None);
        }
        else if (_in)
        {
            _in = false; _hold = 120; if (_battle == null) return; int r = _m.U8(A(_a.Result)) & 0x0F; bool caught = _battle.Kind == BattleKind.Wild && _party.Any(p => p.Key == _battle.Foes[0].Key);
            _battle = _battle with { Result = caught ? BattleResult.Caught : b == 0xFF || r == 1 ? BattleResult.Lost : r == 2 ? BattleResult.Ran : BattleResult.Won };
        }
        else if (_hold > 0 && --_hold == 0) _battle = null;
    }

    void ReadPosition()
    {
        int g = _a.Gen == 1 ? 0 : B(_a.MapGroup), map = B(_a.MapId); float x = B(_a.X), y = B(_a.Y); var f = _pos?.Facing ?? Facing.Down; bool moving = false;
        if (_a.Gen == 1)
        {
            // Les coordonnées changent à la fin du pas ; le compteur de marche descend de 8 à 0.
            int left = _m.U8(_a.Alt ? 0xCFC4u : 0xCFC5u); f = _m.U8(0xC109) switch { 4 => Facing.Up, 8 => Facing.Left, 0xC => Facing.Right, _ => Facing.Down };
            if (left is > 0 and < 8) { float t = (8 - left) / 8f; y += (sbyte)_m.U8(0xC103) * t; x += (sbyte)_m.U8(0xC105) * t; moving = true; }
            _overworld = !_in && _m.U8(_a.Alt ? 0xCFC3u : 0xCFC4u) == 0;
        }
        else
        {
            // Même principe : direction et durée restante du pas dans la fiche du personnage.
            uint s = _a.Alt ? 0xD4D6u : 0xD1FDu; int dir = B(s + 7), left = B(s + 10); f = (B(s + 8) >> 2 & 3) switch { 1 => Facing.Up, 2 => Facing.Left, 3 => Facing.Right, _ => Facing.Down };
            if (dir != 0xFF && left is > 0 and <= 16)
            {
                _stepMax = Math.Max(_stepMax, left); int full = _stepMax <= 4 ? 4 : _stepMax <= 8 ? 8 : 16; float t = Math.Clamp(1 - left / (float)full, 0, 1); moving = true;
                if (f == Facing.Up) y -= t; else if (f == Facing.Down) y += t; else if (f == Facing.Left) x -= t; else x += t;
            }
            else _stepMax = 0;
            _overworld = !_in;
        }
        var (zone, name) = Zone(g, map); _pos = new(_world, g, map, x, y, f, moving, zone, name);
    }

    (int, string) Zone(int g, int map)
    {
        if (_a.Gen == 1) return Gen1Zone(map);
        // En-tête de carte : 9 octets, lieu à +5, dans la banque 25 de la ROM.
        int bank = _a.GroupTable & ~0x3FFF, ptr = _rom.U16(_a.GroupTable + (g - 1) * 2); if (g is 0 or > 26 || ptr is < 0x4000 or >= 0x8000) return (g << 8 | map, "");
        var h = _rom.At(bank + (ptr & 0x3FFF) + (map - 1) * 9, 9); if (h.IsEmpty || h[5] is 0 or > 0x5F) return (g << 8 | map, ""); return (h[5], GameData.Location(2, h[5]));
    }
    static readonly string[] Towns = ["Bourg Palette", "Jadielle", "Argenta", "Azuria", "Lavanville", "Carmin sur Mer", "Céladopole", "Parmanie", "Cramois'Île", "Plateau Indigo", "Safrania"];
    internal static (int, string) Gen1Zone(int m) => m switch
    {
        <= 10 => (m, Towns[m]), >= 12 and <= 36 => (m, $"Route {m - 11}"), 51 => (51, "Forêt de Jade"), >= 59 and <= 61 => (59, "Mont Sélénite"), 82 or 232 => (82, "Grotte"), 83 => (83, "Centrale"),
        108 or 194 or 198 => (108, "Route Victoire"), >= 142 and <= 148 => (142, "Tour Pokémon"), >= 159 and <= 162 or 192 => (192, "Îles Écume"), 165 or >= 214 and <= 216 => (165, "Manoir Pokémon"),
        197 => (197, "Cave Taupiqueur"), >= 217 and <= 225 or 156 => (217, "Parc Safari"), >= 226 and <= 228 => (226, "Caverne Azurée"), >= 95 and <= 104 => (95, "L'Océane"), >= 199 and <= 202 => (199, "Repaire Rocket"),
        >= 181 and <= 191 or >= 207 and <= 213 or >= 233 and <= 236 => (181, "Sylphe SARL"), _ => (m, "Intérieur"),
    };

    public bool TryProject(MapPosition o, int w, int h, out float x, out float y)
    {
        x = y = 0; if (!_overworld || _pos is not { } p || o.World != _world || (o.MapGroup, o.MapId) != (p.MapGroup, p.MapId)) return false;
        // Écran de 160 × 144 ; le personnage occupe 64..80 en largeur et ses pieds sont à 76.
        x = 72 + (o.X - p.X) * 16 - w / 2f; y = 76 + (o.Y - p.Y) * 16 - h; return x > -w && x < 160 && y > -h && y < 144;
    }
    public SpriteImage? CaptureAvatar() => null;
    public bool TryFaint(uint key)
    {
        if (_in || !_found || Read(_a.Party, _a.Nicks) is not { } l) return false; int i = l.FindIndex(p => p.Key == key); if (i < 0 || l[i].Egg) return false; if (l[i].Hp == 0) return true;
        return l.Any(p => p.Hp > 0 && !p.Egg && p.Key != key) && _m.W16(A(_a.Party) + 8 + (uint)(i * _mon) + (_a.Gen == 1 ? 1u : 0x22u), 0);
    }

    internal static string Text(byte[]? b)
    {
        var s = new StringBuilder(); if (b == null) return "";
        foreach (var c in b)
        {
            if (c == 0x50) return s.ToString().TrimEnd();
            char k = c switch { 0x7F => ' ', >= 0x80 and <= 0x99 => (char)('A' + c - 0x80), >= 0xA0 and <= 0xB9 => (char)('a' + c - 0xA0), >= 0xF6 => (char)('0' + c - 0xF6), 0xBA => 'é', 0xE0 => '\'', 0xE3 => '-', 0xE6 => '?', 0xE7 => '!', 0xE8 => '.', 0xEF => '♂', 0xF5 => '♀', 0xF4 => ',', _ => '\0' };
            if (k != 0) s.Append(k); else if (c == 0) return "";
        }
        return ""; // pas de fin de chaîne : ce n'est pas un nom
    }
}
