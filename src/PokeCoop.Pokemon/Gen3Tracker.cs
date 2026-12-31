using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon;

/// <summary>Adresses d'un jeu GBA. 0 = inconnue. Origine : tables de symboles publiques des projets pret.</summary>
sealed record Gen3Map
{
    public uint Party, PartyCount, Enemy, BattleType, Outcome;        // équipe et combat
    public uint Sb1Ptr, Sb2Ptr, Sb1, Sb2;                             // sauvegarde : par pointeur, ou fixe (Rubis/Saphir)
    public uint Header, Objects, Avatar, Sprites, CoordX, CoordY, Camera, Palette, Main, Bag;
    public uint Active;                                               // Pokémon sur le terrain
}

/// <summary>Position des données dans la sauvegarde, commune à toute une famille (langues, révisions et hacks).</summary>
sealed record Gen3Family(string World, bool Pointers, int PartyCount, int Money, int Balls, int BallSlots, int Badges, int Key, int BallPocket, uint InBattle, Gen3Map Known);

sealed class Gen3Tracker : IGameTracker
{
    const uint Ew = 0x02000000, Iw = 0x03000000; const int EwLen = 0x40000, IwLen = 0x8000;

    internal static readonly Gen3Family FrLg = new("kanto-gen3", true, 0x34, 0x290, 0x430, 13, 0xEE0 + (0x820 >> 3), 0xF20, 2, 0x439, new()
    {
        Party = 0x02024284, PartyCount = 0x02024029, Enemy = 0x0202402C, BattleType = 0x02022B4C, Outcome = 0x02023E8A, Sb1Ptr = 0x03005008, Sb2Ptr = 0x0300500C,
        Header = 0x02036DFC, Objects = 0x02036E38, Avatar = 0x02037078, Sprites = 0x0202063C, CoordX = 0x02021BC8, CoordY = 0x02021BCA, Camera = 0x03005050, Palette = 0x020371F8, Main = 0x030030F0, Bag = 0x0203988C, Active = 0x02023BE4,
    });
    internal static readonly Gen3Family Emerald = new("hoenn-gen3", true, 0x234, 0x490, 0x650, 16, 0x1270 + (0x867 >> 3), 0xAC, 1, 0x439, new()
    {
        Party = 0x020244EC, PartyCount = 0x020244E9, Enemy = 0x02024744, BattleType = 0x02022FEC, Outcome = 0x0202433A, Sb1Ptr = 0x03005D8C, Sb2Ptr = 0x03005D90,
        Header = 0x02037318, Objects = 0x02037350, Avatar = 0x02037590, Sprites = 0x02020630, CoordX = 0x02021BBC, CoordY = 0x02021BBE, Camera = 0x03005DD0, Palette = 0x02037714, Main = 0x030022C0, Bag = 0x02039DD8, Active = 0x02024084,
    });
    internal static readonly Gen3Family RubySapphire = new("hoenn-gen3", false, 0x234, 0x490, 0x600, 16, 0x1220 + (0x807 >> 3), 0, 1, 0x43D, new()
    {
        Party = 0x03004360, PartyCount = 0x03004350, Enemy = 0x030045C0, BattleType = 0x020239F8, Outcome = 0x02024D26, Sb1 = 0x02025734, Sb2 = 0x02024EA4,
        Header = 0x0202E828, Objects = 0x030048A0, Avatar = 0x0202E858, Sprites = 0x02020004, CoordX = 0x030024D0, CoordY = 0x030027E0, Camera = 0x03004880, Palette = 0x0202EAC8, Main = 0x03001770, Active = 0x02024A80,
    });

    readonly IGameMemory _m; readonly RomImage _rom; readonly Gen3Family _fam; readonly Gen3Map _known; readonly Gen3Species _species; readonly string _name; string _world; readonly string _sha; readonly bool _noKnown;
    uint _fieldControls;
    Gen3Map _a; bool _locked; int _badFrames; long _n;
    byte[] _rawParty = [], _rawFoe = []; List<PartyMon> _party = [], _foe = []; int _partyBad;
    string _trainer = ""; uint _tid; int _badges, _money, _minutes, _balls;
    bool _inBattle, _fresh, _overworld; BattleState? _battle; int _hold; MapPosition? _pos;
    readonly Categories.IMoveSplit? _split; readonly MatchupBuilder _matchups; Matchup? _matchup; readonly List<Active> _mine = [], _others = [];
    readonly record struct View(int Group, int Map, float X, float Y, float FeetX, float FeetY, bool Ok);
    // Les vues sont numérotées par le compteur de balayages du jeu : l'image affichée est en retard sur la mémoire.
    readonly View[] _views = new View[4]; readonly uint[] _viewId = new uint[4]; View _shown; uint _scan, _ahead; int _pace;
    (uint Cb1, uint Cb2) _cbKnown; bool _cbField;

    public static Gen3Tracker? TryCreate(IGameMemory m, RomIdentity rom)
    {
        if (rom.GameCode.Length < 3) return null;
        var (fam, name) = rom.GameCode[..3] switch
        {
            "BPR" => (FrLg, "Pokémon Rouge Feu"), "BPG" => (FrLg, "Pokémon Vert Feuille"), "BPE" => (Emerald, "Pokémon Émeraude"),
            "AXV" => (RubySapphire, "Pokémon Rubis"), "AXP" => (RubySapphire, "Pokémon Saphir"), _ => ((Gen3Family?)null, ""),
        };
        if (fam == null) return null;
        if (rom.Size > 16 << 20) name += " (modifié)";
        return new(m, fam, name, rom.Path, rom.Sha1, false, rom.GameCode) { _fieldControls = NativeFieldOverlay.EmeraldLock(rom) };
    }

    internal Gen3Tracker(IGameMemory m, Gen3Family fam, string name, string romPath, string sha, bool searchOnly, string code = "", Func<RomImage, ushort, ushort>? dex = null, Func<RomImage, IBattleRules>? rules = null, Gen3Map? known = null)
    {
        _m = m; _fam = fam; _known = known ?? fam.Known; _name = name; _world = fam.World; _sha = sha; _noKnown = searchOnly; _rom = new(romPath); _species = new(_rom, fam.Pointers, dex == null ? null : s => dex(_rom, s)); _matchups = new(_rom, 3, code, false, rules); _split = code == Gba.EmeraldRom.French.Code ? Categories.EmeraldSplit.Instance : null; _a = searchOnly ? new() : _known; _ = GameData.Species(1);
    }
    internal Gen3Map Addresses => _a;

    static bool InEw(uint a) => a is >= Ew and < Ew + EwLen;
    static uint W(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);
    static ushort H(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    static short S(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadInt16LittleEndian(b[o..]);
    uint Sb1 => _a.Sb1Ptr != 0 ? _m.U32(_a.Sb1Ptr) : _a.Sb1;
    uint Sb2 => _a.Sb2Ptr != 0 ? _m.U32(_a.Sb2Ptr) : _a.Sb2;

    public TrackerSnapshot Update(long frame)
    {
        _n++;
        bool loaded = SaveOk();
        if (!_locked) { if (loaded && (_a.Objects == 0 || FindPlayer(out _)) && PartyPlausible()) { _locked = _a.Objects != 0; _badFrames = 0; } else if (++_badFrames > 240 || _noKnown) Search(); }
        if (loaded) { ReadParty(); if (_n % 20 == 0 || _trainer.Length == 0) ReadTrainer(); ReadBattle(); ReadPosition(); }
        else if (_a.Party != 0 && _a.Sb1Ptr == 0 && _a.Sb1 == 0) { ReadParty(); ReadBattle(); }
        else { _overworld = false; _pos = null; _party = []; _rawParty = []; _battle = null; _inBattle = false; _trainer = ""; _shown = default; Array.Clear(_views); }
        bool partyOnly = _a.Objects == 0 || _a.Sprites == 0;
        return new(_name, 3, _a.Party == 0 ? TrackerSupport.None : partyOnly ? TrackerSupport.PartyOnly : TrackerSupport.Full, loaded || _party.Count > 0, _trainer, _tid, _badges, _money, _minutes, _balls,
            _overworld, _pos, _party, _battle)
        {
            Matchup = ReadMatchup(),
            FieldOverlayClear = loaded && _overworld && (_fieldControls == 0 || NativeFieldOverlay.EmeraldIsClear(_m, _fieldControls))
        };
    }

    // ---- Sauvegarde, équipe, combat -----------------------------------------------------------------

    static bool IsSb2(ReadOnlySpan<byte> b) => Gen3Text.IsName(b[..8]) && b[8] <= 1 && H(b, 0xE) <= 999 && b[0x10] < 60 && b[0x11] < 60 && W(b, 0xA) != 0;
    bool SaveOk()
    {
        uint a = Sb1, b = Sb2; if (!InEw(a) || !InEw(b)) return false;
        Span<byte> s = stackalloc byte[0x14]; return _m.Read(b, s) && IsSb2(s) && _m.U8(a + (uint)_fam.PartyCount) <= 6;
    }
    bool PartyPlausible()
    {
        if (_a.Party == 0) return false; int n = _a.PartyCount == 0 ? 6 : _m.U8(_a.PartyCount); if (n > 6) return false;
        var b = _m.Bytes(_a.Party, 100); return b != null && (n == 0 || MonCodec.ReadGen3(b, _species) != null);
    }
    List<PartyMon>? ReadMons(byte[] raw)
    {
        var l = new List<PartyMon>(6);
        for (int i = 0; i < 6; i++) { var s = raw.AsSpan(i * 100, 100); if (W(s, 0) == 0 && W(s, 4) == 0) break; if (MonCodec.ReadGen3(s, _species) is not { } p) return l.Count > 0 && s[0x54] == 0 ? l : null; l.Add(p); }
        return l;
    }
    void ReadParty()
    {
        // Combat à deux : l'équipe en mémoire est mêlée à celle de l'ami, la vraie est à côté.
        int n = 0; bool duo = _a.Party != 0 && Duo.DuoMailbox.Mixed(_m);
        var raw = _a.Party == 0 ? null : duo ? Duo.DuoMailbox.OwnParty(_m, _a.Party, out n) : _m.Bytes(_a.Party, 600); if (raw == null || raw.AsSpan().SequenceEqual(_rawParty)) return;
        if (!duo) n = _a.PartyCount == 0 ? 6 : _m.U8(_a.PartyCount);
        if (ReadMons(raw) is { } l && n <= 6) { _party = l.Count > n ? l.GetRange(0, n) : l; _rawParty = l.Count == n || n == 6 ? raw : []; _partyBad = 0; }
        else if (++_partyBad > 120) { _party = []; _rawParty = []; }
    }

    void ReadTrainer()
    {
        uint a = Sb1, b = Sb2; var t = _m.Bytes(b, 0x14); if (t == null) return;
        _trainer = Gen3Text.Decode(t.AsSpan(0, 8)); _tid = W(t, 0xA); _minutes = H(t, 0xE) * 60 + t[0x10];
        uint key = _fam.Key == 0 ? 0 : _m.U32(b + (uint)_fam.Key), money = _m.U32(a + (uint)_fam.Money);
        _money = (int)Math.Min((money ^ key) <= 9_999_999 ? money ^ key : money, 9_999_999);
        _badges = BitOperations.PopCount((uint)_m.U16(a + (uint)_fam.Badges) >> (_fam == FrLg ? 0 : 7) & 0xFF);
        // Les hacks agrandissent souvent le sac : la table des poches dit où il se trouve vraiment.
        uint bag = a + (uint)_fam.Balls; int slots = _fam.BallSlots;
        if (_a.Bag != 0 && _m.U32(_a.Bag + (uint)_fam.BallPocket * 8) is var p && InEw(p) && _m.U8(_a.Bag + (uint)_fam.BallPocket * 8 + 4) is > 0 and <= 100 and var cap) { bag = p; slots = cap; }
        int balls = 0; var raw = _m.Bytes(bag, slots * 4);
        for (int i = 0; raw != null && i < slots; i++)
        {
            if (H(raw, i * 4) == 0) continue; int q = H(raw, i * 4 + 2), d = q ^ (int)(key & 0xFFFF); balls += d <= 999 ? d : q <= 999 ? q : 0;
        }
        _balls = balls;
    }

    void ReadBattle()
    {
        bool now = _a.Main != 0 ? (_m.U8(_a.Main + _fam.InBattle) & 2) != 0 : false;
        if (_a.Main == 0 && _a.Enemy != 0) now = _m.U8(_a.Outcome) == 0 && _m.Bytes(_a.Enemy, 100) is { } e && MonCodec.ReadGen3(e, _species) != null && !_overworld;
        var res = _a.Outcome == 0 ? BattleResult.None : (_m.U8(_a.Outcome) & 0x7F) switch
        { 1 => BattleResult.Won, 2 or 3 => BattleResult.Lost, 4 or 5 => BattleResult.Ran, 6 => BattleResult.FoeFled, 7 => BattleResult.Caught, _ => BattleResult.None };
        if (now && _a.Enemy != 0)
        {
            if (!_inBattle) { _rawFoe = []; _foe = []; _battle = null; _fresh = false; }
            _inBattle = true; if (res == BattleResult.None) _fresh = true; else if (!_fresh) res = BattleResult.None; // résultat du combat précédent, pas encore effacé
            var raw = _m.Bytes(_a.Enemy, 600);
            if (raw != null && !raw.AsSpan().SequenceEqual(_rawFoe) && ReadMons(raw) is { Count: > 0 } l) { _foe = l; _rawFoe = raw; }
            if (_foe.Count == 0) return;
            uint t = _m.U32(_a.BattleType); var kind = (t & 2) != 0 ? BattleKind.Link : (t & 8) != 0 ? BattleKind.Trainer : (t & 0x280) != 0 ? BattleKind.Other : BattleKind.Wild;
            if (_battle != null && _battle.Result != BattleResult.None) kind = _battle.Kind; // le jeu efface le type avant la fin des messages
            if (_battle == null || _battle.Kind != kind || _battle.Result != res || !ReferenceEquals(_battle.Foes, _foe)) _battle = new(kind, (t & 1) != 0, _foe, res);
        }
        else if (_inBattle) { _inBattle = false; _hold = 120; if (_battle != null) _battle = _battle with { Result = _fresh ? res : BattleResult.None }; }
        else if (_hold > 0 && --_hold == 0) _battle = null;
    }

    Matchup? ReadMatchup()
    {
        if (!_inBattle || _battle is not { Result: BattleResult.None } battle || _a.Active == 0) { _matchups.Reset(); return _matchup = null; }
        if (_n % 6 != 0) return _matchup;
        _mine.Clear(); _others.Clear(); int n = battle.IsDouble ? 4 : 2;
        if (_m.Bytes(_a.Active, n * ActiveSheet.Gen3.Stride) is { } b) ActiveSheet.Gen3.Read(b, n, _party, battle.Foes, s => _species.Get(s) is var (dex, name, _) ? (dex, name) : default, _mine, _others);
        return _matchup = _matchups.Build(_mine, _others, _split != null && _split.Active(_m) ? _split : null);
    }

    // ---- Position ---------------------------------------------------------------------------------------

    /// <summary>Objet « joueur » (24 h, 36 octets) correspondant au personnage actif.</summary>
    bool FindPlayer(out byte[] ob)
    {
        ob = []; if (_a.Objects == 0 || _a.Avatar == 0) return false;
        int id = _m.U8(_a.Avatar + 5); if (id >= 16) return false;
        var b = _m.Bytes(_a.Objects + (uint)id * 0x24, 0x24); if (b == null || (b[0] & 1) == 0 || b[8] != 0xFF) return false;
        if (b[4] >= 65 || b[4] != _m.U8(_a.Avatar + 4)) return false;
        ob = b; return true;
    }

    /// <summary>La boucle de carte (callback1) contient en clair l'adresse de l'écran de carte (callback2) : valable pour toute version.</summary>
    bool OnField()
    {
        if (_a.Main == 0) return !_inBattle;
        uint c1 = _m.U32(_a.Main), c2 = _m.U32(_a.Main + 4); if (c1 == 0 || c2 == 0) return false;
        if (_cbKnown == (c1, c2)) return _cbField;
        _cbKnown = (c1, c2); _cbField = false;
        for (uint o = 0; o < 0x60; o += 4) if (_rom.Gba32((c1 & ~3u) + o) == c2) { _cbField = true; break; }
        return _cbField;
    }

    void ReadPosition()
    {
        _shown = default;
        // Radical Red remet le personnage en place dès l'écran-titre : tant qu'aucune carte n'est chargée, il n'est nulle part.
        bool loaded = _a.Header == 0 || _m.Bytes(_a.Header, 0x1C) is { } header && header.AsSpan().ContainsAnyExcept((byte)0);
        byte[] ob = []; bool ok = loaded && FindPlayer(out ob) && _a.Sprites != 0; _overworld = ok && !_inBattle && OnField();
        if (_inBattle && loaded && _pos == null && _a.Header != 0 && _a.Sb1Ptr != 0)
        {
            // Reprise directe en combat, sans image sur la carte pour initialiser le lieu.
            uint save = Sb1; int z = _m.U8(_a.Header + 0x14);
            _pos = new(_world, _m.U8(save + 4), _m.U8(save + 5), _m.S16(save), _m.S16(save + 2), Facing.Down, false, z, GameData.Location(3, z));
        }
        if (!ok || _inBattle) return;
        uint sb1 = Sb1; int group = (sbyte)_m.U8(sb1 + 4), map = _m.U8(sb1 + 5); if (group < 0) return;
        int cx = S(ob, 0x10) - 7, cy = S(ob, 0x12) - 7, px = S(ob, 0x14) - 7, py = S(ob, 0x16) - 7; float x = cx, y = cy;
        // Pendant un pas, la caméra avance de 1 à 15 pixels entre la case de départ et la case d'arrivée.
        int ox = 0, oy = 0; if (_a.Camera != 0) { ox = (int)_m.U32(_a.Camera + 0x10); oy = (int)_m.U32(_a.Camera + 0x14); }
        if (Math.Abs(ox) > 15 || Math.Abs(oy) > 15) ox = oy = 0;
        if (ox != 0 && Math.Abs(cx - px) <= 2) x = ox > 0 ? cx - 1 + ox / 16f : cx + 1 + ox / 16f;
        if (oy != 0 && Math.Abs(cy - py) <= 2) y = oy > 0 ? cy - 1 + oy / 16f : cy + 1 + oy / 16f;
        var f = (ob[0x18] & 15) switch { 2 => Facing.Up, 3 => Facing.Left, 4 => Facing.Right, _ => Facing.Down };
        bool moving = ox != 0 || oy != 0 || (cx, cy) != (px, py); int zone = _a.Header == 0 ? 0 : _m.U8(_a.Header + 0x14);
        if (_pos == null || _pos.MapGroup != group || _pos.MapId != map || _pos.ZoneId != zone) _pos = new(_world, group, map, x, y, f, moving, zone, GameData.Location(3, zone));
        else if (_pos.X != x || _pos.Y != y || _pos.Facing != f || _pos.Moving != moving) _pos = _pos with { X = x, Y = y, Facing = f, Moving = moving };

        var s = _m.Bytes(_a.Sprites + ob[4] * 0x44u, 0x44); if (s == null || (s[0x3E] & 1) == 0) return;
        int gx = (short)_m.U16(_a.CoordX), gy = (short)_m.U16(_a.CoordY); if ((s[0x3E] & 2) == 0) gx = gy = 0;
        Remember(new(group, map, x, y, S(s, 0x20) + gx, S(s, 0x22) + gy - (sbyte)s[0x29], true));
        LoadConnections(group, map);
    }

    /// <summary>L'écran montre l'état calculé avant le dernier balayage. Vérifié au pixel près en marchant avec mGBA et gpSP.</summary>
    void Remember(View v)
    {
        // gpSP s'arrête parfois au milieu du calcul : caméra centrée, on ne mélange pas deux temps.
        if (MathF.Abs(v.FeetX - 120) <= 2 && MathF.Abs(v.FeetY - 88) <= 2) v = v with { FeetX = 120, FeetY = 88 };
        uint c = _a.Main == 0 ? (uint)_n : _m.U32(_a.Main + 0x24);
        // Selon la charge, le moteur rend la main avant ou après le déplacement de la caméra (« en avance » d'une image). La marche étant
        // régulière, un pas double au milieu d'une case trahit le passage en avance, un pas nul le retour. Un vrai changement de vitesse, lui, part d'une case entière.
        uint passed = c - _scan; _scan = c;
        if (passed > 1) _ahead = 0;
        else if (passed == 1 && _viewId[c - 1 + _ahead & 3] == c - 1 + _ahead && _views[c - 1 + _ahead & 3] is { Ok: true } p && (p.Group, p.Map) == (v.Group, v.Map))
        {
            int d = (int)MathF.Round((MathF.Abs(v.X - p.X) + MathF.Abs(v.Y - p.Y)) * 16); bool start = p.X == MathF.Floor(p.X) && p.Y == MathF.Floor(p.Y);
            if (d == 0) { _ahead = 0; if (start) _pace = 0; }
            else if (_ahead == 0 && !start && d == 2 * _pace) { _ahead = 1; Put(c, Middle(p, v)); }
            else
            {
                if (_ahead == 0 && !start && 2 * d == _pace && _viewId[c - 2 & 3] == c - 2) { _ahead = 1; Put(c, p); Put(c - 1, Middle(_views[c - 2 & 3], p)); } // passage au tout premier pas
                _pace = d;
            }
        }
        uint id = c + _ahead;
        Put(id, v); _shown = v;
        for (uint k = 1; k < 4; k++) if (_viewId[c - k & 3] == c - k && _views[c - k & 3].Ok) { _shown = _views[c - k & 3]; break; }
    }

    void Put(uint id, View v) { _views[id & 3] = v; _viewId[id & 3] = id; }
    static View Middle(View a, View b) => (a.Group, a.Map) != (b.Group, b.Map) ? a : b with { X = (a.X + b.X) / 2, Y = (a.Y + b.Y) / 2, FeetX = MathF.Round((a.FeetX + b.FeetX) / 2), FeetY = MathF.Round((a.FeetY + b.FeetY) / 2) };

    // Cartes voisines : direction, décalage et taille, lus dans la ROM.
    (int, int) _connKey = (-1, -1); readonly Dictionary<(int, int), (int Dx, int Dy)> _conn = []; Task<uint>? _groupsTask; uint _groups; bool _noGroups;
    void LoadConnections(int group, int map)
    {
        if (_connKey == (group, map) || _a.Header == 0 || _noGroups) return;
        var h = _m.Bytes(_a.Header, 0x1C)!; uint layout = W(h, 0), conn = W(h, 12); if (!_rom.IsGba(layout, 8)) return;
        if (_groups == 0)
        {
            // Le tableau des cartes se retrouve une fois pour toutes en remontant depuis l'en-tête de la carte courante.
            _groupsTask ??= Task.Run(() => FindGroups(h[..0x14], group, map)); if (!_groupsTask.IsCompleted) return;
            _groups = _groupsTask.IsCompletedSuccessfully ? _groupsTask.Result : 0; if (_groups == 0) { _noGroups = true; return; }
        }
        _connKey = (group, map); _conn.Clear(); int w = (int)_rom.Gba32(layout), ht = (int)_rom.Gba32(layout + 4);
        int n = _rom.IsGba(conn, 8) ? (int)_rom.Gba32(conn) : 0; uint list = n is > 0 and < 16 ? _rom.Gba32(conn + 4) : 0;
        for (uint i = 0; i < n && list != 0; i++)
        {
            var c = _rom.Gba(list + i * 12, 12); if (c.IsEmpty) break; int dir = c[0], off = (int)W(c, 4), g = c[8], k = c[9];
            uint oh = _rom.Gba32(_rom.Gba32(_groups + (uint)g * 4) + (uint)k * 4), ol = _rom.Gba32(oh); int ow = (int)_rom.Gba32(ol), oht = (int)_rom.Gba32(ol + 4);
            if (ow is <= 0 or > 1024 || oht is <= 0 or > 1024) continue;
            if (dir switch { 1 => (off, ht), 2 => (off, -oht), 3 => (-ow, off), 4 => (w, off), _ => (int.MinValue, 0) } is { Item1: not int.MinValue } d) _conn[(g, k)] = d;
        }
    }
    uint FindGroups(byte[] header, int group, int map)
    {
        // 1. en-tête en ROM ; 2. pointeur vers lui = case [map] du groupe ; 3. pointeur vers le groupe = case [group] du tableau.
        foreach (var h in FindAll(header, 8))
            foreach (var e in FindAll(BitConverter.GetBytes(h), 16))
                foreach (var g in FindAll(BitConverter.GetBytes(e - (uint)map * 4), 16))
                    if (_rom.Gba32(g) == e - (uint)map * 4 && _rom.IsGba(g - (uint)group * 4) && _rom.IsGba(_rom.Gba32(g - (uint)group * 4))) return g - (uint)group * 4;
        return 0;
    }
    List<uint> FindAll(byte[] pat, int max)
    {
        var r = new List<uint>(); long pos = 0;
        while (pos < _rom.Length && r.Count < max)
        {
            int n = (int)Math.Min(_rom.Length - pos, 1 << 26); int k = _rom.At(pos, n).IndexOf(pat); if (k < 0) break;
            pos += k; if ((pos & 3) == 0) r.Add(0x08000000 + (uint)pos); pos++;
        }
        return r;
    }

    public bool TryProject(MapPosition o, int w, int h, out float x, out float y)
    {
        x = y = 0; var v = _shown; if (!_overworld || !v.Ok || o.World != _world) return false;
        float ox = o.X, oy = o.Y;
        if ((o.MapGroup, o.MapId) != (v.Group, v.Map)) { if (_connKey != (v.Group, v.Map) || !_conn.TryGetValue((o.MapGroup, o.MapId), out var d)) return false; ox += d.Dx; oy += d.Dy; }
        x = v.FeetX + MathF.Round((ox - v.X) * 16) - w / 2f; y = v.FeetY + MathF.Round((oy - v.Y) * 16) - h;
        return x > -w && x < 240 && y > -h && y < 160;
    }

    // ---- Personnage ---------------------------------------------------------------------------------------

    static readonly (int, int)[][] Shapes = [[(8, 8), (16, 16), (32, 32), (64, 64)], [(16, 8), (32, 8), (32, 16), (64, 32)], [(8, 16), (8, 32), (16, 32), (32, 64)]];

    public SpriteImage? CaptureAvatar()
    {
        if (!_overworld || _a.Sprites == 0 || _a.Palette == 0 || !FindPlayer(out var ob)) return null;
        var s = _m.Bytes(_a.Sprites + ob[4] * 0x44u, 0x44); if (s == null || (s[0x3E] & 5) != 1) return null;
        int a0 = H(s, 0), a1 = H(s, 2), a2 = H(s, 4), shape = a0 >> 14, size = a1 >> 14; if (shape == 3 || (a0 & 0x2000) != 0) return null;
        var (w, h) = Shapes[shape][size]; int len = w * h / 2; bool hflip = (a1 & 0x1000) != 0, vflip = (a1 & 0x2000) != 0;
        var tiles = Frame(s, len) ?? _m.Bytes(0x06010000 + (uint)(a2 & 0x3FF) * 32, len); var pal = _m.Bytes(_a.Palette + 0x200 + (uint)(a2 >> 12) * 32, 32);
        if (tiles == null || pal == null) return null;
        var px = new int[w * h]; bool any = false;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int sx = hflip ? w - 1 - x : x, sy = vflip ? h - 1 - y : y, t = sy / 8 * (w / 8) + sx / 8, b = tiles[t * 32 + sy % 8 * 4 + sx % 8 / 2], c = (sx & 1) == 0 ? b & 15 : b >> 4;
            if (c == 0) continue; int k = H(pal, c * 2), r = k & 31, g = k >> 5 & 31, bl = k >> 10 & 31; any = true;
            px[y * w + x] = unchecked((int)0xFF000000) | (r << 3 | r >> 2) << 16 | (g << 3 | g >> 2) << 8 | (bl << 3 | bl >> 2);
        }
        return any ? new(w, h, px) : null;
    }
    /// <summary>Image de l'animation en cours, prise dans la ROM : fonctionne même quand le moteur ne montre pas la mémoire vidéo.</summary>
    byte[]? Frame(byte[] s, int len)
    {
        uint anims = W(s, 8), images = W(s, 12); if (!_rom.IsGba(images, 8) || (s[0x3F] & 0x40) != 0) return null;
        uint cmd = _rom.Gba32(_rom.Gba32(anims + s[0x2A] * 4u) + s[0x2B] * 4u); int f = (short)(cmd & 0xFFFF); if (f is < 0 or > 255) return null;
        uint img = images + (uint)f * 8, data = _rom.Gba32(img); if ((_rom.Gba32(img + 4) & 0xFFFF) < len) return null;
        return data >= 0x08000000 ? _rom.Gba(data, len) is { IsEmpty: false } r ? r.ToArray() : null : InEw(data) ? _m.Bytes(data, len) : null;
    }

    public bool TryFaint(uint key)
    {
        if (_inBattle || _a.Party == 0 || !_overworld || Duo.DuoMailbox.Present(_m) && Duo.DuoMailbox.State(_m) != DuoPhase.Free) return false; var raw = _m.Bytes(_a.Party, 600); if (raw == null || ReadMons(raw) is not { } l) return false;
        int i = l.FindIndex(p => p.Key == key); if (i < 0 || l[i].Egg) return false; if (l[i].Hp == 0) return true;
        if (!l.Any(p => p.Hp > 0 && !p.Egg && p.Key != key)) return false; // une équipe entière à zéro bloquerait le jeu
        return _m.W16(_a.Party + (uint)i * 100 + 0x56, 0);
    }

    // ---- Recherche des adresses (autres langues, hacks recompilés) ---------------------------------------------

    int _stage; uint _cur = Ew; readonly byte[] _ew = new byte[EwLen]; Gen3Map _f = new(); List<uint> _parties = [];
    static bool Step(uint a) => (a & 3) == 0;

    /// <summary>Une petite tranche de recherche par image ; les candidats doivent tous être cohérents entre eux.</summary>
    void Search()
    {
        switch (_stage)
        {
            case 0: // pointeurs vers la sauvegarde, puis structure principale
                {
                    if (_n % 30 != 0) return; var b = _m.Bytes(Iw, IwLen); if (b == null) return; _f = new(); _parties = [];
                    var w = MemoryMarshal.Cast<byte, uint>(b); Span<byte> t = stackalloc byte[0x14];
                    if (_fam.Pointers)
                        for (int i = 0; i + 2 < w.Length; i++)
                            if (InEw(w[i]) && InEw(w[i + 1]) && InEw(w[i + 2]) && Step(w[i] | w[i + 1] | w[i + 2]) && w[i + 2] > w[i] && _m.Read(w[i + 1], t) && IsSb2(t) && _m.U8(w[i] + (uint)_fam.PartyCount) <= 6)
                            { _f = _f with { Sb1Ptr = Iw + (uint)i * 4, Sb2Ptr = Iw + (uint)i * 4 + 4 }; break; }
                    for (int i = 0; i + 2 < w.Length; i++)
                    {
                        uint c1 = w[i], c2 = w[i + 1]; if ((c1 & 1) == 0 || (c2 & 1) == 0 || !_rom.IsGba(c1, 0x60) || !_rom.IsGba(c2, 4)) continue; bool self = false, cb = false;
                        for (uint o = 0; o < 0x60; o += 4) { uint v = _rom.Gba32((c1 & ~3u) + o); self |= v == Iw + (uint)i * 4; cb |= v == c2; }
                        if (self && cb) { _f = _f with { Main = Iw + (uint)i * 4 }; break; }
                    }
                    _cur = Ew; _stage = 1; return;
                }
            case 1: // structures de 100 octets avec somme de contrôle valide
                {
                    if (_cur == Ew && !_m.Read(Ew, _ew)) { _stage = 0; return; }
                    uint sb1 = _f.Sb1Ptr == 0 ? 0 : _m.U32(_f.Sb1Ptr), end = Math.Min(_cur + 0x4000, Ew + EwLen - 100); Span<byte> sub = stackalloc byte[48];
                    for (uint a = _cur; a < end; a += 4)
                    {
                        var s = _ew.AsSpan((int)(a - Ew), 100); if (W(s, 0) == 0 || s[0x54] is 0 or > 100 || H(s, 0x58) is 0 or > 999 || H(s, 0x56) > H(s, 0x58)) continue;
                        if (sb1 != 0 && a >= sb1 && a < sb1 + 0x4000) continue; // copie de la sauvegarde
                        if (MonCodec.TryDecodeGen3(s, sub, out _) && MonCodec.ReadGen3(s, _species) != null) _parties.Add(a);
                    }
                    _cur = end; if (end < Ew + EwLen - 100) return; _stage = 2; return;
                }
            case 2: PickParty(); PickMap(); _stage = 0; Adopt(); return;
        }
    }

    void PickParty()
    {
        // Début de rangée ; notre équipe porte notre numéro de dresseur.
        uint tid = _f.Sb2Ptr == 0 ? 0 : _m.U32(_m.U32(_f.Sb2Ptr) + 0xA);
        var starts = _parties.Where(a => !_parties.Contains(a - 100)).ToList(); if (starts.Count == 0) return;
        uint p = starts.FirstOrDefault(a => tid != 0 && W(_ew.AsSpan((int)(a - Ew)), 4) == tid); if (p == 0) p = tid == 0 ? starts[0] : 0; if (p == 0) return;
        var k = _known; uint D(uint known) => known == 0 ? 0 : p + (known - k.Party); // même agencement que le jeu d'origine autour de l'équipe
        _f = _f with { Party = p, Enemy = D(k.Enemy), BattleType = D(k.BattleType), Outcome = D(k.Outcome), Active = D(k.Active) };
        if (_fam.Pointers && _m.U8(D(k.PartyCount)) == Enumerable.Range(0, 6).TakeWhile(i => _parties.Contains(p + (uint)i * 100)).Count()) _f = _f with { PartyCount = D(k.PartyCount) };
    }

    void PickMap()
    {
        if (_f.Sb1Ptr == 0) return; uint sb1 = _m.U32(_f.Sb1Ptr); int x = _m.S16(sb1), y = _m.S16(sb1 + 2), g = _m.U8(sb1 + 4), n = _m.U8(sb1 + 5), layout = _m.U16(sb1 + 0x32); if (!_m.Read(Ew, _ew)) return;
        for (int a = 0; a + 0x270 < EwLen; a += 4)
        {
            // Personnage : actif, identifiant 0xFF, sur la carte et la case de la sauvegarde.
            if (_ew[a + 8] != 0xFF || (_ew[a] & 1) == 0 || _ew[a + 9] != n || _ew[a + 10] != g || Math.Abs(S(_ew, a + 0x10) - 7 - x) > 1 || Math.Abs(S(_ew, a + 0x12) - 7 - y) > 1) continue;
            for (int id = 0; id < 16; id++)
            {
                int ob = a - id * 0x24, av = ob + 0x240; if (ob < 0 || av + 0x24 > EwLen || _ew[av + 5] != id || _ew[av + 4] != _ew[a + 4] || _ew[av + 7] > 1) continue;
                uint header = 0; for (int h = ob - 0x1C; h > ob - 0x80 && h >= 0; h -= 4) if (_rom.IsGba(W(_ew, h)) && _rom.IsGba(W(_ew, h + 4)) && H(_ew, h + 0x12) == layout && H(_ew, h + 0x12) != 0) { header = Ew + (uint)h; break; }
                int sp = _ew[a + 4], sprites = FindSprites(sp, id, ob); if (sprites < 0) continue; var k = _known;
                _f = _f with
                {
                    Objects = Ew + (uint)ob, Avatar = Ew + (uint)av, Header = header, Sprites = Ew + (uint)sprites, CoordX = Ew + (uint)sprites + 0x158C, CoordY = Ew + (uint)sprites + 0x158E,
                    Palette = Ew + (uint)av + (k.Palette - k.Avatar), Camera = _f.Sb1Ptr + (k.Camera - k.Sb1Ptr),
                };
                if (_m.U32(_f.Camera + 4) >= 65) _f = _f with { Camera = 0 };
                return;
            }
        }
    }
    int FindSprites(int sp, int id, int objects)
    {
        // Chaque personnage visible note son numéro d'objet dans son sprite (data[0]).
        for (int b = 0; b + 0x1590 < EwLen; b += 4)
        {
            int s = b + sp * 0x44; if (H(_ew, s + 0x2E) != id || (_ew[s + 0x3E] & 3) != 3 || !_rom.IsGba(W(_ew, s + 8), 4) || !_rom.IsGba(W(_ew, s + 12), 4) && !InEw(W(_ew, s + 12))) continue; bool all = true;
            if (Math.Abs(S(_ew, s + 0x20) + S(_ew, b + 0x158C) - 120) > 8) continue;
            for (int i = 0; i < 16 && all; i++) { int o = objects + i * 0x24; if ((_ew[o] & 1) == 0 || _ew[o + 4] >= 64) continue; int t = b + _ew[o + 4] * 0x44; all = H(_ew, t + 0x2E) == i && (_ew[t + 0x3E] & 1) != 0; }
            if (all) return b;
        }
        return -1;
    }

    void Adopt()
    {
        if (_f.Party == 0 && _f.Objects == 0) return;
        if (_f.Party == 0 && _a.Party != 0 || _f.Objects == 0 && _a.Objects != 0 && !_noKnown && SaveOk()) return; // rien de mieux que ce qu'on a
        var k = _known; bool shifted = _f.Objects != 0 && _f.Objects != k.Objects;
        _a = _f; _rawParty = []; _rawFoe = []; _cbKnown = default;
        // Un jeu recompilé a en général ses propres cartes : seuls les joueurs de la même ROM se voient.
        _world = shifted && _sha.Length >= 8 ? $"{_fam.World}#{_sha[..8]}" : _fam.World; _pos = null;
    }
}
