using System.Buffers.Binary;
using System.Text;

namespace PokeCoop.Randomizer.Tests;

public class PatcherTests
{
    private static readonly byte[] Source = Encoding.ASCII.GetBytes("abcdefghijklmnopqrstuvwxyz0123456789");

    // ---------- encodeurs minimaux ----------

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            c ^= b;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }

    private static byte[] Le(uint v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        return b;
    }

    /// <summary>Entier variable UPS/BPS.</summary>
    private static IEnumerable<byte> Num(ulong value)
    {
        while (true)
        {
            var x = (byte)(value & 0x7F);
            value >>= 7;
            if (value == 0)
            {
                yield return (byte)(x | 0x80);
                yield break;
            }
            yield return x;
            value--;
        }
    }

    private static byte[] Seal(List<byte> body, byte[] source, byte[] target)
    {
        body.AddRange(Le(Crc(source)));
        body.AddRange(Le(Crc(target)));
        body.AddRange(Le(Crc(body.ToArray())));
        return body.ToArray();
    }

    private static byte[] Ups(byte[] source, byte[] target)
    {
        var p = new List<byte>("UPS1"u8.ToArray());
        p.AddRange(Num((ulong)source.Length));
        p.AddRange(Num((ulong)target.Length));
        var length = Math.Max(source.Length, target.Length);
        int X(int i) => (i < source.Length ? source[i] : 0) ^ (i < target.Length ? target[i] : 0);
        var last = 0;
        for (var i = 0; i < length; i++)
        {
            if (X(i) == 0) continue;
            p.AddRange(Num((ulong)(i - last)));
            for (; i < length && X(i) != 0; i++) p.Add((byte)X(i));
            p.Add(0);
            last = i + 1;
        }
        return Seal(p, source, target);
    }

    // ---------- IPS ----------

    [Fact]
    public void Ips_records_rle_growth_and_truncation()
    {
        var patch = new List<byte>("PATCH"u8.ToArray());
        patch.AddRange([0, 0, 1, 0, 2, (byte)'X', (byte)'Y']);
        patch.AddRange([0, 0, 40, 0, 0, 0, 5, (byte)'z']); // RLE au-delà de la fin
        patch.AddRange("EOF"u8.ToArray());

        var result = RomPatcher.Apply(Source, patch.ToArray());
        Assert.Equal(45, result.Length);
        Assert.Equal("aXYd", Encoding.ASCII.GetString(result, 0, 4));
        Assert.Equal("zzzzz", Encoding.ASCII.GetString(result, 40, 5));

        patch.AddRange([0, 0, 10]);
        Assert.Equal("aXYdefghij", Encoding.ASCII.GetString(RomPatcher.Apply(Source, patch.ToArray())));
    }

    [Fact]
    public void Ips_truncated_file_is_rejected() =>
        Assert.Throws<RomPatchException>(() => RomPatcher.Apply(Source, [.. "PATCH"u8, 0, 0, 1, 0, 200, 1]));

    // ---------- UPS ----------

    [Theory]
    [InlineData("abcDEfghijklmnopqrstuvwxyz0123456789 et plus long")]
    [InlineData("ABCdefg")]
    public void Ups_applies_both_ways(string targetText)
    {
        var target = Encoding.ASCII.GetBytes(targetText);
        var patch = Ups(Source, target);
        Assert.Equal(PatchFormat.Ups, RomPatcher.Detect(patch));
        Assert.Equal(target, RomPatcher.Apply(Source, patch));
        Assert.Equal(Source, RomPatcher.Apply(target, patch));
    }

    [Fact]
    public void Ups_wrong_rom_has_a_clear_message()
    {
        var patch = Ups(Source, "autre"u8.ToArray());
        var error = Assert.Throws<RomPatchException>(() => RomPatcher.Apply("pas la bonne rom"u8.ToArray(), patch));
        Assert.Contains("n'est pas fait pour cette ROM", error.Message);
    }

    // ---------- BPS ----------

    [Fact]
    public void Bps_all_four_actions_and_crc_checks()
    {
        var target = "abcdeNEWxyzxyzxyzfghij"u8.ToArray();
        var p = new List<byte>("BPS1"u8.ToArray());
        p.AddRange(Num((ulong)Source.Length));
        p.AddRange(Num((ulong)target.Length));
        p.AddRange(Num(0));
        void Action(int command, int length) => p.AddRange(Num((ulong)(((length - 1) << 2) | command)));
        Action(0, 5);                                   // SourceRead « abcde »
        Action(1, 6); p.AddRange("NEWxyz"u8.ToArray()); // TargetRead
        Action(3, 6); p.AddRange(Num(8 << 1));          // TargetCopy depuis « xyz », recouvrant
        Action(2, 5); p.AddRange(Num(5 << 1));          // SourceCopy « fghij »
        var patch = Seal(p, Source, target);

        Assert.Equal(target, RomPatcher.Apply(Source, patch));
        Assert.Contains("déjà appliqué", Assert.Throws<RomPatchException>(() => RomPatcher.Apply(target, patch)).Message);
        Assert.Contains("n'est pas fait pour cette ROM",
            Assert.Throws<RomPatchException>(() => RomPatcher.Apply("zzz"u8.ToArray(), patch)).Message);
        patch[8] ^= 1;
        Assert.Contains("abîmé", Assert.Throws<RomPatchException>(() => RomPatcher.Apply(Source, patch)).Message);
    }

    // ---------- VCDIFF ----------

    private static uint Adler(byte[] data)
    {
        uint a = 1, b = 0;
        foreach (var x in data)
        {
            a = (a + x) % 65521;
            b = (b + a) % 65521;
        }
        return b << 16 | a;
    }

    private static byte[] Vcdiff(byte[] target, byte[] data, byte[] instructions, byte[] addresses, int sourceLength)
    {
        var p = new List<byte> { 0xD6, 0xC3, 0xC4, 0, 0, 0x05 }; // fenêtre source + Adler-32
        p.Add((byte)sourceLength);
        p.Add(0);
        var body = new List<byte> { (byte)target.Length, 0, (byte)data.Length, (byte)instructions.Length, (byte)addresses.Length };
        var sum = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(sum, Adler(target));
        body.AddRange(sum);
        body.AddRange(data);
        body.AddRange(instructions);
        body.AddRange(addresses);
        p.Add((byte)body.Count);
        p.AddRange(body);
        return p.ToArray();
    }

    [Fact]
    public void Vcdiff_add_run_copy_and_address_cache()
    {
        var target = "abcdefgh!!ZZZZZcdefcdef"u8.ToArray();
        // COPY 8 (SELF) ; ADD 2 ; RUN 5 ; COPY 4 (HERE) ; COPY 4 (cache « same » : même adresse).
        byte[] instructions = [19, 8, 3, 0, 5, 36, 116];
        var here = 36 + 15;
        byte[] addresses = [0, (byte)(here - 2), 2];
        var patch = Vcdiff(target, "!!Z"u8.ToArray(), instructions, addresses, Source.Length);

        Assert.Equal(PatchFormat.Xdelta, RomPatcher.Detect(patch));
        Assert.Equal(target, RomPatcher.Apply(Source, patch));
        var other = Source.ToArray();
        other[3] ^= 1;
        Assert.Contains("n'est pas fait pour cette ROM",
            Assert.Throws<RomPatchException>(() => RomPatcher.Apply(other, patch)).Message);
        Assert.Throws<RomPatchException>(() => RomPatcher.Apply("court"u8.ToArray(), patch));
    }

    /// <summary>Patch produit par xdelta3 3.1.0 (LZMA, cinq fenêtres) sur les données ci-dessous.</summary>
    [Fact]
    public void Vcdiff_reads_a_real_xdelta3_lzma_patch()
    {
        string[] words = ["pikachu ", "evoli ", "ronflex ", "goupix ", "salameche ", "carapuce "];
        static Func<int> Lcg(long seed) => () => (int)((seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF) >> 16);

        var g = Lcg(7);
        var source = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(0, 6000).Select(_ => words[g() % 6]))[..40000]);
        g = Lcg(99);
        var inserted = new List<byte>();
        for (var i = 0; i < 900; i++)
        {
            inserted.AddRange(Encoding.ASCII.GetBytes(words[g() % 6]));
            inserted.Add((byte)(g() & 255));
            inserted.Add((byte)(g() & 255));
        }
        var target = source.ToList();
        target.InsertRange(5000, inserted);
        for (var i = 0; i < 2500; i++) target.AddRange(Encoding.ASCII.GetBytes(words[g() % 6]));

        var patch = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "xdelta3-lzma.xdelta"));
        Assert.Equal(target.ToArray(), RomPatcher.Apply(source, patch));
    }

    [Fact]
    public void Damaged_patches_only_raise_RomPatchException()
    {
        var real = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "xdelta3-lzma.xdelta"));
        var source = new byte[40000];
        var random = new Random(1);
        for (var i = 0; i < 1500; i++)
        {
            var patch = real.ToArray();
            patch[random.Next(4, patch.Length)] = (byte)random.Next(256);
            if (i % 3 == 0) patch = patch[..random.Next(5, patch.Length)];
            try { RomPatcher.Apply(source, patch); }
            catch (RomPatchException) { }
        }
    }

    [Fact]
    public void Unknown_format_oversize_and_same_file_are_refused()
    {
        Assert.Throws<RomPatchException>(() => RomPatcher.Apply(Source, "rien"u8.ToArray()));
        var huge = new List<byte>("BPS1"u8.ToArray());
        huge.AddRange(Num((ulong)Source.Length));
        huge.AddRange(Num(1UL << 40));
        huge.AddRange(Num(0));
        var error = Assert.Throws<RomPatchException>(() => RomPatcher.Apply(Source, Seal(huge, Source, Source)));
        Assert.Contains("512 Mo", error.Message);
        Assert.Throws<RomPatchException>(() => RomPatcher.ApplyFile("a.gba", "p.ips", "a.gba"));
    }

    [Fact]
    public void ApplyFile_writes_the_result()
    {
        var dir = Directory.CreateTempSubdirectory("patch-test").FullName;
        try
        {
            var target = "resultat"u8.ToArray();
            File.WriteAllBytes(Path.Combine(dir, "rom.gba"), Source);
            File.WriteAllBytes(Path.Combine(dir, "p.ups"), Ups(Source, target));
            RomPatcher.ApplyFile(Path.Combine(dir, "rom.gba"), Path.Combine(dir, "p.ups"), Path.Combine(dir, "out.gba"));
            Assert.Equal(target, File.ReadAllBytes(Path.Combine(dir, "out.gba")));
            Assert.Equal(3, Directory.GetFiles(dir).Length);
        }
        finally { Directory.Delete(dir, true); }
    }
}
