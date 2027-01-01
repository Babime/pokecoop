using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>
/// « noir2-tous.paquet », livré avec PokeCoop : ce que Pokémon Boundless Black 2 ajoute ou change dans les fichiers de Noir 2 que la copie reprend, avec l'accord de son auteur.
/// Chaque fichier y est une suite de « copie ce morceau de Noir 2 » et de « voici des octets nouveaux » : sans la ROM de Noir 2 du joueur, il ne donne rien de jouable.
/// Il se fabrique avec « lab paquet » (voir <see cref="Noir2Etendu.MakePackage"/>).
/// </summary>
public sealed class Noir2Paquet
{
    public const string FileName = "noir2-tous.paquet";
    /// <summary>Le paquet livré à côté du programme.</summary>
    public static string Shipped => Path.Combine(AppContext.BaseDirectory, FileName);

    // « PK2T », SHA-256 du reste, puis par fichier : nom, tailles, empreinte du résultat, consignes et octets nouveaux compressés (Brotli) en tranches.
    static ReadOnlySpan<byte> Mark => "PK2T"u8;
    const int Head = 4 + 32, Block = 16, Slice = 8 << 20;
    sealed record Entry(int OldLength, int Length, byte[] Hash, byte[] Steps, byte[] Fresh);
    readonly Dictionary<string, Entry> _entries = [];

    public IReadOnlyCollection<string> Names => _entries.Keys;
    public bool Has(string name) => _entries.ContainsKey(name);

    public static Noir2Paquet Read(string path)
    {
        const string bad = "Le fichier des Pokémon de tous les jeux est abîmé ou absent. Réinstalle PokeCoop."; byte[] d; try { d = File.ReadAllBytes(path); } catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { throw new InvalidDataException(bad, e); }
        if (d.Length < Head || !d.AsSpan(0, 4).SequenceEqual(Mark) || !SHA256.HashData(d.AsSpan(Head)).AsSpan().SequenceEqual(d.AsSpan(4, 32))) throw new InvalidDataException(bad);
        var r = new Noir2Paquet(); using var b = new BinaryReader(new MemoryStream(d, Head, d.Length - Head), Encoding.UTF8);
        for (int n = b.ReadInt32(); n > 0; n--) { var name = b.ReadString(); r._entries[name] = new(b.ReadInt32(), b.ReadInt32(), b.ReadBytes(32), Packed(b), Packed(b)); }
        return r;
        static byte[] Packed(BinaryReader b) => b.ReadBytes(b.ReadInt32());
    }

    /// <summary>Le fichier agrandi, refait à partir de celui de Noir 2.</summary>
    public byte[] Apply(string name, ReadOnlySpan<byte> old)
    {
        var e = _entries[name]; if (old.Length != e.OldLength) throw new InvalidDataException($"Fichier de Noir 2 inattendu : {name}.");
        var steps = Open(e.Steps); var fresh = Open(e.Fresh); var r = new byte[e.Length]; int at = 0, s = 0, f = 0, from = 0;
        int Number() { int v = 0; for (int shift = 0; ; shift += 7) { int x = steps[s++]; v |= (x & 0x7F) << shift; if (x < 0x80) return v; } }
        while (at < r.Length)
        {
            int n = Number(); fresh.AsSpan(f, n).CopyTo(r.AsSpan(at)); f += n; at += n; if (at >= r.Length) break;
            n = Number(); int jump = Number(); from += jump >> 1 ^ -(jump & 1); old.Slice(from, n).CopyTo(r.AsSpan(at)); from += n; at += n;
        }
        return SHA256.HashData(r).AsSpan().SequenceEqual(e.Hash) ? r : throw new InvalidDataException($"Fichier de Noir 2 inattendu : {name}.");
    }

    /// <summary>Écrit un paquet. Long (plusieurs cœurs occupés) : se fait une fois, sur le PC du développeur.</summary>
    public static void Write(string path, IReadOnlyList<(string Name, byte[] Old, byte[] New)> files)
    {
        using var m = new MemoryStream(); using var w = new BinaryWriter(m, Encoding.UTF8); w.Write(files.Count);
        foreach (var (name, old, now) in files)
        {
            var (steps, fresh) = Compare(old, now); w.Write(name); w.Write(old.Length); w.Write(now.Length); w.Write(SHA256.HashData(now));
            foreach (var x in new[] { Close(steps), Close(fresh) }) { w.Write(x.Length); w.Write(x); }
        }
        var body = m.ToArray(); using var f = File.Create(path); f.Write(Mark); f.Write(SHA256.HashData(body)); f.Write(body);
    }

    static (byte[] Steps, byte[] Fresh) Compare(byte[] old, byte[] now)
    {
        var steps = new List<byte>(); var fresh = new MemoryStream(); int from = 0, start = 0, i = 0; var known = new Dictionary<UInt128, int>();
        // Un repère tous les quatre octets : tout est aligné ainsi dans une cartouche DS.
        for (int k = 0; k + Block <= old.Length; k += 4) known.TryAdd(BinaryPrimitives.ReadUInt128LittleEndian(old.AsSpan(k)), k);
        void Number(int v) { for (var u = (uint)v; ; u >>= 7) { if (u < 0x80) { steps.Add((byte)u); return; } steps.Add((byte)(u | 0x80)); } }
        while (i + Block <= now.Length)
        {
            // La suite du morceau d'avant d'abord : une retouche isolée ne fait pas sauter ailleurs.
            int near = from + (i - start), at = near + Block <= old.Length && old.AsSpan(near, Block).SequenceEqual(now.AsSpan(i, Block)) ? near : known.GetValueOrDefault(BinaryPrimitives.ReadUInt128LittleEndian(now.AsSpan(i)), -1);
            if (at < 0) { i++; continue; }
            int n = old.AsSpan(at).CommonPrefixLength(now.AsSpan(i)); while (i > start && at > 0 && old[at - 1] == now[i - 1]) { i--; at--; n++; }
            Number(i - start); fresh.Write(now, start, i - start); Number(n); int jump = at - from; Number(jump << 1 ^ jump >> 31); from = at + n; start = i += n;
        }
        if (start < now.Length) { Number(now.Length - start); fresh.Write(now, start, now.Length - start); }
        return ([.. steps], fresh.ToArray());
    }

    static byte[] Close(byte[] x)
    {
        var parts = new byte[(x.Length + Slice - 1) / Slice][];
        Parallel.For(0, parts.Length, i => { var from = x.AsSpan(i * Slice, Math.Min(Slice, x.Length - i * Slice)); var to = new byte[BrotliEncoder.GetMaxCompressedLength(from.Length)]; if (!BrotliEncoder.TryCompress(from, to, out int n, 11, 24)) throw new InvalidOperationException("Compression impossible."); parts[i] = to[..n]; });
        using var m = new MemoryStream(); using var w = new BinaryWriter(m); w.Write(x.Length); foreach (var p in parts) { w.Write(p.Length); w.Write(p); } return m.ToArray();
    }
    static byte[] Open(byte[] x)
    {
        var r = new byte[BinaryPrimitives.ReadInt32LittleEndian(x)];
        for (int at = 4, to = 0; to < r.Length;) { int n = BinaryPrimitives.ReadInt32LittleEndian(x.AsSpan(at)); if (!BrotliDecoder.TryDecompress(x.AsSpan(at + 4, n), r.AsSpan(to, Math.Min(Slice, r.Length - to)), out int got) || got == 0) throw new InvalidDataException("Paquet illisible."); at += 4 + n; to += got; }
        return r;
    }
}
