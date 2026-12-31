using System.Buffers.Binary;
using PKHeX.Core;

namespace PokeCoop.Bank;

/// <summary>Ce qu'il faut de la cartouche de Radical Red pour nommer les Pokémon. Sans elle, une sauvegarde de ce jeu reste en lecture seule.</summary>
sealed class RadicalRedRom
{
    const int SpeciesCount = 1375, MoveCount = 1004;
    readonly byte[] _names, _stats, _dex, _experience, _moves, _abilities, _items;

    RadicalRedRom(FileStream f)
    {
        byte[] At(long offset, int count) { var b = new byte[count]; f.Position = offset; f.ReadExactly(b); return b; }
        _names = At(0x144, 4); _names = At(BinaryPrimitives.ReadUInt32LittleEndian(_names) - 0x08000000L, 11 * SpeciesCount);
        _stats = At(0x17B98EC, 28 * SpeciesCount); _dex = At(0x18218F0, 2 * (SpeciesCount - 1)); _experience = At(0x115514C, 6 * 1024);
        _moves = At(0x10EEEDC, 17 * MoveCount); _abilities = At(0x10E32C0, 17 * 256); _items = At(0x13C0000, 44 * 760);
    }

    /// <summary>Null si ce n'est pas la révision connue. Les pointeurs des boîtes sont ceux du code qui lit la sauvegarde.</summary>
    public static RadicalRedRom? Open(string? path)
    {
        if (path == null || !File.Exists(path)) return null;
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (f.Length != 1 << 25) return null;
            var word = new byte[4];
            foreach (var (at, want) in new[]
            {
                (0xAC, 0x45525042u), (0x1BC, 0x097B98ECu), (0x1C0, 0x090E32C0u), (0x1C8, 0x093C0000u),
                (0x1148930, 0x02029318u), (0x114897C, 0x0203CB44u), (0x1148988, 0x02027434u), (0x1148990, 0x02024638u)
            })
            {
                f.Position = at; f.ReadExactly(word);
                if (BinaryPrimitives.ReadUInt32LittleEndian(word) != want) return null;
            }
            return new(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static string Text(byte[] table, int size, int i) => i >= 0 && (i + 1) * size <= table.Length ? RadicalRedMon.Text(table.AsSpan(i * size, size)) : $"#{i}";
    ReadOnlySpan<byte> Stats(int species) => _stats.AsSpan(28 * species, 28);
    static int Type(int raw) => raw switch { < 9 => raw, >= 10 and <= 17 => raw - 1, 23 => 17, _ => -1 };

    public MonCard Describe(ReadOnlySpan<byte> mon)
    {
        var box = RadicalRedMon.Compress(mon); int species = RadicalRedMon.Species(box); var stats = Stats(species);
        uint pid = BinaryPrimitives.ReadUInt32LittleEndian(box), exp = BinaryPrimitives.ReadUInt32LittleEndian(box.AsSpan(0x20)), iv = BinaryPrimitives.ReadUInt32LittleEndian(box.AsSpan(0x36));
        int curve = Math.Min(stats[19], (byte)5), level = 1;
        while (level < 100 && BinaryPrimitives.ReadUInt32LittleEndian(_experience.AsSpan(1024 * curve + 4 * (level + 1))) <= exp) level++;
        int hidden = stats[26], ability = (iv & 1u << 31) != 0 && hidden != 0 ? hidden : (pid & 1) != 0 && stats[23] != 0 ? stats[23] : stats[22];
        ushort dex = species > 0 ? BinaryPrimitives.ReadUInt16LittleEndian(_dex.AsSpan(2 * (species - 1))) : (ushort)0;
        return new(dex, Text(_names, 11, species), level, [.. new[] { Type(stats[6]), Type(stats[7]) }.Distinct()], Text(_abilities, 17, ability),
            [.. RadicalRedMon.Moves(box).Where(m => m != 0).Select(m => Text(_moves, 17, m))],
            RadicalRedMon.Item(box) is > 0 and var item ? Text(_items, 44, item) : "",
            stats[16] switch { 0 => MonGender.Male, 254 => MonGender.Female, 255 => MonGender.Genderless, var ratio => ratio > (pid & 255) ? MonGender.Female : MonGender.Male });
    }

    public static bool Plausible(ReadOnlySpan<byte> box) => RadicalRedMon.Species(box) is > 0 and < SpeciesCount && RadicalRedMon.Item(box) < 760
        && RadicalRedMon.Moves(box).All(m => m < MoveCount) && (box[0x13] & 1) == 0;
}

/// <summary>Description gardée avec le Pokémon : la banque s'affiche sans la cartouche. Noms anglais, ceux du jeu.</summary>
internal sealed record MonCard(ushort Dex, string Species, int Level, int[] Types, string Ability, string[] Moves, string Item, MonGender Gender);

/// <summary>Pokémon de Radical Red : 100 octets non chiffrés dans l'équipe, 58 dans les boîtes (struct CompressedPokemon de CFRU).</summary>
static class RadicalRedMon
{
    public const string Format = "RR3";
    public const int BoxSize = 58, PartySize = 100;

    public static string Text(ReadOnlySpan<byte> b) => StringConverter3.GetString(b, (int)LanguageID.English);
    public static int Species(ReadOnlySpan<byte> box) => BinaryPrimitives.ReadUInt16LittleEndian(box[0x1C..]);
    public static int Item(ReadOnlySpan<byte> box) => BinaryPrimitives.ReadUInt16LittleEndian(box[0x1E..]);
    public static bool IsEgg(ReadOnlySpan<byte> mon) => (Compress(mon)[0x39] & 0x40) != 0;
    public static int[] Moves(ReadOnlySpan<byte> box)
    {
        ulong bits = BinaryPrimitives.ReadUInt32LittleEndian(box[0x27..]) | (ulong)box[0x2B] << 32;
        return [.. Enumerable.Range(0, 4).Select(i => (int)(bits >> 10 * i) & 1023)];
    }

    /// <summary>CreateCompressedMonFromBoxMon : ce que le jeu fait en déposant un Pokémon au PC.</summary>
    public static byte[] Compress(ReadOnlySpan<byte> mon)
    {
        if (mon.Length == BoxSize) return mon.ToArray();
        if (mon.Length != PartySize) throw new BankException("Pokémon de Radical Red illisible.");
        var b = new byte[BoxSize];
        mon[..0x1C].CopyTo(b); mon.Slice(0x20, 11).CopyTo(b.AsSpan(0x1C));
        ulong bits = 0;
        for (int i = 0; i < 4; i++) bits |= (ulong)(BinaryPrimitives.ReadUInt16LittleEndian(mon[(0x2C + 2 * i)..]) & 1023) << 10 * i;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x27), (uint)bits); b[0x2B] = (byte)(bits >> 32);
        mon.Slice(0x38, 6).CopyTo(b.AsSpan(0x2C)); mon.Slice(0x44, 8).CopyTo(b.AsSpan(0x32));
        return b;
    }

    static readonly GameStrings Fr = Mons.Strings("fr"), En = Mons.Strings("en");
    static string Translate(string name, IReadOnlyList<string> en, IReadOnlyList<string> fr)
    {
        for (int i = 1; i < en.Count && i < fr.Count; i++) if (en[i].Length > 0 && string.Equals(en[i], name, StringComparison.OrdinalIgnoreCase)) return fr[i];
        return name;
    }

    public static BankMon Describe(Entry e)
    {
        var b = Compress(e.Raw); var card = e.Card ?? new((ushort)0, $"#{Species(b)}", 0, [], "", [], "", MonGender.Genderless);
        uint pid = BinaryPrimitives.ReadUInt32LittleEndian(b), id = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4)), iv = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(0x36)), xor = pid ^ id;
        int Iv(int i) => (int)(iv >> 5 * i) & 31;
        return new(card.Dex, card.Dex > 0 && card.Dex < Fr.Species.Count ? Fr.Species[card.Dex] : card.Species, Text(b.AsSpan(8, 10)), card.Level, card.Gender,
            (xor >> 16 ^ xor & 0xFFFF) < 8, IsEgg(b), Item(b), Translate(card.Item, En.Item, Fr.Item), [.. card.Types.Where(t => t >= 0 && t < Fr.types.Length).Select(t => Fr.types[t])],
            Translate(card.Ability, En.Ability, Fr.Ability), Fr.Natures[(int)(pid % 25)],
            [Iv(0), Iv(1), Iv(2), Iv(4), Iv(5), Iv(3)], [b[0x2C], b[0x2D], b[0x2E], b[0x30], b[0x31], b[0x2F]],
            [.. card.Moves.Select(m => Translate(m, En.Move, Fr.Move))], "Radical Red", 3, Format, [.. e.Raw], e.Origin);
    }

    public static string Showdown(BankMon m)
    {
        static string Back(string name, IReadOnlyList<string> fr, IReadOnlyList<string> en) => Translate(name, fr, en);
        string species = m.Species > 0 && m.Species < En.Species.Count ? En.Species[m.Species] : m.SpeciesName;
        string[] stats = ["HP", "Atk", "Def", "SpA", "SpD", "Spe"];
        string Spread(IReadOnlyList<int> v, int usual) => string.Join(" / ", v.Select((x, i) => (x, i)).Where(p => p.x != usual).Select(p => $"{p.x} {stats[p.i]}"));
        var l = new List<string> { m.Nickname.Length > 0 && !m.Nickname.Equals(species, StringComparison.OrdinalIgnoreCase) ? $"{m.Nickname} ({species})" : species };
        if (m.HeldItem > 0) l[0] += " @ " + Back(m.HeldItemName, Fr.Item, En.Item);
        l.Add("Ability: " + Back(m.Ability, Fr.Ability, En.Ability)); l.Add($"Level: {m.Level}"); if (m.Shiny) l.Add("Shiny: Yes");
        if (Spread(m.EVs, 0) is { Length: > 0 } evs) l.Add("EVs: " + evs);
        l.Add(Back(m.Nature, Fr.Natures, En.Natures) + " Nature"); if (Spread(m.IVs, 31) is { Length: > 0 } ivs) l.Add("IVs: " + ivs);
        l.AddRange(m.Moves.Select(x => "- " + Back(x, Fr.Move, En.Move)));
        return string.Join(Environment.NewLine, l);
    }
}

/// <summary>
/// Sauvegarde de Radical Red. CFRU remplit chaque secteur (0xFF0 octets utiles au lieu de 0xF80) et y ajoute ses propres données.
/// Une écriture ne change que les cases déplacées et les sommes de contrôle de leurs secteurs ; tout le reste est rendu à l'identique.
/// </summary>
sealed class RadicalRedSave
{
    public const int BoxCount = 25, SlotCount = 30;
    const int Sector = 0x1000, Full = 0xFF0;
    const uint Block1 = 0x0202552C, Block2 = 0x02024588, Storage = 0x02029314, Extra = 0x0203B174;
    static readonly int[] Sizes = [0xF24, Full, Full, Full, 0xD98, Full, Full, Full, Full, Full, Full, Full, Full, 0x450];

    readonly byte[] _data;
    readonly int[] _sectors;   // place de chaque morceau dans le fichier
    public RadicalRedRom Rom { get; }

    RadicalRedSave(byte[] data, int[] sectors, RadicalRedRom rom) { _data = data; _sectors = sectors; Rom = rom; }

    static uint Sum(ReadOnlySpan<byte> d) { uint s = 0; for (int i = 0; i + 4 <= d.Length; i += 4) s += BinaryPrimitives.ReadUInt32LittleEndian(d[i..]); return (ushort)(s + (s >> 16)); }

    /// <summary>La partie la plus récente, ou null si aucune des deux n'est entière.</summary>
    public static RadicalRedSave? Read(byte[] data, RadicalRedRom rom)
    {
        if (data.Length < 32 * Sector) return null;
        (int[] Sectors, uint Counter)? best = null;
        for (int slot = 0; slot < 2; slot++)
        {
            var at = new int[14]; uint seen = 0, counter = 0;
            for (int i = 0; i < 14; i++)
            {
                int start = (slot * 14 + i) * Sector; var s = data.AsSpan(start, Sector); int id = BinaryPrimitives.ReadUInt16LittleEndian(s[0xFF4..]);
                if (id >= 14 || BinaryPrimitives.ReadUInt32LittleEndian(s[0xFF8..]) != 0x08012025 || BinaryPrimitives.ReadUInt16LittleEndian(s[0xFF6..]) != Sum(s[..Sizes[id]])) continue;
                at[id] = start; seen |= 1u << id; counter = BinaryPrimitives.ReadUInt32LittleEndian(s[0xFFC..]);
            }
            if (seen == 0x3FFF && (best is not { } b || (int)(counter - b.Counter) > 0)) best = (at, counter);
        }
        return best is { } r ? new(data, r.Sectors, rom) : null;
    }

    /// <summary>Place dans le fichier d'une adresse que le jeu donne à ces données en mémoire. Un Pokémon peut être à cheval sur deux secteurs.</summary>
    int Place(uint address)
    {
        if (address >= Block2 && address < Block2 + Sizes[0]) return _sectors[0] + (int)(address - Block2);
        if (address >= Block1 && address < Block1 + 3 * Full + Sizes[4]) { int o = (int)(address - Block1); return _sectors[1 + o / Full] + o % Full; }
        if (address >= Storage && address < Storage + 8 * Full + Sizes[13]) { int o = (int)(address - Storage); return _sectors[5 + o / Full] + o % Full; }
        if (address >= Extra && address < Extra + 0xEC4 + 2 * Full)
        {
            int o = (int)(address - Extra);
            foreach (int id in (int[])[0, 4, 13]) { int size = Full - Sizes[id]; if (o < size) return _sectors[id] + Sizes[id] + o; o -= size; }
            return 30 * Sector + o + (o >= Full ? Sector - Full : 0);
        }
        throw new ArgumentOutOfRangeException(nameof(address));
    }

    byte[] Bytes(uint address, int count) { var b = new byte[count]; for (int i = 0; i < count; i++) b[i] = _data[Place(address + (uint)i)]; return b; }

    static uint BoxAddress(int box, int slot) => (uint)(box * RadicalRedMon.BoxSize * SlotCount + slot * RadicalRedMon.BoxSize) + box switch
    {
        < 19 => Storage + 4,
        < 22 => 0x0203CB44 - 19u * SlotCount * RadicalRedMon.BoxSize,
        < 24 => 0x02027434 - 22u * SlotCount * RadicalRedMon.BoxSize,
        _ => 0x02024638 - 24u * SlotCount * RadicalRedMon.BoxSize
    };
    static uint PartyAddress(int slot) => Block1 + 0x38 + (uint)slot * RadicalRedMon.PartySize;

    public string TrainerName => RadicalRedMon.Text(Bytes(Block2, 7));
    public TimeSpan PlayTime { get { var t = Bytes(Block2 + 14, 4); return new(BinaryPrimitives.ReadUInt16LittleEndian(t), t[2], t[3]); } }
    public int PartyCount => _data[Place(Block1 + 0x34)];
    public string BoxName(int box) => RadicalRedMon.Text(Bytes((uint)(Storage + 0x8344 + 9 * (box < 14 ? box : 13 - box)), 9));

    Entry? Entry(byte[] raw, string? origin) => RadicalRedMon.Species(RadicalRedMon.Compress(raw)) == 0 ? null
        : new(RadicalRedMon.Format, raw, origin) { Card = RadicalRedRom.Plausible(RadicalRedMon.Compress(raw)) ? Rom.Describe(raw) : null };
    public Entry? Box(int box, int slot, string? origin) => Entry(Bytes(BoxAddress(box, slot), RadicalRedMon.BoxSize), origin);
    public Entry? Party(int slot, string? origin) => Entry(Bytes(PartyAddress(slot), RadicalRedMon.PartySize), origin);

    /// <summary>Une seule case illisible suffit à refuser l'écriture : on ne sait pas ce qu'elle contient.</summary>
    public string? Problem()
    {
        if (PartyCount > 6) return "Données de l'équipe illisibles.";
        for (int i = 0; i < PartyCount; i++) if (Party(i, null) is not { Card: not null }) return "Données de l'équipe illisibles.";
        for (int b = 0; b < BoxCount; b++) for (int s = 0; s < SlotCount; s++) if (Box(b, s, null) is { Card: null }) return $"La boîte {b + 1} contient un Pokémon illisible.";
        return null;
    }

    public byte[] Build(IReadOnlyDictionary<int, (Entry?[] Before, Entry?[] After)> changes)
    {
        var o = new RadicalRedSave([.. _data], _sectors, Rom); var expected = new Dictionary<uint, byte[]>();
        void Put(uint address, byte[] b) { for (int i = 0; i < b.Length; i++) o._data[Place(address + (uint)i)] = b[i]; expected[address] = b; }
        foreach (var (box, (before, after)) in changes)
        {
            if (box == SlotRef.PartyBox)
            {
                for (int i = 0; i < 6; i++) if (!ReferenceEquals(before[i], after[i])) Put(PartyAddress(i), after[i]?.Raw ?? new byte[RadicalRedMon.PartySize]);
                Put(Block1 + 0x34, [(byte)after.Count(e => e is not null)]);
            }
            else for (int i = 0; i < after.Length; i++)
                if (!ReferenceEquals(before[i], after[i])) Put(BoxAddress(box, i), after[i] is { } e ? RadicalRedMon.Compress(e.Raw) : new byte[RadicalRedMon.BoxSize]);
        }
        for (int id = 0; id < 14; id++) BinaryPrimitives.WriteUInt16LittleEndian(o._data.AsSpan(_sectors[id] + 0xFF6), (ushort)Sum(o._data.AsSpan(_sectors[id], Sizes[id])));

        var check = Read([.. o._data], Rom);
        if (check is null || !check._sectors.SequenceEqual(_sectors) || check.Problem() != null || expected.Any(p => !check.Bytes(p.Key, p.Value.Length).AsSpan().SequenceEqual(p.Value)))
            throw new BankException("Écriture refusée : la sauvegarde produite ne se relit pas correctement.");
        return o._data;
    }
}
