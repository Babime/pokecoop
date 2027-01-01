using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>
/// Fabrique, sur le PC du joueur et à partir de sa ROM de Noir 2, une copie de Noir 2 qui connaît les 1025 espèces, leurs formes et le type Fée.
/// Boundless Black 2 est fait sur la même ROM de Noir 2 : ses fichiers prolongent ceux du jeu sans changer les numéros existants. On reprend son code agrandi
/// et ses fichiers de Pokémon ; les cartes, l'histoire, les dresseurs et les boutiques restent ceux de Noir 2, et le code de Boundless qui les concerne n'est pas repris.
/// Ce que Boundless ajoute est livré avec PokeCoop, avec l'accord de son auteur (<see cref="Noir2Paquet"/>). La ROM de Noir 2, elle, n'est jamais fournie : PokeCoop ne fait que la lire.
/// </summary>
public static class Noir2Etendu
{
    public const string Noir2Sha1 = "e51e6dfb8678a3d19dcd2a10691b96a569ca0abb", BoundlessSha1 = "991eeed0106c972e325f1da3c90b2760769712ff";

    /// <summary>Fichiers pris en entier dans Boundless. Tous les autres restent ceux de Noir 2.</summary>
    static readonly string[] Taken =
    [
        "a/0/0/4", "a/0/0/7", "a/1/6/5",                       // images de combat, icônes, empreintes
        "a/0/1/1",                                             // effets des attaques
        "a/0/2/4", "a/0/2/5", "a/2/2/8",                       // objets, leurs icônes, leur poche en combat
        "a/0/9/7", "a/1/7/6",                                  // Pokédex : recherche et lieux
        "a/0/8/2",                                             // icônes des types
        "a/0/4/7", "a/0/4/8",                                  // personnages de la carte : sans eux, une attaque récente arrête le jeu
        "swan_sound_data.sdat",                                // cris
    ];
    internal const string Evolutions = "a/0/1/9", Stats = "a/0/1/6", Learned = "a/0/1/8"; const string SystemText = "a/0/0/2", Encounters = Noir2Placement.Encounters, Zones = Noir2Placement.Zones;
    /// <summary>À augmenter dès que la copie fabriquée change : un monde commencé avec une autre version garde la sienne, elle ne peut plus être refaite.</summary>
    public const string Version = "1";
    /// <summary>Textes de Noir 2 à garder : introduction, lieux, dresseurs, plan, tournois, étoile Pokéwood… Boundless y ajoute les siens.</summary>
    static readonly int[] KeptTexts = [6, 15, 37, 54, 109, 368, 377, 381, 382, 383, 384, 393, 405, 407, 408, 409, 410, 411, 412, 485];
    const int SpeciesNames = 90, TrainerNames = 382, TrainerClasses = 383;

    /// <summary>Morceaux de code remis comme dans Noir 2 : (overlay, ou -1 pour le programme principal, début, fin exclue).</summary>
    static readonly (int Overlay, uint From, uint To)[] Restored =
    [
        (-1, 0x02017E54, 0x02017F00), (-1, 0x020185D0, 0x020186A0),                                    // difficulté choisie au départ
        (-1, 0x020308C0, 0x020308D0), (-1, 0x02092390, 0x02092800),                                    // équipes et musiques des dresseurs
        (12, 0x02154E00, 0x02154F80), (12, 0x0215BFAA, 0x0215C060), (12, 0x02162640, 0x02162880),      // Centres Pokémon, plan de la région, Métro de Combat
        (33, 0x0217B400, 0x0217C000),                                                                  // partenaires du Métro
        (36, 0x0218251C, 0x02182580), (36, 0x021C8C98, 0x021C91A0),                                    // clairières cachées
        (36, 0x021AC77C, 0x021AC900), (36, 0x021D0900, 0x021D0940), (36, 0x021D5100, 0x021D5200),      // boutiques
        (36, 0x021C98A8, 0x021C9900),                                                                  // tournois
        (167, 0x021A8E68, 0x021A8F30), (167, 0x021AEE0C, 0x021AF0CC), (167, 0x021AF68A, 0x021AF68E),   // expérience donnée à toute l'équipe et à la capture : PokeCoop a son propre partage
        (165, 0x021A2526, 0x021A252A),                                                                 // limite de niveau des Super Bonbons, PokeCoop a la sienne
        (186, 0x021AB000, 0x021AC400),                                                                 // badges de Johto
    ];
    /// <summary>Overlays gardés entiers : tournois, Tour Noire, plan, introduction, palmarès, enregistrements de combat.</summary>
    static readonly int[] KeptOverlays = [50, 55, 56, 127, 132, 134, 135, 144, 273, 294, 326];

    /// <summary>Limite de niveau selon les badges, pour les Super Bonbons et l'expérience. PokeCoop a déjà la sienne, au choix du joueur.</summary>
    const uint LevelCap = 0x022141F0;

    /// <summary>Met ces espèces, à ce niveau, dans toutes les hautes herbes, l'eau et la pêche d'un lieu. Pour essayer ; la vraie répartition viendra par-dessus.</summary>
    /// <param name="Species">Noms anglais tels que le jeu les écrit, suivis de « /2 » pour la forme 2.</param>
    public sealed record WildSwap(int Zone, int Level, IReadOnlyList<string> Species);

    /// <summary>Pourquoi cette ROM ne convient pas ; null si tout va bien. Lit le fichier en entier.</summary>
    public static string? Problem(string noir2) => File.Exists(noir2) && Hash(noir2) == Noir2Sha1 ? null : "Il faut la ROM d'origine de Pokémon Noir 2 en anglais (IREO, révision 0).";
    static string Hash(string path) { using var f = File.OpenRead(path); return Convert.ToHexString(SHA1.HashData(f)).ToLowerInvariant(); }

    /// <param name="Id">Numéro interne d'une espèce, à qui on impose un à trois talents et, si la liste n'est pas vide, ses seules attaques. Pour essayer.</param>
    public sealed record Trial(int Id, IReadOnlyList<int> Abilities, IReadOnlyList<int> Moves);

    /// <param name="mixed">La même Noir 2 déjà passée au mélangeur : ses changements sont repris là où ils ont un sens.</param>
    /// <param name="spread">Répartition de toutes les espèces ; null : les Pokémon croisés restent ceux de Noir 2.</param>
    /// <returns>Noms des espèces que la répartition n'a placées nulle part.</returns>
    public static IReadOnlyList<string> Build(string noir2, string output, IReadOnlyList<WildSwap>? wild = null, IReadOnlyList<Trial>? trials = null, string? mixed = null, Repartition? spread = null)
    {
        if (Problem(noir2) is { } why) throw new InvalidDataException(why);
        var a = new Cartridge(noir2); var b = Noir2Paquet.Read(Noir2Paquet.Shipped); var changed = new Dictionary<int, byte[]>(); var overlays = new HashSet<int>(); var archives = new Dictionary<string, List<byte[]>>(); var m = mixed == null ? null : new Cartridge(mixed);
        // Une archive agrandie par le paquet ou modifiée ici, rangée une seule fois à la fin.
        List<byte[]> Bigger(string name) => archives.TryGetValue(name, out var l) ? l : archives[name] = Files(b.Apply(name, a.File(a.Id(name))));
        List<byte[]> Archive(string name, Cartridge from) => archives.TryGetValue(name, out var l) ? l : archives[name] = Files(from, name);
        foreach (var name in Taken) changed[a.Id(name)] = b.Apply(name, a.File(a.Id(name)));

        var main = b.Apply(MainProgram, a.Main()); var texts = Bigger(SystemText); var records = Bigger(Noir2Attaques.Records); var stats = Bigger(Stats); var learned = Bigger(Learned); var eggs = Bigger(Noir2Attaques.Eggs);
        var mine = Files(a, SystemText); var evolutions = Bigger(Evolutions); Noir2Evolutions.Simplify(evolutions);
        if (m != null)
        {
            // Ce que le mélangeur a changé dans les fichiers agrandis, fiche par fiche ; les autres fichiers changés sont repris entiers.
            void Merge(string name, Action<List<byte[]>, int, byte[], byte[]> how) { var into = Bigger(name); var old = Files(a, name); var now = Files(m, name); for (int i = 0; i < old.Count && i < now.Count; i++) if (!old[i].AsSpan().SequenceEqual(now[i])) how(into, i, old[i], now[i]); }
            void Whole(List<byte[]> into, int i, byte[] old, byte[] now) => into[i] = now;
            Merge(SystemText, (into, i, old, now) => into[i] = Noir2Melange.Text(old, now, into[i])); Merge(Stats, (into, i, old, now) => Noir2Melange.Stats(old, now, into[i])); Merge(Evolutions, (into, i, old, now) => Noir2Melange.Rows(old, now, into[i], 6));
            Merge(Noir2Attaques.Records, (into, i, old, now) => Noir2Melange.Bytes(old, now, into[i])); Merge(Learned, Whole); Merge(Noir2Attaques.Eggs, Whole); Merge(Noir2Placement.Pictures, Whole);
            foreach (var (name, id) in a.Files) if (!archives.ContainsKey(name) && !changed.ContainsKey(id) && !m.File(m.Id(name)).SequenceEqual(a.File(id))) changed[id] = m.File(m.Id(name)).ToArray();
        }
        Noir2Attaques.AddTexts(texts); Noir2Attaques.AddRecords(records);
        byte[] Code(int i) => b.Has(Overlay(i)) ? b.Apply(Overlay(i), a.Overlay(i).Code) : a.Overlay(i).Code;
        Noir2Attaques.AddRules(Bigger(Noir2Attaques.Animations), Code(Noir2Attaques.BattleOverlay), a.Overlay(Noir2Attaques.BattleOverlay).Address);
        Noir2Formes.AddSizes(SpeciesIds(texts[SpeciesNames]), stats, learned, evolutions); var mons = Mons(main, stats); Noir2Attaques.Teach(mons, records, learned, eggs);
        foreach (var t in trials ?? [])
        {
            // Talent : octet bas en 24 à 26, neuvième bit en 53 à 55 derrière une marque.
            var s = stats[t.Id]; for (int k = 0; k < 3; k++) { int talent = t.Abilities[k % t.Abilities.Count]; s[24 + k] = (byte)talent; s[53 + k] = (byte)(talent >> 8); } (s[57], s[58], s[59]) = (0x42, 0x32, 1); if (t.Moves.Count == 0) continue;
            var l = learned[t.Id] = new byte[t.Moves.Count * 4 + 4]; for (int k = 0; k < t.Moves.Count; k++) { W16(l, k * 4, t.Moves[k]); W16(l, k * 4 + 2, 1); } W32(l, t.Moves.Count * 4, 0xFFFFFFFF);
        }

        var code = new Dictionary<int, byte[]>();
        for (int i = 0; i < a.Overlays; i++)
        {
            var from = a.Overlay(i).Code; var to = Code(i); if (m != null && i != Noir2Melange.SkippedOverlay) Noir2Melange.Code(from, m.Overlay(i).Code, to);
            if (!from.AsSpan().SequenceEqual(to)) code[i] = to;
        }
        int types = Added(main, TypeTable);
        if (m != null)
        {
            var (old, now) = (a.Main(), m.Main()); Noir2Melange.Code(old.AsSpan(0, a.MainEnd(old)).ToArray(), now, main, Cartridge.CompressedEnd + 4);
            // Table des types : dix-sept colonnes dans Noir 2, dix-huit dans la copie.
            var (one, two) = (a.Overlay(Noir2Attaques.BattleOverlay).Code, m.Overlay(Noir2Attaques.BattleOverlay).Code); for (int x = 0; x < OldTypes; x++) for (int y = 0; y < OldTypes; y++) if (OldTypeTable + x * OldTypes + y is var o && one[o] != two[o]) main[types + x * (OldTypes + 1) + y] = two[o];
        }

        IReadOnlyList<string> missing = [];
        if (spread != null)
        {
            var p = new Noir2Placement(spread, mons, stats, evolutions, Files(a, Stats), (x, y) => main[types + x * (OldTypes + 1) + y]); p.PickStarters(); var from = m ?? a;
            p.WriteStarters(Archive(Noir2Placement.Scripts, from), Archive(Noir2Placement.Story, from), Archive(Noir2Placement.StarterPictures, a), [.. Bigger(Noir2Placement.Pictures)], code.TryGetValue(Noir2Placement.CryOverlay, out var cries) ? cries : code[Noir2Placement.CryOverlay] = a.Overlay(Noir2Placement.CryOverlay).Code);
            p.PlaceWild(Archive(Encounters, from), Archive(Noir2Placement.Hollows, from), Bigger(Noir2Placement.Areas), RomImage.Narc(a.File(a.Id(Zones)).ToArray())[0].ToArray());
            p.PlaceTeams(Archive(Noir2Placement.Trainers, from), Archive(Noir2Placement.Teams, from), Gen5Text.Read(mine[TrainerNames]), Gen5Text.Read(mine[TrainerClasses]), learned, records);
            var names = Gen5Text.Read(texts[SpeciesNames]); missing = [.. p.Missing.Select(x => names[x.Id] + (x.Form > 0 ? "/" + x.Form : ""))];
        }
        if (wild is { Count: > 0 }) PlaceWild(Archive(Encounters, m ?? a), a.File(a.Id(Zones)).ToArray(), SpeciesIds(texts[SpeciesNames]), wild);

        foreach (var (name, files) in archives) changed[a.Id(name)] = PackNarc(files);
        foreach (var (i, x) in code) { changed[a.Overlay(i).File] = x; overlays.Add(i); }
        W32(main, Cartridge.CompressedEnd, 0); W32(main, Added(main, LevelCap), 0x47702000); // « rend 0 » : pas de limite
        a.Write(output, main, changed, overlays); return missing;
    }

    const string MainProgram = "programme"; static string Overlay(int i) => "overlay " + i;
    /// <summary>Fabrique le paquet livré avec PokeCoop, à partir des deux ROM. Ce que la copie garde de Noir 2 (<see cref="Restored"/>, <see cref="KeptOverlays"/>, <see cref="KeptTexts"/>) n'y entre pas.</summary>
    public static void MakePackage(string noir2, string boundless, string output)
    {
        if (Problem(noir2) is { } why) throw new InvalidDataException(why); if (Hash(boundless) != BoundlessSha1) throw new InvalidDataException("Cette ROM de Boundless Black 2 n'est pas la version que PokeCoop connaît.");
        var a = new Cartridge(noir2); var b = new Cartridge(boundless); var files = new List<(string, byte[], byte[])>();
        foreach (var name in Taken.Concat([SystemText, Noir2Attaques.Records, Noir2Attaques.Animations, Noir2Attaques.Eggs, Stats, Learned, Evolutions]))
        {
            var (old, now) = (a.File(a.Id(name)).ToArray(), b.File(b.Id(name)).ToArray()); if (name == SystemText) { var mine = Files(a, name); var texts = Files(b, name); foreach (int i in KeptTexts) texts[i] = mine[i]; now = PackNarc(texts); }
            files.Add((name, old, now));
        }
        var main = b.Main(); Restore(-1, Cartridge.MainAddress, a.Main(), main); files.Add((MainProgram, a.Main(), main));
        for (int i = 0; i < a.Overlays; i++)
        {
            if (KeptOverlays.Contains(i)) continue; var (old, now) = (a.Overlay(i), b.Overlay(i)); if (old.Address != now.Address || old.Code.Length != now.Code.Length) throw new InvalidDataException($"Overlay {i} inattendu.");
            Restore(i, old.Address, old.Code, now.Code); if (!old.Code.AsSpan().SequenceEqual(now.Code)) files.Add((Overlay(i), old.Code, now.Code));
        }
        Noir2Paquet.Write(output, files); var made = Noir2Paquet.Read(output); foreach (var (name, old, now) in files) if (!made.Apply(name, old).AsSpan().SequenceEqual(now)) throw new InvalidDataException($"Paquet faux : {name}.");
    }

    /// <summary>Table des types : 18 sur 18 dans le code ajouté, 17 sur 17 dans l'overlay de combat de Noir 2.</summary>
    const uint TypeTable = 0x022101E6; const int OldTypeTable = 0x3DC40, OldTypes = 17;

    /// <summary>Numéro national, forme, fiche et numéro interne de tous les Pokémon.</summary>
    static List<(int Dex, int Form, int File, int Id)> Mons(byte[] main, IReadOnlyList<byte[]> stats)
    {
        const int oldEnd = 650, first = 710, end = 1086, formFile = 28, formCount = 32; const uint national = 0x02206306; int table = Added(main, national); var r = new List<(int, int, int, int)>();
        for (int id = 1; id < end; id++)
        {
            int dex = id < oldEnd ? id : id < first ? 0 : U16(main, table + (id - first) * 2) & 0x3FFF; if (dex == 0) continue; r.Add((dex, 0, id, id));
            int at = U16(stats[id], formFile); for (int f = 1; f < stats[id][formCount] && at > 0; f++) r.Add((dex, f, at + f - 1, id));
        }
        return r;
    }

    /// <summary>Place, dans le programme principal, d'une adresse de ses parties chargées ailleurs en mémoire (là où se trouve le code ajouté).</summary>
    internal static int Added(byte[] main, uint address)
    {
        int Local(int o) => (int)(U32(main, o) - Cartridge.MainAddress); int at = Local(Cartridge.CompressedEnd - 0x14 + 8);
        for (int e = Local(Cartridge.CompressedEnd - 0x14), end = Local(Cartridge.CompressedEnd - 0x10); e < end; e += 16) { uint start = U32(main, e), size = U32(main, e + 4); if (address >= start && address < start + size) return at + (int)(address - start); at += (int)size; }
        throw new InvalidDataException($"Adresse {address:X} absente du programme.");
    }

    static void Restore(int overlay, uint address, byte[] original, byte[] code)
    {
        foreach (var (o, from, to) in Restored) if (o == overlay) { int s = (int)(from - address), n = (int)(to - from); original.AsSpan(s, n).CopyTo(code.AsSpan(s)); }
    }

    // ---- Pokémon sauvages -------------------------------------------------------------------------
    /// <summary>Numéro interne de chaque espèce, par son nom. Au-delà de 649, il ne suit pas le Pokédex national : viennent d'abord les œufs, les décors de Pokéwood, puis les nouvelles.</summary>
    internal static Dictionary<string, int> SpeciesIds(byte[] names)
    {
        var r = new Dictionary<string, int>(); var list = Gen5Text.Read(names); for (int i = 1; i < list.Count; i++) if (list[i].Length > 0) r.TryAdd(list[i], i); return r;
    }
    static void PlaceWild(List<byte[]> files, byte[] zones, Dictionary<string, int> species, IReadOnlyList<WildSwap> wild)
    {
        var headers = RomImage.Narc(zones)[0];
        foreach (var swap in wild)
        {
            int file = headers[swap.Zone * 48 + 20]; if (file >= files.Count) throw new InvalidDataException($"Pas de Pokémon sauvage dans le lieu {swap.Zone}.");
            var ids = swap.Species.Select(n => n.Split('/') is var part && species.TryGetValue(part[0], out var id) ? id | (part.Length > 1 ? int.Parse(part[1]) << 11 : 0) : throw new InvalidDataException($"Espèce inconnue : {n}.")).ToArray(); var t = files[file] = [.. files[file]];
            // Par saison : 8 octets de fréquences, puis 56 places « espèce, niveau le plus bas, le plus haut ».
            for (int season = 0; season + 232 <= t.Length; season += 232) for (int i = 0; i < 56; i++)
            {
                int at = season + 8 + i * 4; if (U16(t, at) == 0) continue; W16(t, at, ids[i % ids.Length]); t[at + 2] = t[at + 3] = (byte)swap.Level;
            }
        }
    }

    // ---- Archives ---------------------------------------------------------------------------------
    static List<byte[]> Files(Cartridge c, string name) => Files(c.File(c.Id(name)).ToArray());
    static List<byte[]> Files(byte[] archive) => [.. RomImage.Narc(archive).Select(f => f.ToArray())];
    internal static byte[] PackNarc(IReadOnlyList<byte[]> files)
    {
        static int Pad(int n) => n + 3 & ~3;
        int table = 12 + files.Count * 8, images = 8 + files.Sum(f => Pad(f.Length)), size = 0x10 + table + 16 + images; var r = new byte[size]; r.AsSpan(size - images).Fill(0xFF);
        "NARC"u8.CopyTo(r); W16(r, 4, 0xFFFE); W16(r, 6, 0x100); W32(r, 8, (uint)size); W16(r, 12, 0x10); W16(r, 14, 3);
        "BTAF"u8.CopyTo(r.AsSpan(0x10)); W32(r, 0x14, (uint)table); W32(r, 0x18, (uint)files.Count);
        int names = 0x10 + table; "BTNF"u8.CopyTo(r.AsSpan(names)); W32(r, names + 4, 16); W32(r, names + 8, 4); W32(r, names + 12, 0x10000);
        int img = names + 16; "GMIF"u8.CopyTo(r.AsSpan(img)); W32(r, img + 4, (uint)images); int at = 0;
        for (int i = 0; i < files.Count; i++) { files[i].CopyTo(r, img + 8 + at); W32(r, 0x1C + i * 8, (uint)at); W32(r, 0x20 + i * 8, (uint)(at + files[i].Length)); at += Pad(files[i].Length); }
        return r;
    }

    internal static uint U32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);
    internal static ushort U16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    internal static void W32(Span<byte> b, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b[o..], v);
    internal static void W16(Span<byte> b, int o, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b[o..], (ushort)v);

    /// <summary>Une cartouche DS lue en entier, et réécrite avec d'autres fichiers.</summary>
    sealed class Cartridge(string path)
    {
        public const uint MainAddress = 0x02004000; public const int CompressedEnd = 0xFC4;   // dans la fiche de démarrage du programme : 0 s'il n'est pas compressé
        const int FirstFile = 0x368000, Align = 0x200;                                       // avant : en-tête, programmes, overlays, tables et bannière, laissés en place
        readonly byte[] _d = System.IO.File.ReadAllBytes(path); readonly Dictionary<string, int> _ids = Names(path);

        public int Id(string name) => _ids.TryGetValue(name, out var id) ? id : throw new InvalidDataException($"Fichier absent de la cartouche : {name}.");
        public ReadOnlySpan<byte> File(int id) { int e = (int)U32(_d, 0x48) + id * 8; int s = (int)U32(_d, e); return _d.AsSpan(s, (int)U32(_d, e + 4) - s); }
        public IEnumerable<KeyValuePair<string, int>> Files => _ids;
        /// <summary>Fin du programme principal lui-même, avant ses parties chargées ailleurs en mémoire.</summary>
        public int MainEnd(byte[] main) => (int)(U32(main, CompressedEnd - 0x14 + 8) - MainAddress);
        public int Overlays => (int)U32(_d, 0x54) / 32;
        public (uint Address, byte[] Code, int File) Overlay(int i)
        {
            var e = _d.AsSpan((int)U32(_d, 0x50) + i * 32, 32); int file = (int)U32(e, 24); uint flags = U32(e, 28); var raw = File(file);
            var code = (flags >> 24 & 1) != 0 ? Unpack(raw[..(int)(flags & 0xFFFFFF)]) : raw.ToArray(); return code.Length == U32(e, 8) ? (U32(e, 4), code, file) : throw new InvalidDataException($"Overlay {i} illisible.");
        }
        public byte[] Main() => Unpack(_d.AsSpan((int)U32(_d, 0x20), (int)U32(_d, 0x2C)));

        /// <param name="overlays">Overlays présents dans <paramref name="changed"/> : écrits sans compression.</param>
        public void Write(string output, byte[] main, Dictionary<int, byte[]> changed, HashSet<int> overlays)
        {
            var head = _d.AsSpan(0, FirstFile).ToArray(); long at = FirstFile; using var f = System.IO.File.Create(output); f.Position = at; Span<byte> pad = stackalloc byte[Align]; pad.Fill(0xFF);
            long Put(ReadOnlySpan<byte> x, Span<byte> pad) { long from = at; f.Write(x); int rest = (int)(-x.Length & Align - 1); f.Write(pad[..rest]); at += x.Length + rest; return from; }
            int fat = (int)U32(head, 0x48), table = (int)U32(head, 0x50);
            for (int i = 0; i < U32(head, 0x4C) / 8; i++)
            {
                bool other = changed.TryGetValue(i, out var x); if (!other && U32(head, fat + i * 8) < FirstFile) continue;
                var data = other ? x : File(i); long from = Put(data, pad); W32(head, fat + i * 8, (uint)from); W32(head, fat + i * 8 + 4, (uint)(from + data.Length));
            }
            foreach (int i in overlays) { int e = table + i * 32 + 28; W32(head, e, U32(head, e) & 0xFE000000 | (uint)changed[(int)U32(head, table + i * 32 + 24)].Length); }
            W32(head, 0x20, (uint)Put(main, pad)); W32(head, 0x2C, (uint)main.Length);
            if (at > 0x20000000) throw new InvalidDataException("La copie dépasse la taille d'une cartouche DS.");
            // 0x90 et 0x92 : fin de la partie lisible, par tranches de 512 Ko. Au-delà, la console ne donne plus rien et le jeu reste noir.
            W32(head, 0x80, (uint)at); Noir2Copie.Mark.CopyTo(head.AsSpan(Noir2Copie.MarkAt)); int end = (int)(at + 0x7FFFF >> 19); W16(head, 0x90, end); W16(head, 0x92, end); W16(head, 0x15E, Crc16(head.AsSpan(0, 0x15E)));
            f.Position = 0; f.Write(head);
        }

        static Dictionary<string, int> Names(string path)
        {
            var d = new byte[0x2000]; int start; using (var f = System.IO.File.OpenRead(path)) { var h = new byte[0x200]; f.ReadExactly(h); start = (int)U32(h, 0x40); f.Position = start; f.ReadExactly(d); }
            var r = new Dictionary<string, int>();
            void Walk(int dir, string under)
            {
                int o = (int)U32(d, (dir & 0xFFF) * 8), id = U16(d, (dir & 0xFFF) * 8 + 4);
                while (d[o] != 0) { int n = d[o] & 0x7F; bool sub = (d[o] & 0x80) != 0; var name = under + Encoding.ASCII.GetString(d, o + 1, n); o += 1 + n; if (sub) { Walk(U16(d, o), name + "/"); o += 2; } else r[name] = id++; }
            }
            Walk(0xF000, ""); return r;
        }
    }

    /// <summary>Compression « à l'envers » des programmes DS : la fin du fichier dit combien d'octets se déplient, en partant de la fin.</summary>
    internal static byte[] Unpack(ReadOnlySpan<byte> d)
    {
        uint extra = U32(d, d.Length - 4); if (extra == 0) return d.ToArray(); uint info = U32(d, d.Length - 8);
        var r = new byte[d.Length + (int)extra]; d.CopyTo(r); int s = d.Length - (int)(info >> 24), end = d.Length - (int)(info & 0xFFFFFF), o = r.Length;
        while (s > end)
        {
            int flags = r[--s];
            for (int i = 0; i < 8 && s > end; i++, flags <<= 1)
            {
                if ((flags & 0x80) == 0) { r[--o] = r[--s]; continue; }
                s -= 2; int v = r[s] | r[s + 1] << 8, back = (v & 0xFFF) + 3; for (int n = (v >> 12) + 3; n > 0; n--) { o--; r[o] = r[o + back]; }
            }
        }
        return r;
    }
    static int Crc16(ReadOnlySpan<byte> d) { int c = 0xFFFF; foreach (var x in d) { c ^= x; for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? c >> 1 ^ 0xA001 : c >> 1; } return c; }
}

/// <summary>Textes de la génération 5 : chaque ligne est brouillée par une clé qui tourne, rangée dans son dernier caractère.</summary>
static class Gen5Text
{
    public const char NewLine = '\uFFFE'; const char End = '\uFFFF';
    /// <summary>Le même fichier avec d'autres lignes ; celles qui ne sont pas citées ne changent pas d'un octet.</summary>
    public static byte[] Replace(ReadOnlySpan<byte> d, IReadOnlyDictionary<int, string> lines)
    {
        int count = Noir2Etendu.U16(d, 2), block = (int)Noir2Etendu.U32(d, 12), table = 4 + count * 8; var body = new List<byte>(); var head = d[..(block + table)].ToArray();
        for (int i = 0; i < count; i++)
        {
            int e = block + 4 + i * 8, n = Noir2Etendu.U16(d, e + 4); byte[] raw;
            if (lines.TryGetValue(i, out var text))
            {
                text += End; n = text.Length; raw = new byte[n * 2]; int key = (i + 3) * 0x2983 & 0xFFFF; for (int k = 0; k < n; k++) { Noir2Etendu.W16(raw, k * 2, text[k] ^ key); key = (key << 3 | key >> 13) & 0xFFFF; }
            }
            else raw = d.Slice(block + (int)Noir2Etendu.U32(d, e), n * 2).ToArray();
            Noir2Etendu.W32(head, e, (uint)(table + body.Count)); Noir2Etendu.W16(head, e + 4, n); body.AddRange(raw); while (body.Count % 4 != 0) body.Add(0);
        }
        Noir2Etendu.W32(head, block, (uint)(table + body.Count)); Noir2Etendu.W32(head, 4, (uint)(table + body.Count)); return [.. head, .. body];
    }

    public static List<string> Read(ReadOnlySpan<byte> d)
    {
        var r = new List<string>(); int count = Noir2Etendu.U16(d, 2), block = (int)Noir2Etendu.U32(d, 12);
        for (int i = 0; i < count; i++)
        {
            int e = block + 4 + i * 8, at = block + (int)Noir2Etendu.U32(d, e), n = Noir2Etendu.U16(d, e + 4); if (n == 0) { r.Add(""); continue; }
            var c = new ushort[n]; int key = Noir2Etendu.U16(d, at + (n - 1) * 2) ^ 0xFFFF; for (int k = n - 1; k >= 0; k--) { c[k] = (ushort)(Noir2Etendu.U16(d, at + k * 2) ^ key); key = (key >> 3 | key << 13) & 0xFFFF; }
            int stop = Array.IndexOf(c, (ushort)0xFFFF); r.Add(new string([.. c.Take(stop < 0 ? n : stop).Select(x => (char)x)]));
        }
        return r;
    }
}
