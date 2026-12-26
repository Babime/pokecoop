using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace PokeCoop.Randomizer;

/// <summary>
/// Correctif appliqué à la copie installée d'UPR-FVX 1.6.3. <c>RandomPointSelector.generateMaxValueBySample</c>
/// estime un maximum avec un <c>new Random()</c> sans graine : avec les palettes aléatoires (2G à 5G), la même
/// graine donne alors une ROM différente environ une fois sur deux. La méthode est remplacée par la valeur exacte
/// que l'échantillonnage approchait : le poids au point (teinte 45, bornes hautes).
/// </summary>
internal static class UprDeterminismFix
{
    private const string Entry = "randompoint/RandomPointSelector.class";

    public static void Apply(string jarPath)
    {
        using var jar = ZipFile.Open(jarPath, ZipArchiveMode.Update);
        var entry = jar.GetEntry(Entry) ?? throw Unexpected();
        byte[] patched;
        using (var input = entry.Open())
        {
            var buffer = new MemoryStream();
            input.CopyTo(buffer);
            patched = Patch(buffer.ToArray());
        }
        entry.Delete();
        using var output = jar.CreateEntry(Entry).Open();
        output.Write(patched);
    }

    private static RandomizerException Unexpected() => new("Le randomizer installé n'a pas le contenu attendu.");

    internal static byte[] Patch(byte[] c)
    {
        int U2(int at) => BinaryPrimitives.ReadUInt16BigEndian(c.AsSpan(at));
        int U4(int at) => BinaryPrimitives.ReadInt32BigEndian(c.AsSpan(at));

        // Table des constantes : on retient les textes et les positions.
        var count = U2(8);
        var offsets = new int[count];
        var texts = new string?[count];
        var p = 10;
        for (var i = 1; i < count; i++)
        {
            offsets[i] = p;
            var tag = c[p];
            if (tag == 1)
            {
                texts[i] = Encoding.UTF8.GetString(c, p + 3, U2(p + 1));
                p += 3 + U2(p + 1);
            }
            else if (tag is 5 or 6)
            {
                p += 9;
                i++;
            }
            else p += tag switch { 7 or 8 or 16 or 19 or 20 => 3, 15 => 4, 3 or 4 or 9 or 10 or 11 or 12 or 17 or 18 => 5, _ => throw Unexpected() };
        }

        int MemberRef(int tag, string name)
        {
            for (var i = 1; i < count; i++)
                if (offsets[i] != 0 && c[offsets[i]] == tag && texts[U2(offsets[U2(offsets[i] + 3)] + 1)] == name)
                    return i;
            throw Unexpected();
        }
        var upperBounds = MemberRef(9, "upperBounds");
        var curveValueAt = MemberRef(10, "curveValueAt");

        p += 6;                  // accès, classe, classe mère
        p += 2 + 2 * U2(p);      // interfaces
        void SkipAttributes()
        {
            var n = U2(p);
            p += 2;
            for (; n > 0; n--) p += 6 + U4(p + 2);
        }
        var fields = U2(p);
        p += 2;
        for (; fields > 0; fields--)
        {
            p += 6;
            SkipAttributes();
        }
        var methods = U2(p);
        p += 2;
        for (; methods > 0; methods--)
        {
            var name = texts[U2(p + 2)];
            p += 6;
            if (name != "generateMaxValueBySample")
            {
                SkipAttributes();
                continue;
            }
            var attributes = U2(p);
            p += 2;
            for (; attributes > 0; attributes--)
            {
                var length = U4(p + 2);
                if (texts[U2(p)] != "Code")
                {
                    p += 6 + length;
                    continue;
                }
                // Même instruction d'appel que l'original (invokevirtual ou invokespecial).
                var code = c.AsSpan(p + 14, U4(p + 10));
                byte invoke = 0;
                for (var i = 0; i + 2 < code.Length; i++)
                    if (code[i] is 0xB6 or 0xB7 && BinaryPrimitives.ReadUInt16BigEndian(code[(i + 1)..]) == curveValueAt)
                        invoke = code[i];
                if (invoke == 0) throw Unexpected();

                byte Hi(int v) => (byte)(v >> 8);
                byte Lo(int v) => (byte)v;
                byte[] body =
                [
                    0x2A, 0x06, 0xBC, 0x07,                                   // this ; new double[3]
                    0x59, 0x03, 0x10, 45, 0x87, 0x52,                         // [0] = 45
                    0x59, 0x04, 0x2A, 0xB4, Hi(upperBounds), Lo(upperBounds), 0x04, 0x31, 0x52, // [1] = upperBounds[1]
                    0x59, 0x05, 0x2A, 0xB4, Hi(upperBounds), Lo(upperBounds), 0x05, 0x31, 0x52, // [2] = upperBounds[2]
                    invoke, Hi(curveValueAt), Lo(curveValueAt), 0xAF,         // return curveValueAt(tableau)
                ];
                // max_stack, max_locals, code, aucune exception ni attribut (pas de saut : pas de StackMapTable).
                byte[] attribute = [0, 10, 0, 2, 0, 0, 0, (byte)body.Length, .. body, 0, 0, 0, 0];
                return [.. c.AsSpan(0, p + 2), 0, 0, 0, (byte)attribute.Length, .. attribute, .. c.AsSpan(p + 6 + length)];
            }
            break;
        }
        throw Unexpected();
    }
}
