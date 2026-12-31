using System.Runtime.CompilerServices;
using System.Text;

/// <summary>
/// Retrouve dans une autre ROM DS des fonctions Thumb dont l'adresse est déjà connue dans une première : même langue ou non, même jeu ou jeu voisin.
/// usage : lab cherche romConnue romNouvelle [--long 48] [--dans module] adresse…
/// Une adresse s'écrit « 0217DD55 » ou « 36:0217DD55 » : module d'où vient la fonction, un numéro d'overlay ou « arm9 ». Sans module, tous ceux qui couvrent l'adresse sont essayés.
/// --long : instructions comparées. --dans : ne chercher que dans ce module. Elle peut aussi montrer du code au lieu de chercher : lab cherche rom --lire 36:021A0AC0 [--long 48].
/// --somme 93:021CB254+288,arm9:02018584+12 : somme de ces morceaux (longueurs en octets, hexadécimal), comme celle que Gen5Experience et VoyageGen5 vérifient en mémoire.
/// La cible des BL et les constantes changent d'une ROM à l'autre : elles sont ignorées. Des instructions en plus ou en moins sont acceptées, et comptées dans le pourcentage.
/// Une seule réponse nette (loin devant la deuxième) est sans doute la bonne ; il reste à la vérifier en mémoire pendant la partie.
/// </summary>
internal static class ChercheLab
{
    /// <summary>Un bloc de code et l'adresse où le jeu le charge.</summary>
    sealed record Module(string Name, uint Start, ushort[] Code, int[] Shape)
    {
        public uint End => Start + (uint)Code.Length * 2;
        public bool Has(uint a) => a >= Start && a < End;
    }
    const int Call = -1, CallEnd = -2, Constant = -3;

    [ModuleInitializer]
    internal static void Hook()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToArray(); if (a.FirstOrDefault() != "cherche") return;
        Console.OutputEncoding = Encoding.UTF8; try { Run(a[1..]); } catch (Exception e) { Console.WriteLine(e); Environment.Exit(1); }
        Environment.Exit(0);
    }

    static void Run(string[] args)
    {
        var o = new Dictionary<string, string>(); var pos = new List<string>(); for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = args[++i]; else pos.Add(args[i]);
        int size = int.Parse(o.GetValueOrDefault("long", "48")); var known = Modules(File.ReadAllBytes(pos[0]));
        if (o.TryGetValue("lire", out var show)) { foreach (var (m, at) in Places(known, show)) Print(m, at, size); return; }
        if (o.TryGetValue("somme", out var parts))
        {
            uint sum = 2166136261;
            foreach (var part in parts.Split(',').Select(p => p.Split('+'))) { var (m, at) = Places(known, part[0]).Single(); for (int i = 0; i < Convert.ToInt32(part[1], 16); i++) sum = (sum ^ (byte)(m.Code[at + i / 2] >> i % 2 * 8)) * 16777619; }
            Console.WriteLine($"SOMME {sum:X8}"); return;
        }
        var other = Modules(File.ReadAllBytes(pos[1])); if (o.TryGetValue("dans", out var only)) other = [.. other.Where(m => m.Name == only)];
        foreach (var text in pos.Skip(2)) foreach (var (m, at) in Places(known, text))
        {
            var want = m.Shape.AsSpan(at, Math.Min(size, m.Shape.Length - at)).ToArray(); var found = Find(want, other).Take(4).ToList();
            Console.WriteLine($"{text} ({m.Name}) : {(found.Count == 0 ? "RIEN" : string.Join(" | ", found.Select(f => $"{f.Module.Name}:{f.Module.Start + (uint)f.At * 2 + (Convert.ToUInt32(text.Split(':')[^1], 16) & 1):X8} {f.Score:0} %")))}");
        }
    }

    static IEnumerable<(Module, int)> Places(List<Module> all, string text)
    {
        var p = text.Split(':'); uint a = Convert.ToUInt32(p[^1], 16) & ~1u; var l = all.Where(m => m.Has(a) && (p.Length == 1 || m.Name == p[0])).ToList();
        if (l.Count == 0) Console.WriteLine($"{text} : aucun module à cette adresse"); return l.Select(m => (m, (int)(a - m.Start) / 2));
    }

    static void Print(Module m, int at, int size)
    {
        for (int i = at; i < Math.Min(at + size, m.Code.Length); i++)
        {
            uint a = m.Start + (uint)i * 2; var s = m.Shape[i]; if (s == CallEnd) continue; int op = m.Code[i];
            Console.WriteLine($"{m.Name}:{a:X8} " + (s == Call ? $"BL   {Target(m, i):X8}" : s == Constant ? (a & 2) == 0 ? $".word {op | m.Code[i + 1] << 16:X8}" : "" : (op & 0xF800) == 0x4800 ? $"{op:X4} LDR r{op >> 8 & 7}, ={Word(m, i):X8}" : $"{op:X4}"));
        }
    }
    static uint Target(Module m, int i)
    {
        int high = (m.Code[i] & 0x7FF) << 21 >> 9, low = (m.Code[i + 1] & 0x7FF) << 1; uint t = (uint)((int)(m.Start + (uint)i * 2 + 4) + high + low);
        return (m.Code[i + 1] & 0x1000) != 0 ? t | 1 : t & ~3u;
    }
    static uint Word(Module m, int i) { int k = Pool(m.Start, m.Code[i], i); return k >= 0 && k + 1 < m.Code.Length ? (uint)(m.Code[k] | m.Code[k + 1] << 16) : 0; }
    static int Pool(uint start, int op, int i) => (int)(((start + (uint)i * 2 + 4) & ~3u) + (uint)(op & 255) * 4 - start) / 2;

    /// <summary>Les endroits qui partagent le plus de suites de quatre instructions, puis comparés un à un.</summary>
    static IEnumerable<(Module Module, int At, double Score)> Find(int[] want, List<Module> all)
    {
        const int run = 4; static long Key(int[] s, int i) { long k = 0; for (int j = 0; j < run; j++) k = k * 1000003 + s[i + j]; return k; }
        var parts = new Dictionary<long, List<int>>(); for (int i = 0; i + run <= want.Length; i++) (parts.TryGetValue(Key(want, i), out var l) ? l : parts[Key(want, i)] = []).Add(i);
        var best = new List<(Module, int, double)>();
        foreach (var m in all)
        {
            var votes = new Dictionary<int, int>();
            for (int i = 0; i + run <= m.Shape.Length; i++) if (parts.TryGetValue(Key(m.Shape, i), out var l)) foreach (int k in l) if (i - k >= 0) votes[i - k] = votes.GetValueOrDefault(i - k) + 1;
            // Du code ajouté ou retiré décale la suite : le début trouvé peut être faux de quelques instructions, on garde le meilleur du voisinage.
            foreach (var (at, _) in votes.OrderByDescending(v => v.Value).Take(40))
                best.Add(Enumerable.Range(-8, 17).Select(d => at + d).Where(a => a >= 0 && a < m.Shape.Length && m.Shape[a] == want[0]).DefaultIfEmpty(at).Select(a => (m, a, Same(want, m.Shape, a))).MaxBy(x => x.Item3));
        }
        return best.DistinctBy(b => (b.Item1.Name, b.Item2)).OrderByDescending(b => b.Item3);
    }

    /// <summary>Part des instructions retrouvées dans le même ordre, en pour cent.</summary>
    static double Same(int[] want, int[] code, int at)
    {
        int n = want.Length, extra = Math.Min(n + 12, code.Length - at); var row = new int[extra + 1];
        for (int i = 1; i <= n; i++) { int diagonal = 0; for (int j = 1; j <= extra; j++) { int up = row[j]; row[j] = want[i - 1] == code[at + j - 1] ? diagonal + 1 : Math.Max(up, row[j - 1]); diagonal = up; } }
        return 100.0 * row.Select((same, j) => same - Math.Abs(j - n) / 4.0).Max() / n; // un départ décalé coûte un peu : le bon passe devant ses voisins
    }

    // ---- Lecture de la ROM -----------------------------------------------------------------------

    static List<Module> Modules(byte[] rom)
    {
        int I(int a) => BitConverter.ToInt32(rom, a); var l = new List<Module>(); int main = I(0x20), mainSize = I(0x2C); uint load = (uint)I(0x28);
        // Une fiche de Nintendo, dans le programme principal, dit où il finit une fois compressé (0 : il ne l'est pas). Deux mots connus la suivent.
        var code = rom[main..(main + mainSize)]; int mark = code.AsSpan().IndexOf((byte[])[0x21, 0x06, 0xC0, 0xDE, 0xDE, 0xC0, 0x06, 0x21]);
        if (mark >= 8 && BitConverter.ToUInt32(code, mark - 8) is var packed and not 0) code = Unpack(code[..(int)(packed - load)]);
        l.Add(Read("arm9", load, code)); int table = I(0x50), files = I(0x48);
        for (int i = 0; i < I(0x54) / 32; i++)
        {
            int e = table + i * 32, file = files + I(e + 24) * 8; var data = rom[I(file)..I(file + 4)]; if (data.Length == 0) continue;
            l.Add(Read($"{I(e)}", (uint)I(e + 4), (rom[e + 31] & 1) != 0 ? Unpack(data[..(I(e + 28) & 0xFFFFFF)]) : data));
        }
        return l;
    }

    static Module Read(string name, uint start, byte[] data)
    {
        var code = new ushort[data.Length / 2]; Buffer.BlockCopy(data, 0, code, 0, code.Length * 2); var shape = Array.ConvertAll(code, c => (int)c);
        for (int i = 0; i + 1 < code.Length; i++)
            if ((code[i] & 0xF800) == 0xF000 && (code[i + 1] & 0xE800) == 0xE800) { shape[i] = Call; shape[i + 1] = CallEnd; i++; }
        for (int i = 0; i < code.Length; i++)
            if (shape[i] >= 0 && (code[i] & 0xF800) == 0x4800 && Pool(start, code[i], i) is var k && k + 1 < code.Length) { shape[k] = shape[k + 1] = Constant; shape[i] = code[i] & 0xFF00; }
        return new(name, start, code, shape);
    }

    /// <summary>Compression de Nintendo pour le code : elle se défait depuis la fin.</summary>
    static byte[] Unpack(byte[] d)
    {
        int n = d.Length; uint sizes = BitConverter.ToUInt32(d, n - 8); int extra = BitConverter.ToInt32(d, n - 4); if (extra == 0) return d;
        var r = new byte[n + extra]; d.CopyTo(r, 0); int from = n - (int)(sizes >> 24), stop = n - (int)(sizes & 0xFFFFFF), to = r.Length;
        while (from > stop)
        {
            int flags = r[--from];
            for (int bit = 0; bit < 8 && from > stop; bit++, flags <<= 1)
            {
                if ((flags & 0x80) == 0) { r[--to] = r[--from]; continue; }
                int pair = r[--from] << 8; pair |= r[--from]; for (int i = (pair >> 12) + 3, back = (pair & 0xFFF) + 3; i > 0; i--) { to--; r[to] = r[to + back]; }
            }
        }
        return r;
    }
}
