using System.Buffers.Binary;
using System.Runtime.InteropServices;
using PKHeX.Core;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon;

/// <summary>
/// Générations 4 et 5. Rien n'est à une adresse fixe : tout est retrouvé par sa forme (équipe chiffrée, personnage, caméra),
/// ce qui fonctionne quelle que soit la langue ou la modification de la ROM. La recherche parcourt 1 Mo par image.
/// </summary>
sealed class DsTracker : IGameTracker
{
    const uint Ram = 0x02000000; const int ChunkBytes = 1 << 20, Overlap = 256;

    /// <summary>Position des données dans le bloc de sauvegarde, tel que recopié en mémoire.</summary>
    internal sealed record Layout(string Name, string World, int Gen, bool Alt, int Party, int Trainer, int Location, int Balls, int BallSlots, int Money, int Badges)
    {
        /// <summary>Génération 5 : résultat du combat, compté depuis l'adresse de l'équipe adverse dans la fiche de préparation. Celle de Noir et Blanc est plus courte.</summary>
        internal uint Result => Alt ? 0x80u : 0x64u;
    }
    internal static Layout? For(string code) => code.Length < 3 ? null : code[..3] switch
    {
        "ADA" => new("Pokémon Diamant", "sinnoh", 4, false, 0x90, 0x64, 0x1238, 0xCE0, 15, 0x78, 0x7E),
        "APA" => new("Pokémon Perle", "sinnoh", 4, false, 0x90, 0x64, 0x1238, 0xCE0, 15, 0x78, 0x7E),
        "CPU" => new("Pokémon Platine", "sinnoh", 4, false, 0x98, 0x68, 0x1280, 0xCEC, 15, 0x7C, 0x82),
        "IPK" => new("Pokémon Or HeartGold", "johto-gen4", 4, true, 0x90, 0x64, 0x1234, 0xD04, 24, 0x78, 0x7E),
        "IPG" => new("Pokémon Argent SoulSilver", "johto-gen4", 4, true, 0x90, 0x64, 0x1234, 0xD04, 24, 0x78, 0x7E),
        "IRB" => new("Pokémon Noir", "unys-1", 5, false, 0x18E00, 0x19404, 0, 0x18400, 261, 0x21200, 0x21204),
        "IRA" => new("Pokémon Blanc", "unys-1", 5, false, 0x18E00, 0x19404, 0, 0x18400, 261, 0x21200, 0x21204),
        "IRE" => new("Pokémon Noir 2", "unys-2", 5, true, 0x18E00, 0x19404, 0, 0x18400, 261, 0x21100, 0x21104),
        "IRD" => new("Pokémon Blanc 2", "unys-2", 5, true, 0x18E00, 0x19404, 0, 0x18400, 261, 0x21100, 0x21104),
        _ => null,
    };

    readonly IGameMemory _m; readonly Layout _l; readonly RomImage _rom; readonly TousPokemon.Noir2Numeros? _numbers; readonly int _size, _monSize; readonly byte[] _buf;
    bool _black2Overlay;
    int _cursor; // prochain bloc à parcourir
    uint _main, _object, _field, _work, _camera, _zones; // adresses trouvées (0 = inconnue)
    byte[] _name = []; long _frame; int _mainBad;
    byte[] _rawParty = []; List<PartyMon> _party = [], _liveParty = []; byte[] _rawLive = [];
    readonly Dictionary<uint, byte[]> _foeRaw = []; readonly Dictionary<uint, List<PartyMon>> _foes = []; readonly HashSet<uint> _pairs = [];
    BattleState? _battle; int _battleHold; bool _inBattle; uint _setup; BattleResult _seenResult;
    readonly MatchupBuilder _matchups; readonly DsActive _active; Matchup? _matchup; uint _live;
    MapPosition? _pos; float _worldY; bool _overworld; Camera? _cam;
    readonly Queue<(Camera? Cam, float Y, long At)> _coming = []; (Camera? Cam, float Y) _shown, _raw; long _rawAt; int _beat, _sameBeat;
    readonly SortedSet<uint> _maybe = []; long _settle; string _trainer = ""; uint _tid; int _money, _badges, _minutes, _balls;
    byte[]? _zoneHeaders; int _zoneCount; readonly HashSet<int> _openMatrices = [0];

    internal readonly record struct Camera(float Tan, float Aspect, float Px, float Py, float Pz, float Tx, float Ty, float Tz);

    public static DsTracker? TryCreate(IGameMemory m, RomIdentity rom) =>
        For(rom.GameCode) is { } l ? new(m, l, rom.Path, rom.GameCode) { _black2Overlay = NativeFieldOverlay.IsBlack2(rom) } : null;

    internal DsTracker(IGameMemory m, Layout l, string romPath, string code = "")
    {
        _m = m; _l = l; _rom = new(romPath); _monSize = l.Gen == 4 ? MonCodec.Gen4Size : MonCodec.Gen5Size;
        _size = Math.Min(m.Regions.Where(r => r.Start == Ram).Select(r => r.Length).DefaultIfEmpty(0).Max(), 0x400000); _buf = new byte[ChunkBytes + Overlap];
        _numbers = TousPokemon.Noir2Numeros.Of(romPath);
        _matchups = new(_rom, l.Gen, code, l.Alt, _numbers is { } n ? r => TousPokemon.Noir2Regles.Read(r, n, code) : null); _active = new(m, l.Gen, _numbers != null);
        if (l.Gen == 5) LoadGen5Zones();
        _ = GameData.Species(1); _ = GameData.Types(l.Gen, 1, 0, l.Alt);
    }

    void LoadGen5Zones()
    {
        // En-têtes de zone : 48 octets, matrice à +4, nom de lieu à +26. Les matrices « à en-têtes » sont l'extérieur, d'un seul tenant.
        if (_rom.NdsFile("a/0/1/2") is { } z && RomImage.Narc(z) is { Count: > 0 } zf && zf[0].Count >= 48) { _zoneHeaders = [.. zf[0]]; _zoneCount = _zoneHeaders.Length / 48; }
        if (_rom.NdsFile("a/0/0/9") is not { } mtx) return;
        var f = RomImage.Narc(mtx); _openMatrices.Clear();
        for (int i = 0; i < f.Count; i++) if (f[i].Count >= 8 && f[i][0] == 1) _openMatrices.Add(i);
    }

    bool InRam(uint a) => a >= Ram && a < Ram + (uint)_size && (a & 3) == 0;
    static uint W(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);

    public TrackerSnapshot Update(long frame)
    {
        _frame++;
        if (_size < 0x100000) return GameTrackers.Empty(_l.Name, _l.Gen);
        if (_cursor >= 0) Scan(); else _cursor = 0; // une image de pause par tour : ne pas rester calé sur le rythme du jeu
        PickMain();
        bool loaded = ReadMain();
        if (loaded) { ReadBattle(); ReadPosition(); if (_frame % 20 == 0 || _trainer.Length == 0) ReadTrainer(); }
        else { _overworld = false; _pos = null; _battle = null; _inBattle = false; }
        if (_faintTries > 0) { if (!loaded || _inBattle || WriteFaint(_faintKey)) _faintTries = 0; else _faintTries--; }
        IReadOnlyList<PartyMon> party = _inBattle && _liveParty.Count > 0 ? _liveParty : _party;
        return new(_l.Name, _l.Gen, TrackerSupport.Full, loaded, _trainer, _tid, _badges, _money, _minutes, _balls, _overworld, _pos, loaded ? party : [], _battle)
        {
            Matchup = _matchup = loaded ? ReadMatchup() : null,
            FieldOverlayClear = loaded && _overworld && (!_black2Overlay || NativeFieldOverlay.Black2IsClear(_m))
        };
    }

    // ---- Recherche -----------------------------------------------------------------------------

    void Scan()
    {
        int len = Math.Min(ChunkBytes + Overlap, _size - _cursor); uint start = Ram + (uint)_cursor; var bytes = _buf.AsSpan(0, len);
        if (!_m.Read(start, bytes)) return;
        _cursor += ChunkBytes; if (_cursor >= _size) _cursor = -1;
        var w = MemoryMarshal.Cast<byte, int>(bytes); int lim = Math.Min(w.Length, ChunkBytes / 4);

        for (int i = Next(w, 0, lim, 6); i >= 0; i = Next(w, i + 1, lim, 6))
            if (i + 60 < w.Length && (uint)w[i + 1] <= 6 && (w[i + 1] == 0 || w[i + 2] != 0 && (w[i + 3] & 0xFFFF) == 0)) FoundParty(start + (uint)i * 4, w[i + 1]);
        if (_main == 0) return;
        if (_inBattle && _battle != null && _matchups.Ready && _active.Searching) _active.Look(w, lim, start, OnField, _battle.Foes, Teams());
        if (_l.Gen == 4)
        {
            if (_object == 0)
                for (int i = Next(w, 0, lim, 0xFF); i >= 0; i = Next(w, i + 1, lim, 0xFF)) { uint a = start + (uint)i * 4 - 8; if (IsPlayerObject(a)) { _object = a; break; } }
            if (_field == 0)
            {
                int loc = (int)(Base + (uint)_l.Location);
                for (int i = Next(w, 0, lim, loc); i >= 0; i = Next(w, i + 1, lim, loc))
                {
                    uint a = start + (uint)i * 4;
                    foreach (uint off in (ReadOnlySpan<uint>)[0x1C, 0x20]) if (_field == 0 && IsFieldSystem(a - off)) _field = a - off;
                }
            }
            if (_zones == 0) FindZoneTable(w, lim, start);
        }
        else
        {
            if (_work == 0 && _name.Length > 0)
            {
                // Fiche de position suivie de la fiche du dresseur : zone, x, y, z, 0, 0, angle, …, nom.
                int first = BitConverter.ToInt32(_name, 0);
                for (int i = Next(w, 0, lim, first); i >= 0; i = Next(w, i + 1, lim, first)) { uint a = start + (uint)i * 4 - 0x20; if (IsPlayerWork(a)) { _work = a; break; } }
            }
            else if (_work != 0 && _field == 0 && ReadWork(_work, out var p))
                for (int i = Next(w, 0, lim, p.X); i >= 0; i = Next(w, i + 1, lim, p.X)) { uint a = start + (uint)i * 4; if (IsGen5Field(a)) { _field = a; break; } }
        }
        if (_camera == 0 && _pos != null)
            for (int i = Next(w, 0, lim, 0x1555); i >= 0; i = Next(w, i + 1, lim, 0x1555)) { uint a = start + (uint)i * 4 - 8; if (ReadCamera(a) != null) { _camera = a; break; } }
        foreach (var f in _foes.Keys)
            for (int i = Next(w, 1, lim, (int)f); i >= 0; i = Next(w, i + 1, lim, (int)f)) { uint a = start + (uint)i * 4; if (IsPair(a)) _pairs.Add(a); }
    }
    static int Next(ReadOnlySpan<int> w, int from, int lim, int v) { if (from >= lim) return -1; int k = w[from..lim].IndexOf(v); return k < 0 ? -1 : k + from; }

    void FoundParty(uint a, int count)
    {
        if (a == _main) return;
        if (_main == 0 || a < _main && IsSaveParty(a))
        {
            // La sauvegarde d'abord : l'équipe y est entourée d'une fiche de dresseur cohérente (les copies de travail non).
            // Au démarrage, le jeu lit la cartouche dans un tampon placé plus loin : si l'original apparaît ensuite avant lui, on y passe.
            if (!IsSaveParty(a)) return; if (_maybe.Count == 0) _settle = _frame + 10; _maybe.Add(a); return;
        }
        if (count == 0 || _foes.ContainsKey(a) || _party.Count == 0 || _foes.Count >= 12) return;
        if (ReadParty(a, null, out var raw) is { Count: > 0 } l && !l.Any(x => _party.Any(p => p.Key == x.Key))) { _foes[a] = l; _foeRaw[a] = raw; }
    }

    /// <summary>L'original est toujours avant sa copie de secours. Le jeu déchiffre brièvement l'équipe : on insiste quelques images.</summary>
    void PickMain()
    {
        if (_maybe.Count == 0 || _frame < _settle) return;
        foreach (uint a in _maybe)
        {
            if (_main != 0 && a >= _main || !IsSaveParty(a)) continue;
            if (ReadParty(a, null, out _) is not { } l) { if (_frame < _settle + 40) return; continue; }
            if (_main != 0 && l.Count == 0 && _party.Count > 0) continue;                    // une équipe ne se vide jamais : ressemblance passagère
            if (_main != 0) Lose();
            _main = a; _mainBad = 0; _rawParty = []; _object = _field = _work = _camera = 0; _maybe.Clear(); ReadTrainer(); return;
        }
        _maybe.Clear();
    }

    /// <summary>L'équipe suivie, pour les essais : le jeu en laisse parfois de vieilles copies en mémoire.</summary>
    internal uint PartyAt => _main;
    uint Base => _main - (uint)_l.Party;

    bool IsSaveParty(uint a)
    {
        uint b = a - (uint)_l.Party; if (b < Ram) return false;
        var n = _m.Bytes(b + (uint)_l.Trainer, 0x28); if (n == null) return false;
        int end = -1; for (int i = 0; i < 16; i += 2) if (BitConverter.ToUInt16(n, i) == 0xFFFF) { end = i; break; }
        if (end < 2 || BitConverter.ToUInt32(n, 0x10) == 0) return false;
        for (int i = 0; i < end; i += 2) { int c = BitConverter.ToUInt16(n, i); if (c == 0 || _l.Gen == 4 && c > 0x0E00) return false; }
        int h = _l.Gen == 4 ? BitConverter.ToUInt16(n, 0x22) : BitConverter.ToUInt16(n, 0x20), mi = _l.Gen == 4 ? n[0x24] : n[0x22];
        if (h > 999 || mi > 59) return false;
        return _l.Gen == 5 || _m.U32(b + (uint)_l.Location) is > 0 and < 1000;
    }

    List<PartyMon>? ReadParty(uint a, byte[]? last, out byte[] raw)
    {
        raw = _m.Bytes(a, 8 + 6 * _monSize) ?? []; if (raw.Length == 0 || W(raw, 0) != 6 || W(raw, 4) > 6) return null;
        if (last != null && last.AsSpan().SequenceEqual(raw)) return null;
        var l = new List<PartyMon>(); int n = (int)W(raw, 4);
        for (int i = 0; i < n; i++) { if (MonCodec.ReadDs(raw.AsSpan(8 + i * _monSize, _monSize), _l.Gen, _l.Alt, _numbers) is not { } p) return null; l.Add(p); }
        return l;
    }

    // ---- Partie ----------------------------------------------------------------------------------

    bool ReadMain()
    {
        if (_main == 0) return false;
        var l = ReadParty(_main, _rawParty, out var raw);
        if (l != null) { _party = l; _rawParty = raw; _mainBad = 0; }
        else if (_rawParty.AsSpan().SequenceEqual(raw)) _mainBad = 0;
        else if (_numbers != null && SameParty(raw)) _mainBad = 0;
        else if (++_mainBad > 90) { Lose(); return false; } // le jeu écrit parfois l'équipe pendant quelques images
        if (_frame % 15 == 0 && !IsSaveParty(_main)) { Lose(); return false; }
        return true;
    }
    /// <summary>
    /// Noir 2 agrandi déchiffre l'équipe si longtemps que l'image peut tomber en plein milieu des centaines de fois de suite. Les personnalités, jamais chiffrées, disent que c'est toujours elle :
    /// la lâcher ferait prendre sa copie de secours, plus loin en mémoire, qui date de la dernière sauvegarde.
    /// </summary>
    bool SameParty(byte[] raw)
    {
        if (_party.Count == 0 || raw.Length == 0 || W(raw, 0) != 6 || W(raw, 4) != _party.Count) return false;
        for (int i = 0; i < _party.Count; i++) if (W(raw, 8 + i * _monSize) != _party[i].Key) return false;
        return true;
    }
    void Lose() { _main = 0; _party = []; _foes.Clear(); _foeRaw.Clear(); _pairs.Clear(); _trainer = ""; _name = []; _cam = null; }

    void ReadTrainer()
    {
        uint b = Base; var t = _m.Bytes(b + (uint)_l.Trainer, 0x28); if (t == null) return;
        _name = t[..8]; _trainer = _l.Gen == 4 ? StringConverter4.GetString(t.AsSpan(0, 16)) : MonCodec.Utf16(t.AsSpan(0, 16)); _tid = W(t, 0x10);
        _minutes = _l.Gen == 4 ? BitConverter.ToUInt16(t, 0x22) * 60 + t[0x24] : BitConverter.ToUInt16(t, 0x20) * 60 + t[0x22];
        _money = (int)Math.Min(_m.U32(b + (uint)_l.Money), 9_999_999); _badges = System.Numerics.BitOperations.PopCount(_m.U8(b + (uint)_l.Badges));
        if (_l.World == "johto-gen4") _badges += System.Numerics.BitOperations.PopCount(_m.U8(b + (uint)_l.Trainer + 0x1F));
        var bag = _m.Bytes(b + (uint)_l.Balls, _l.BallSlots * 4); if (bag == null) return; int balls = 0;
        for (int i = 0; i < bag.Length; i += 4) { int id = BitConverter.ToUInt16(bag, i), q = BitConverter.ToUInt16(bag, i + 2); if (id is >= 1 and <= 16 or >= 492 and <= 500 or 576 && q <= 999) balls += q; }
        _balls = balls;
    }

    // ---- Combat ------------------------------------------------------------------------------------

    /// <summary>Un combat garde côte à côte l'adresse de notre équipe et celle de l'équipe adverse.</summary>
    bool IsPair(uint a)
    {
        uint mine = _m.U32(a - 4), foe = _m.U32(a);
        return InRam(mine) && _foes.ContainsKey(foe) && _m.U32(mine) == 6 && _m.U32(mine + 8) is var k and not 0 && _party.Any(p => p.Key == k);
    }

    bool _duo; int _duoRest; byte[] _duoRaw = [], _duoRaw2 = []; List<PartyMon> _duoFoes = [], _duoMore = [];
    /// <summary>Combat à deux : un combat de dresseur comme un autre. L'équipe suivie reste celle du joueur, et les Pokémon de l'ami ne sont jamais des adversaires.</summary>
    bool ReadDuo()
    {
        if (_l.Gen != 5 || !Duo.DuoRam.Fighting(_m, out var foes, out var more))
        {
            if (!_duo)
            {
                if (_duoRest == 0) return false;
                _duoRest--; if (_battleHold > 0 && --_battleHold == 0) _battle = null; _foes.Clear(); _foeRaw.Clear(); _pairs.Clear(); return true;    // les fiches du combat traînent encore un instant en mémoire
            }
            if (Duo.DuoRam.Present(_m) && Duo.DuoRam.State(_m) == DuoPhase.Ending) return true;                                             // l’issue arrive du jeu du meneur
            _duoRest = 90; _duo = _inBattle = false; _foes.Clear(); _foeRaw.Clear(); _pairs.Clear(); _setup = 0; _seenResult = BattleResult.None;
            var end = Duo.DuoRam.Outcome(_m); if (end == 6 || _battle == null) { _battle = null; _battleHold = 0; return true; }      // liaison coupée : ce combat n'a pas eu lieu
            _battle = _battle with { Result = end == 1 ? BattleResult.Won : BattleResult.Lost }; _battleHold = 120; return true;
        }
        if (!_duo) { _duo = true; _duoRaw = []; _duoRaw2 = []; _duoFoes = []; _duoMore = []; _liveParty = []; _setup = 0; }
        if (ReadParty(foes, _duoRaw, out var raw) is { Count: > 0 } a) { _duoFoes = a; _duoRaw = raw; }
        if (ReadParty(more, _duoRaw2, out raw) is { Count: > 0 } b) { _duoMore = b; _duoRaw2 = raw; }
        if (_duoFoes.Count > 0) { _inBattle = true; _battle = new(BattleKind.Trainer, true, [.. _duoFoes, .. _duoMore], BattleResult.None); }
        return true;
    }

    void ReadBattle()
    {
        if (ReadDuo()) return;
        if (_foes.Count > 0)
            foreach (var f in _foes.Keys.ToArray())
            {
                var l = ReadParty(f, _foeRaw[f], out var raw);
                if (l is { Count: > 0 } && !l.Any(x => _party.Any(p => p.Key == x.Key)))
                {
                    if (l[0].Key != _foes[f][0].Key) _pairs.RemoveWhere(p => _m.U32(p) == f);
                    _foes[f] = l; _foeRaw[f] = raw;
                }
                else if (!_foeRaw[f].AsSpan().SequenceEqual(raw) && (raw.Length == 0 || W(raw, 0) != 6 || W(raw, 8) != _foes[f][0].Key || l != null)) { _foes.Remove(f); _foeRaw.Remove(f); }
            }
        _pairs.RemoveWhere(a => !IsPair(a));

        // La fiche de préparation survit parfois au combat ; le combat lui-même en tient toujours une deuxième copie.
        uint live = 0, setup = 0;
        foreach (var g in _pairs.GroupBy(a => _foes[_m.U32(a)][0].Key))
        {
            var l = g.Order().ToList(); if (l.Count < 2) continue;
            setup = l.FirstOrDefault(IsSetup, l[0]); live = l.LastOrDefault(a => a != setup && (_l.Gen == 5 || _m.U32(_m.U32(a) - 4) == 5), l.Last(a => a != setup));
        }
        if (live != 0)
        {
            uint mine = _m.U32(live - 4);
            if (!_inBattle) { _rawLive = []; _liveParty = []; _seenResult = BattleResult.None; }
            if (_l.Gen == 4 && ReadParty(mine, _rawLive, out var raw) is { Count: > 0 } lp) { _liveParty = lp; _rawLive = raw; }
            _inBattle = true; _setup = setup; _live = live; var (kind, dbl) = Kind(setup);
            _battle = new(kind, dbl, _foes[_m.U32(live)], BattleResult.None);
        }
        else if (_inBattle)
        {
            _inBattle = false; _battleHold = 120; _liveParty = [];
            _battle = _battle! with { Result = _setup != 0 ? Result() : BattleResult.None };
        }
        else if (_battleHold > 0)
        {
            // Le résultat est écrit au moment où le combat se referme.
            if (_battle is { Result: BattleResult.None } && Result() is not BattleResult.None and var r) _battle = _battle with { Result = r };
            if (--_battleHold == 0) _battle = null;
        }
        if (_inBattle && Result() is not BattleResult.None and var s) _seenResult = s;
        if (!_inBattle && _battle is { Result: BattleResult.None } && _seenResult != BattleResult.None) _battle = _battle with { Result = _seenResult };
    }

    // ---- Pokémon sur le terrain ----------------------------------------------------------------------
    IReadOnlyList<PartyMon> OnField => _liveParty.Count > 0 ? _liveParty : _party;
    /// <summary>Équipes engagées en génération 5 : les quatre places de la fiche de préparation, et la copie que tient le combat.</summary>
    List<uint> Teams()
    {
        var l = new List<uint>(); if (_l.Gen == 4) return l;
        void Add(uint a, int n) { for (uint i = 0; i < n; i++) if (_m.U32(a + i * 4) is var t && InRam(t) && _m.U32(t) == 6 && _m.U32(t + 4) is > 0 and <= 6 && !l.Contains(t)) l.Add(t); }
        if (_duo) Add(Duo.DuoRam.Setup(_m) + 0x24, 4); else { if (_live != 0) Add(_live - 4, 4); if (_setup != 0) Add(_setup - 4, 4); }
        return l;
    }
    /// <summary>Style du combat, 0x24 octets avant l'adresse de l'équipe adverse : simple, double, triple ou rotatif. À plusieurs dresseurs, chacun n'a qu'un Pokémon sur le terrain.</summary>
    int Front()
    {
        if (_duo || _setup == 0 || _m.U8(_setup - 6) != 0) return 1;
        return _m.U32(_setup - 0x24) switch { 0 => _battle!.IsDouble ? 2 : 1, 1 => 2, 2 => 3, _ => 0 };
    }
    Matchup? ReadMatchup()
    {
        if (!_inBattle || _battle == null || !_matchups.Ready) { _active.Reset(); _matchups.Reset(); return null; }
        if (_frame % 6 != 0) return _matchup;
        var (mine, foes) = _active.Read(OnField, _battle.Foes, Teams(), _l.Gen == 5 ? Front() : 0); return _matchups.Build(mine, foes);
    }

    bool IsSetup(uint a)
    {
        if (_l.Gen == 4) return _m.U32(_m.U32(a) - 4) != 5;
        uint st = _m.U32(a + 0xC); if (!InRam(st) || _name.Length == 0) return false;
        return (_m.Bytes(st, 12) ?? []).AsSpan().IndexOf(_name.AsSpan(0, 4)) >= 0;
    }
    (BattleKind, bool) Kind(uint a)
    {
        if (_l.Gen == 4)
        {
            uint t = _m.U32(a - 8);
            return ((t & 4) != 0 ? BattleKind.Link : (t & 1) != 0 ? BattleKind.Trainer : (t & 0x600) != 0 ? BattleKind.Other : BattleKind.Wild, (t & 0x1A) != 0);
        }
        // Génération 5 : un dresseur adverse a sa propre fiche ; un sauvage n'en a pas. Dans Noir et Blanc, des adresses de la sauvegarde suivent dès 0x30.
        bool trainer = false; for (uint o = 0x1C; o < 0x30; o += 4) trainer |= InRam(_m.U32(a + o));
        bool link = InRam(_m.U32(a + 0x10));
        return (link ? BattleKind.Link : trainer ? BattleKind.Trainer : BattleKind.Wild, _foes.TryGetValue(_m.U32(a), out var f) && !trainer && f.Count > 1);
    }
    BattleResult Result()
    {
        if (_setup == 0 || !InRam(_m.U32(_setup)) || !InRam(_m.U32(_setup - 4))) return BattleResult.None;
        if (_l.Gen == 4) return (_m.U32(_setup + 0xC) & 0xF) switch { 1 => BattleResult.Won, 2 or 3 => BattleResult.Lost, 4 => BattleResult.Caught, 5 => BattleResult.Ran, 6 => BattleResult.FoeFled, _ => BattleResult.None };
        // Vaut 1 (gagné) dès le début : n'est fiable qu'une fois le combat refermé.
        uint v = _m.U32(_setup + _l.Result); if (_inBattle && v == 1) return BattleResult.None;
        return v switch { 0 or 2 => BattleResult.Lost, 1 => BattleResult.Won, 3 => BattleResult.Ran, 4 => BattleResult.FoeFled, 5 => BattleResult.Caught, _ => BattleResult.None };
    }

    // ---- Position ------------------------------------------------------------------------------------

    bool IsPlayerObject(uint a)
    {
        var b = _m.Bytes(a, 0x7C); if (b == null || (b[0] & 1) == 0 || W(b, 8) != 0xFF) return false;
        int x = (int)W(b, 0x64), z = (int)W(b, 0x6C), fx = (int)W(b, 0x70), fz = (int)W(b, 0x78);
        return x is >= 0 and < 2048 && z is >= 0 and < 2048 && x + z > 0 && Math.Abs(fx - (x * 65536 + 0x8000)) <= 0x10000 && Math.Abs(fz - (z * 65536 + 0x8000)) <= 0x10000 && W(b, 0x28) < 4;
    }
    bool IsFieldSystem(uint fs)
    {
        uint proc = _m.U32(fs), save = _m.U32(fs + 0xC); if (!InRam(proc) || !InRam(save)) return false;
        uint a = _m.U32(proc), b = _m.U32(proc + 4); return (a == 0 || InRam(a)) && (b == 0 || InRam(b)) && (a | b) != 0;
    }
    (int X, int Y, int Z, int Zone, int Angle) _workNow;
    bool ReadWork(uint a, out (int X, int Y, int Z, int Zone, int Angle) p)
    {
        p = default; var b = _m.Bytes(a, 0x1C); if (b == null) return false;
        p = ((int)W(b, 4), (int)W(b, 8), (int)W(b, 12), (int)W(b, 0), (int)W(b, 0x18) & 0xFFFF);
        return p.Zone >= 0 && p.Zone < Math.Max(_zoneCount, 700) && p.X is >= 0 and < 0x8000000 && p.Z is >= 0 and < 0x8000000;
    }
    bool IsPlayerWork(uint a) => ReadWork(a, out var p) && p.X >= 0x8000 && p.Z >= 0x8000 /* centre de la première case */ && (_m.Bytes(a + 0x20, 8) ?? []).AsSpan().SequenceEqual(_name);
    /// <summary>Carte affichée : la fiche contient la position du joueur, un pointeur vers l'original, puis une seconde copie.</summary>
    bool IsGen5Field(uint a, int slack = 0)
    {
        var b = _m.Bytes(a, 0x1C); if (b == null || !InRam(W(b, 12))) return false;
        var o = _m.Bytes(W(b, 12), 12); if (o == null || W(o, 0) == 0) return false;
        for (int i = 0; i < 12; i += 4) if (Math.Abs((long)(int)W(o, i) - (int)W(b, i)) > slack || Math.Abs((long)(int)W(o, i) - (int)W(b, 16 + i)) > slack) return false;
        return true;
    }

    void ReadPosition()
    {
        int zone; float x, z; Facing f; bool field;
        if (_l.Gen == 4)
        {
            zone = (int)_m.U32(Base + (uint)_l.Location);
            if (_object != 0 && !IsPlayerObject(_object)) _object = 0;
            if (_field != 0 && !IsFieldSystem(_field)) _field = 0;
            if (_object == 0) { _overworld = false; return; }
            var b = _m.Bytes(_object, 0x7C)!; x = (int)W(b, 0x70) / 65536f - 0.5f; z = (int)W(b, 0x78) / 65536f - 0.5f; _worldY = (int)W(b, 0x74) / 4096f;
            f = W(b, 0x28) switch { 0 => Facing.Up, 1 => Facing.Down, 2 => Facing.Left, _ => Facing.Right };
            uint proc = _field == 0 ? 0 : _m.U32(_field); field = proc != 0 && _m.U32(proc) != 0 && _m.U32(proc + 4) == 0;
        }
        else
        {
            if (_work != 0 && !ReadWork(_work, out _workNow)) _work = 0;
            if (_frame % 30 == 0 && _work != 0 && !IsPlayerWork(_work)) _work = 0;
            if (_work == 0) { _overworld = false; return; }
            if (_field != 0 && !IsGen5Field(_field, 0x30000)) _field = 0; // pendant un pas, les copies se suivent à une image près
            zone = _workNow.Zone; x = _workNow.X / 65536f - 0.5f; z = _workNow.Z / 65536f - 0.5f; _worldY = _workNow.Y / 4096f; field = _field != 0;
            f = ((_workNow.Angle + 0x2000) >> 14 & 3) switch { 0 => Facing.Up, 1 => Facing.Left, 2 => Facing.Down, _ => Facing.Right };
        }
        bool moving = MathF.Abs(x - MathF.Round(x)) > 0.01f || MathF.Abs(z - MathF.Round(z)) > 0.01f || _pos is { } o && o.MapId == zone && (o.X != x || o.Y != z);
        var (matrix, place) = ZoneInfo(zone);
        if (_pos == null || _pos.MapId != zone || _pos.ZoneId != place) _pos = new(_l.World, matrix, zone, x, z, f, moving, place, GameData.Location(_l.Gen, place, _l.Alt));
        else if (_pos.X != x || _pos.Y != z || _pos.Facing != f || _pos.Moving != moving) _pos = _pos with { X = x, Y = z, Facing = f, Moving = moving };
        _overworld = field && !_inBattle;
        if (_camera != 0) { _cam = ReadCamera(_camera); if (_cam == null) _camera = 0; }
        Delay();
    }

    (int Matrix, int Place) ZoneInfo(int zone)
    {
        if (_l.Gen == 5)
            return _zoneHeaders != null && zone < _zoneCount ? (BitConverter.ToUInt16(_zoneHeaders, zone * 48 + 4), _zoneHeaders[zone * 48 + 26]) : (-1 - zone, zone);
        if (_zones == 0) return (-1 - zone, 0);
        uint e = _zones + (uint)zone * 24; return _l.Alt ? (_m.U16(e + 4), _m.U8(e + 18)) : (_m.U16(e + 2), _m.U8(e + 18));
    }

    /// <summary>Table des zones (24 octets chacune), reconnue par les noms de lieux de zones célèbres.</summary>
    void FindZoneTable(ReadOnlySpan<int> w, int lim, uint start)
    {
        if (start >= Ram + 0x200000) return;
        var b = MemoryMarshal.AsBytes(w);
        for (int i = 0; i < lim * 4; i += 2)
        {
            if (_l.Alt) { if (b[i] != 138 || i + 24 >= b.Length || b[i + 24] != 139) continue; }
            else if (b[i] != 6) continue;
            uint t = start + (uint)i - 18 - (_l.Alt ? 49u : 3u) * 24; if (t < Ram) continue;
            if (_l.Alt ? Enumerable.Range(0, 11).All(k => _m.U8(t + (uint)(49 + k) * 24 + 18) == 138 + k)
                : _m.U8(t + 33 * 24 + 18) == 7 && _m.U8(t + 45 * 24 + 18) == 8 && _m.U8(t + 65 * 24 + 18) == 9 && _m.U8(t + 342 * 24 + 18) == 16 && _m.U8(t + 343 * 24 + 18) == 17 && _m.U8(t + 341 * 24 + 18) != 16) { _zones = t; return; }
        }
    }

    /// <summary>
    /// Ces jeux affichent une image sur deux, à cadence fixe, deux images après le calcul ; mais le calcul, lui, finit parfois une image plus tôt.
    /// On rejoue donc les caméras à la cadence de l'écran, sinon l'autre joueur tremble pendant la marche.
    /// </summary>
    void Delay()
    {
        var now = (_cam, _worldY);
        if (now != _raw)
        {
            int beat = (int)(_frame & 1);
            if (_rawAt == _frame - 1) { _beat = beat ^ 1; _sameBeat = 0; } // deux calculs d'affilée : le premier était à l'heure
            else if (beat == _beat) _sameBeat = 0; else if (++_sameBeat >= 4 || _frame - _rawAt > 8) { _beat = beat; _sameBeat = 0; }
            long at = _frame + 2; if ((at & 1) != _beat) at++;
            _coming.Enqueue((_cam, _worldY, at)); _raw = now; _rawAt = _frame;
        }
        while (_coming.TryPeek(out var n) && n.At <= _frame) { _shown = (n.Cam, n.Y); _coming.Dequeue(); }
    }

    // ---- Projection ------------------------------------------------------------------------------------

    /// <summary>Caméra du jeu : sinus et cosinus du demi-angle, proportions, …, position, haut (0,1,0), cible.</summary>
    Camera? ReadCamera(uint a)
    {
        var b = _m.Bytes(a, 0x48); if (b == null) return null;
        long s = (int)W(b, 0), c = (int)W(b, 4); if (s <= 0 || c <= 0 || Math.Abs(s * s + c * c - 4096L * 4096) > 40000 || W(b, 8) != 0x1555) return null;
        // Même contenu dans les deux générations, à un mot près et dans un ordre différent.
        int cam, tgt, up; if (_l.Gen == 4) { cam = 0x14; tgt = 0x20; up = 0x2C; } else { cam = 0x1C; up = 0x28; tgt = 0x34; }
        if (W(b, up) != 0 || W(b, up + 4) != 0x1000 || W(b, up + 8) != 0) return null;
        float F(int o) => (int)W(b, o) / 4096f;
        var k = new Camera(s / (float)c, 4 / 3f, F(cam), F(cam + 4), F(cam + 8), F(tgt), F(tgt + 4), F(tgt + 8));
        if (_pos is not { } p || MathF.Abs(k.Tx / 16 - p.X) > 12 || MathF.Abs(k.Tz / 16 - p.Y) > 12 || k.Py <= k.Ty) return null;
        return k;
    }

    internal static bool Project(in Camera c, float x, float y, float z, out float sx, out float sy)
    {
        sx = sy = 0; float fx = c.Tx - c.Px, fy = c.Ty - c.Py, fz = c.Tz - c.Pz, l = MathF.Sqrt(fx * fx + fy * fy + fz * fz); if (l < 1) return false; fx /= l; fy /= l; fz /= l;
        float rx = -fz, rz = fx, rl = MathF.Sqrt(rx * rx + rz * rz); if (rl < 1e-4f) return false; rx /= rl; rz /= rl; // droite = avant × haut
        float ux = -rz * fy, uy = rz * fx - rx * fz, uz = rx * fy;
        float dx = x - c.Px, dy = y - c.Py, dz = z - c.Pz, depth = dx * fx + dy * fy + dz * fz; if (depth < 1) return false;
        sx = 128 + (dx * rx + dz * rz) / (depth * c.Tan * c.Aspect) * 128; sy = 96 - (dx * ux + dy * uy + dz * uz) / (depth * c.Tan) * 96; return true;
    }

    /// <summary>Les personnages sont dessinés légèrement devant leur point d'ancrage.</summary>
    float FeetOffset => _l.Gen == 4 ? 4 : 1; // mesuré sur Platine et Noir 2

    public bool TryProject(MapPosition o, int w, int h, out float x, out float y)
    {
        x = y = 0; if (!_overworld || _pos is not { } p || _shown is not { Cam: { } c } seen || o.World != p.World) return false;
        if (o.MapId != p.MapId && (o.MapGroup != p.MapGroup || !_openMatrices.Contains(p.MapGroup))) return false;
        if (!Project(c, (o.X + 0.5f) * 16, seen.Y, (o.Y + 0.5f) * 16, out var sx, out var sy)) return false;
        x = sx - w / 2f; y = sy + FeetOffset - h;
        return x > -w && x < 256 && y > -h && y + h <= 192 + 2; // ne jamais déborder sur l'écran tactile
    }

    public SpriteImage? CaptureAvatar() => null;

    public bool TryFaint(uint key)
    {
        if (_inBattle || _main == 0 || _party.Count(p => p.Hp > 0 && !p.Egg && p.Key != key) == 0) return false; // une équipe entière à zéro bloquerait le jeu
        if (_party.FirstOrDefault(p => p.Key == key) is not { Egg: false } mon) return false; if (mon.Hp == 0) return true;
        if (!WriteFaint(key)) (_faintKey, _faintTries) = (key, _numbers != null ? 900 : 60);
        return true;
    }
    uint _faintKey; int _faintTries;
    /// <summary>Le jeu déchiffre l'équipe un bref instant, une image sur deux : on n'écrit que sur des données stables, donc parfois à l'image suivante.</summary>
    bool WriteFaint(uint key)
    {
        for (uint i = 0; i < 6; i++)
        {
            uint a = _main + 8 + i * (uint)_monSize; if (_m.U32(a) != key) continue;
            return _m.Bytes(a, _monSize) is { } raw && MonCodec.ReadDs(raw, _l.Gen, _l.Alt, _numbers) is { Egg: false } && _m.W16(a + 0x8E, MonCodec.HpKey(key));
        }
        return false;
    }
}
