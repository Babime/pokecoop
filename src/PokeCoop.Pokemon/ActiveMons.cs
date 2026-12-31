using System.Buffers.Binary;
using System.Runtime.InteropServices;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon;

/// <summary>
/// Fiches des Pokémon sur le terrain, générations 3 et 4 : jusqu'à quatre, côte à côte. Un Pokémon n'est retenu que si sa personnalité
/// est dans notre équipe ou dans celle d'en face : une fiche d'un combat passé, ou celle d'un allié, ne compte pas.
/// </summary>
sealed record ActiveSheet(int Stride, int Types, int Hp, int Max, int Pid)
{
    public static readonly ActiveSheet Gen3 = new(0x58, 0x21, 0x28, 0x2C, 0x48), Gen4 = new(0xC0, 0x24, 0x4C, 0x50, 0x68);
    static ushort H(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    public uint Key(ReadOnlySpan<byte> s) => BinaryPrimitives.ReadUInt32LittleEndian(s[Pid..]);
    public bool Is(ReadOnlySpan<byte> s, PartyMon p) => Key(s) == p.Key && H(s, Max) == p.MaxHp && H(s, Hp) <= H(s, Max) && H(s, 0) != 0;
    /// <summary>Faux si plus aucune fiche ne correspond au combat.</summary>
    public bool Read(ReadOnlySpan<byte> all, int count, IReadOnlyList<PartyMon> party, IReadOnlyList<PartyMon> others, Func<ushort, (ushort Dex, string Name)> species, List<Active> mine, List<Active> foes)
    {
        bool known = false;
        for (int i = 0; i < count; i++)
        {
            var s = all.Slice(i * Stride, Stride); uint key = Key(s); if (key == 0) continue;
            var own = party.FirstOrDefault(p => p.Key == key); var foe = own == null ? others.FirstOrDefault(p => p.Key == key) : null; if ((own ?? foe) is not { } p) continue;
            known = true; if (H(s, Hp) == 0) continue;
            int a = GameData.TypeFromGen3(s[Types]), b = GameData.TypeFromGen3(s[Types + 1]);
            var (dex, name) = species(H(s, 0)); (own != null ? mine : foes).Add(new(name, a == b ? [a] : [a, b], [H(s, 0xC), H(s, 0xE), H(s, 0x10), H(s, 0x12)], p.IVs, dex));
        }
        return known;
    }
}

/// <summary>Terrain d'un combat DS. Rien n'est à une adresse fixe : la recherche profite du parcours de la mémoire du suivi, et s'arrête dès que tout est trouvé.</summary>
/// <param name="modern">Noir 2 agrandi : dix-huit types et plus d'espèces.</param>
sealed class DsActive(IGameMemory m, int gen, bool modern = false)
{
    const int Order = 0x1C; // génération 5 : par camp, six fiches dans l'ordre actuel de l'équipe, puis leur nombre
    static readonly int MonSize = MonCodec.Gen5Size;
    uint _at, _sheet; bool _chart;
    readonly List<Active> _mine = [], _foes = [];
    public bool Searching => _at == 0 || !_chart;
    public void Reset() => _at = _sheet = 0;

    static int Next(ReadOnlySpan<int> w, int from, int lim, uint v) { if (from >= lim) return -1; int k = w[from..lim].IndexOf((int)v); return k < 0 ? -1 : k + from; }
    static bool InRam(uint a) => a is >= 0x02000000 and < 0x02400000 && (a & 3) == 0;

    /// <summary>Regarde un bloc de mémoire. lim : mots à examiner, le reste chevauche le bloc suivant.</summary>
    /// <param name="teams">Adresses des équipes engagées (génération 5).</param>
    public void Look(ReadOnlySpan<int> w, int lim, uint start, IReadOnlyList<PartyMon> party, IReadOnlyList<PartyMon> others, IReadOnlyList<uint> teams)
    {
        if (!_chart) FindChart(MemoryMarshal.AsBytes(w), start);
        if (_at != 0) return;
        if (gen == 4)
        {
            foreach (var p in party)
                for (int i = Next(w, 0, lim, p.Key); i >= 0; i = Next(w, i + 1, lim, p.Key))
                {
                    uint s = start + (uint)i * 4 - (uint)ActiveSheet.Gen4.Pid; if (!Fits(s, p)) continue;
                    foreach (uint side in (ReadOnlySpan<uint>)[0, 2]) { uint first = s - side * 0xC0; if (others.Any(o => Fits(first + 0xC0, o))) { _at = first; return; } }
                }
            return;
        }
        if (_sheet != 0 && !IsSheet(_sheet, teams)) _sheet = 0;
        if (_sheet == 0)
            foreach (uint t in teams)
                for (int i = Next(w, 0, lim, t + 8); i >= 0 && _sheet == 0; i = Next(w, i + 1, lim, t + 8)) if (IsSheet(start + (uint)i * 4, teams)) _sheet = start + (uint)i * 4;
        if (_sheet == 0) return;
        for (int i = Next(w, 0, lim, _sheet); i >= 0; i = Next(w, i + 1, lim, _sheet))
            for (uint k = 0; k < 6; k++) if (Side(start + (uint)i * 4 - k * 4, teams) > 0) { _at = start + (uint)i * 4 - k * 4; return; }
    }
    void FindChart(ReadOnlySpan<byte> b, uint start)
    {
        var square = modern ? TypeChart.ModernSquare : TypeChart.Square; var first = gen == 4 ? TypeChart.ListStart : square.AsSpan(0, modern ? TypeChart.ModernCount : TypeChart.Count);
        for (int at = 0; b[at..].IndexOf(first) is >= 0 and var k; at += k + 1)
            if (m.Bytes(start + (uint)(at + k), gen == 4 ? TypeChart.ListSize : square.Length) is { } t && (gen == 4 ? TypeChart.IsList(t) : t.AsSpan().SequenceEqual(square))) { _chart = true; return; }
    }
    bool Fits(uint sheet, PartyMon p) => InRam(sheet) && m.Bytes(sheet, 0xC0) is { } b && ActiveSheet.Gen4.Is(b, p);

    /// <summary>Fiche de combat de la génération 5 : adresse du Pokémon dans son équipe, espèce, PV maximum, PV.</summary>
    bool IsSheet(uint s, IReadOnlyList<uint> teams)
    {
        if (!InRam(s) || m.Bytes(s, 0x1C) is not { } b) return false; uint mon = BitConverter.ToUInt32(b, 0);
        return teams.Any(t => mon >= t + 8 && mon < t + 8 + 6 * MonSize && (mon - t - 8) % MonSize == 0) && BitConverter.ToUInt16(b, 0xC) is > 0 and var species && species < (modern ? 1547 : 900)
            && BitConverter.ToUInt16(b, 0xE) is > 0 and <= 999 and var max && BitConverter.ToUInt16(b, 0x10) <= max && b[0x18] is > 0 and <= 100;
    }
    int Side(uint a, IReadOnlyList<uint> teams)
    {
        if (!InRam(a) || m.Bytes(a, Order) is not { } b || b[0x18] is 0 or > 6) return 0;
        for (int i = 0; i < b[0x18]; i++) if (!IsSheet(BitConverter.ToUInt32(b, i * 4), teams)) return 0;
        return b[0x18];
    }

    const byte Illusion = 149;
    /// <summary>L'allure prise par Illusion : le dernier Pokémon encore debout de l'équipe. Null s'il n'y en a pas d'autre.</summary>
    PartyMon? Disguise(uint side, int count, int self, IReadOnlyList<PartyMon> team)
    {
        for (int i = count - 1; i > self; i--) { uint s = m.U32(side + (uint)i * 4), key = m.U32(m.U32(s)); if (m.U16(s + 0x10) != 0 && team.FirstOrDefault(p => p.Key == key) is { } p) return p; }
        return null;
    }

    /// <param name="front">Pokémon de chaque camp sur le terrain (génération 5).</param>
    public (IReadOnlyList<Active> Mine, IReadOnlyList<Active> Foes) Read(IReadOnlyList<PartyMon> party, IReadOnlyList<PartyMon> others, IReadOnlyList<uint> teams, int front)
    {
        _mine.Clear(); _foes.Clear(); if (Searching) return (_mine, _foes);
        if (gen == 4) { if (m.Bytes(_at, 4 * 0xC0) is not { } b || !ActiveSheet.Gen4.Read(b, 4, party, others, s => (s, GameData.Species(s)), _mine, _foes)) Reset(); return (_mine, _foes); }
        if (Side(_at, teams) == 0) { Reset(); return (_mine, _foes); }
        for (int k = -3; k <= 3; k++)
        {
            uint a = (uint)(_at + k * Order); int count = Side(a, teams);
            for (int i = 0; i < Math.Min(front, count); i++)
            {
                uint s = m.U32(a + (uint)i * 4), mon = m.U32(s), key = m.U32(mon); if (m.U16(s + 0x10) == 0) continue;
                var own = party.FirstOrDefault(p => p.Key == key); if ((own ?? others.FirstOrDefault(p => p.Key == key)) is not { } p || m.U16(s + 0xC) != p.Species) continue; // transformé : ses attaques ne sont plus celles de l'équipe
                if (m.Bytes(mon, MonSize) is not { } raw || MonCodec.Moves(raw, out var ability) is not { } moves) continue;
                if (own == null && ability == Illusion && Disguise(a, count, i, others) is { } seen)
                {
                    // Le premier coup reçu lève l'illusion, mais pas une perte de PV due au poison : dans le doute, on ne dit rien.
                    if (m.U16(s + 0x10) != m.U16(s + 0xE)) continue; p = seen;
                }
                (own != null ? _mine : _foes).Add(new(p.SpeciesName, GameData.TypeIds(p.Types), moves, p.IVs, p.NationalDex));
            }
        }
        return (_mine, _foes);
    }
}
