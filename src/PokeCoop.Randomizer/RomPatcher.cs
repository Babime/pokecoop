using System.Buffers.Binary;

namespace PokeCoop.Randomizer;

public enum PatchFormat { Unknown, Ips, Ups, Bps, Xdelta }

public sealed class RomPatchException(string message) : Exception(message);

/// <summary>Application de patchs IPS, UPS, BPS et xdelta3/VCDIFF. Les patchs sont des données non fiables.</summary>
public static class RomPatcher
{
    public const int MaxSize = 512 * 1024 * 1024;

    private const string WrongRom = "Ce patch n'est pas fait pour cette ROM (vérifie la version et la langue du jeu).";
    private const string Corrupt = "Le fichier de patch est abîmé ou incomplet.";

    public static PatchFormat Detect(ReadOnlySpan<byte> patch)
    {
        if (patch.StartsWith("PATCH"u8)) return PatchFormat.Ips;
        if (patch.StartsWith("UPS1"u8)) return PatchFormat.Ups;
        if (patch.StartsWith("BPS1"u8)) return PatchFormat.Bps;
        if (patch.Length >= 4 && patch[0] == 0xD6 && patch[1] == 0xC3 && patch[2] == 0xC4) return PatchFormat.Xdelta;
        return PatchFormat.Unknown;
    }

    public static byte[] Apply(byte[] rom, byte[] patch)
    {
        ArgumentNullException.ThrowIfNull(rom);
        ArgumentNullException.ThrowIfNull(patch);
        if (rom.Length > MaxSize) throw new RomPatchException("Cette ROM dépasse la taille maximale gérée (512 Mo).");
        try
        {
            return Detect(patch) switch
            {
                PatchFormat.Ips => ApplyIps(rom, patch),
                PatchFormat.Ups => ApplyUps(rom, patch),
                PatchFormat.Bps => ApplyBps(rom, patch),
                PatchFormat.Xdelta => Vcdiff.Apply(rom, patch),
                _ => throw new RomPatchException("Format de patch non reconnu (formats gérés : IPS, UPS, BPS, xdelta)."),
            };
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            throw new RomPatchException(Corrupt);
        }
        catch (OutOfMemoryException)
        {
            throw new RomPatchException("Pas assez de mémoire libre pour appliquer ce patch.");
        }
    }

    public static void ApplyFile(string romPath, string patchPath, string outPath)
    {
        romPath = Path.GetFullPath(romPath);
        patchPath = Path.GetFullPath(patchPath);
        outPath = Path.GetFullPath(outPath);
        if (string.Equals(romPath, outPath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(patchPath, outPath, StringComparison.OrdinalIgnoreCase))
            throw new RomPatchException("Le fichier de sortie doit être différent de la ROM et du patch.");
        var result = Apply(Read(romPath), Read(patchPath));
        var directory = Path.GetDirectoryName(outPath)!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $".patch-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, result);
            File.Move(temp, outPath, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }

        static byte[] Read(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new RomPatchException($"Fichier introuvable : {info.Name}");
            if (info.Length > MaxSize) throw new RomPatchException($"Fichier trop gros (plus de 512 Mo) : {info.Name}");
            return File.ReadAllBytes(path);
        }
    }

    internal static int CheckSize(ulong size) => size <= MaxSize
        ? (int)size
        : throw new RomPatchException("Ce patch produirait un fichier de plus de 512 Mo : refusé.");

    private static byte[] ApplyIps(byte[] rom, byte[] patch)
    {
        // Les décalages IPS tiennent sur 24 bits : un enregistrement ne dépasse jamais ~16,8 Mo.
        var output = new byte[Math.Max(rom.Length, 0x1000000 + 0x10000)];
        rom.CopyTo(output, 0);
        var length = rom.Length;
        var p = 5;
        while (true)
        {
            if (p + 3 > patch.Length) throw new RomPatchException(Corrupt);
            if (patch.AsSpan(p, 3).SequenceEqual("EOF"u8)) break;
            var offset = patch[p] << 16 | patch[p + 1] << 8 | patch[p + 2];
            var size = patch[p + 3] << 8 | patch[p + 4];
            p += 5;
            if (size == 0)
            {
                size = patch[p] << 8 | patch[p + 1];
                output.AsSpan(offset, size).Fill(patch[p + 2]);
                p += 3;
            }
            else
            {
                patch.AsSpan(p, size).CopyTo(output.AsSpan(offset, size));
                p += size;
            }
            length = Math.Max(length, offset + size);
        }
        p += 3;
        // Extension « troncature » : taille finale sur 3 octets après EOF.
        if (patch.Length - p == 3) length = Math.Min(length, patch[p] << 16 | patch[p + 1] << 8 | patch[p + 2]);
        return output[..length];
    }

    /// <summary>Entier à longueur variable des formats UPS et BPS.</summary>
    private static ulong ReadNumber(byte[] data, ref int position, int end)
    {
        ulong value = 0, shift = 1;
        while (true)
        {
            if (position >= end) throw new RomPatchException(Corrupt);
            var x = data[position++];
            checked { value += (ulong)(x & 0x7F) * shift; }
            if ((x & 0x80) != 0) return value;
            checked
            {
                shift <<= 7;
                value += shift;
            }
            if (shift > 1UL << 49) throw new RomPatchException(Corrupt);
        }
    }

    private static (uint Source, uint Target) Footer(byte[] patch)
    {
        if (patch.Length < 4 + 2 + 12) throw new RomPatchException(Corrupt);
        var tail = patch.AsSpan(patch.Length - 12);
        if (BinaryPrimitives.ReadUInt32LittleEndian(tail[8..]) != Crc32.Of(patch.AsSpan(0, patch.Length - 4)))
            throw new RomPatchException(Corrupt);
        return (BinaryPrimitives.ReadUInt32LittleEndian(tail), BinaryPrimitives.ReadUInt32LittleEndian(tail[4..]));
    }

    private static byte[] ApplyUps(byte[] rom, byte[] patch)
    {
        var (sourceCrc, targetCrc) = Footer(patch);
        var end = patch.Length - 12;
        var p = 4;
        var sourceSize = CheckSize(ReadNumber(patch, ref p, end));
        var targetSize = CheckSize(ReadNumber(patch, ref p, end));
        var crc = Crc32.Of(rom);
        int outputSize;
        uint expected;
        if (rom.Length == sourceSize && crc == sourceCrc) (outputSize, expected) = (targetSize, targetCrc);
        else if (rom.Length == targetSize && crc == targetCrc) (outputSize, expected) = (sourceSize, sourceCrc); // retour en arrière
        else throw new RomPatchException(WrongRom);

        var output = new byte[outputSize];
        rom.AsSpan(0, Math.Min(rom.Length, outputSize)).CopyTo(output);
        ulong position = 0;
        while (p < end)
        {
            position = checked(position + ReadNumber(patch, ref p, end));
            byte x;
            do
            {
                if (p >= end) throw new RomPatchException(Corrupt);
                x = patch[p++];
                if (position < (ulong)output.Length) output[(int)position] ^= x;
                position++;
            } while (x != 0);
        }
        if (Crc32.Of(output) != expected) throw new RomPatchException(Corrupt);
        return output;
    }

    private static byte[] ApplyBps(byte[] rom, byte[] patch)
    {
        var (sourceCrc, targetCrc) = Footer(patch);
        var end = patch.Length - 12;
        var p = 4;
        var sourceSize = CheckSize(ReadNumber(patch, ref p, end));
        var targetSize = CheckSize(ReadNumber(patch, ref p, end));
        var metadata = ReadNumber(patch, ref p, end);
        if (metadata > (ulong)(end - p)) throw new RomPatchException(Corrupt);
        p += (int)metadata;
        var crc = Crc32.Of(rom);
        if (rom.Length != sourceSize || crc != sourceCrc)
            throw new RomPatchException(crc == targetCrc && rom.Length == targetSize ? "Ce patch est déjà appliqué à cette ROM." : WrongRom);

        var output = new byte[targetSize];
        int written = 0, sourceAt = 0, targetAt = 0;
        while (p < end)
        {
            var data = ReadNumber(patch, ref p, end);
            var command = (int)(data & 3);
            var length = CheckSize((data >> 2) + 1);
            if (length > output.Length - written) throw new RomPatchException(Corrupt);
            switch (command)
            {
                case 0:
                    rom.AsSpan(written, length).CopyTo(output.AsSpan(written));
                    written += length;
                    break;
                case 1:
                    if (length > end - p) throw new RomPatchException(Corrupt);
                    patch.AsSpan(p, length).CopyTo(output.AsSpan(written));
                    p += length;
                    written += length;
                    break;
                default:
                    var delta = ReadNumber(patch, ref p, end);
                    var move = (long)(delta >> 1) * ((delta & 1) != 0 ? -1 : 1);
                    var from = checked((command == 2 ? sourceAt : targetAt) + move);
                    if (command == 2)
                    {
                        if (from < 0 || from > rom.Length - length) throw new RomPatchException(Corrupt);
                        rom.AsSpan((int)from, length).CopyTo(output.AsSpan(written));
                        written += length;
                        sourceAt = (int)from + length;
                    }
                    else
                    {
                        // Recouvrement voulu (répétition) : copie octet par octet.
                        if (from < 0 || from >= written) throw new RomPatchException(Corrupt);
                        var at = (int)from;
                        for (var i = 0; i < length; i++) output[written++] = output[at++];
                        targetAt = at;
                    }
                    break;
            }
        }
        if (written != output.Length || Crc32.Of(output) != targetCrc) throw new RomPatchException(Corrupt);
        return output;
    }

    /// <summary>VCDIFF (RFC 3284) avec les extensions xdelta3 (en-tête d'application, Adler-32).</summary>
    private static class Vcdiff
    {
        private enum Op : byte { None, Add, Run, Copy }

        private readonly record struct Instruction(Op Op, byte Size, byte Mode);

        private static readonly (Instruction First, Instruction Second)[] Table = BuildTable();

        private ref struct Reader(ReadOnlySpan<byte> data)
        {
            private readonly ReadOnlySpan<byte> _data = data;
            public int Position;
            public readonly bool AtEnd => Position >= _data.Length;

            public byte Byte() => Position < _data.Length ? _data[Position++] : throw new RomPatchException(Corrupt);

            public ReadOnlySpan<byte> Bytes(int count)
            {
                if (count < 0 || count > _data.Length - Position) throw new RomPatchException(Corrupt);
                var result = _data.Slice(Position, count);
                Position += count;
                return result;
            }

            public ulong Number()
            {
                ulong value = 0;
                for (var i = 0; i < 9; i++)
                {
                    var x = Byte();
                    value = value << 7 | (uint)(x & 0x7F);
                    if ((x & 0x80) == 0) return value;
                }
                throw new RomPatchException(Corrupt);
            }

            public int Size() => CheckSize(Number());
        }

        public static byte[] Apply(byte[] rom, byte[] patch)
        {
            var r = new Reader(patch) { Position = 3 };
            if (r.Byte() != 0) throw new RomPatchException("Version VCDIFF non gérée.");
            var header = r.Byte();
            var compressor = (header & 0x01) != 0 ? r.Byte() : (byte)0; // 2 = LZMA ; les autres ne sont refusés que s'ils servent
            if ((header & 0x02) != 0) throw new RomPatchException("Ce patch xdelta utilise une table d'instructions personnalisée, non gérée.");
            if ((header & 0x04) != 0) r.Bytes(r.Size());

            var output = new MemoryStream();
            var sections = new XzSection?[3];
            while (!r.AtEnd) Window(rom, ref r, output, compressor, sections);
            return output.ToArray();
        }

        private static void Window(byte[] rom, ref Reader r, MemoryStream output, byte compressor, XzSection?[] sections)
        {
            var indicator = r.Byte();
            if ((indicator & ~0x07) != 0 || (indicator & 0x03) == 0x03) throw new RomPatchException(Corrupt);
            ReadOnlySpan<byte> segment = default;
            if ((indicator & 0x03) != 0)
            {
                var size = r.Number();
                var start = r.Number();
                var fromSource = (indicator & 0x01) != 0;
                var available = (ulong)(fromSource ? rom.Length : output.Length);
                if (size > available || start > available - size)
                    throw new RomPatchException(fromSource ? WrongRom : Corrupt);
                // Une fenêtre VCD_TARGET est copiée : le tampon de sortie peut être réalloué.
                segment = fromSource
                    ? rom.AsSpan((int)start, (int)size)
                    : output.GetBuffer().AsSpan((int)start, (int)size).ToArray();
            }

            r.Size(); // longueur de l'encodage
            var targetSize = r.Size();
            if ((ulong)targetSize + (ulong)output.Length > MaxSize) CheckSize(ulong.MaxValue);
            var compressed = r.Byte();
            if ((compressed & ~0x07) != 0) throw new RomPatchException(Corrupt);
            if (compressed != 0 && compressor != 2)
                throw new RomPatchException("Ce patch xdelta utilise une compression secondaire (DJW ou FGK) non gérée. " +
                                            "Demande à son auteur une version créée avec « xdelta3 -S none ».");
            int dataLength = r.Size(), instructionLength = r.Size(), addressLength = r.Size();
            uint? adler = (indicator & 0x04) != 0 ? BinaryPrimitives.ReadUInt32BigEndian(r.Bytes(4)) : null;
            var data = Section(r.Bytes(dataLength), compressed, 0, sections);
            var instructions = Section(r.Bytes(instructionLength), compressed, 1, sections);
            var addresses = Section(r.Bytes(addressLength), compressed, 2, sections);

            var target = new byte[targetSize];
            var written = 0;
            Span<int> near = stackalloc int[4];
            var same = new int[3 * 256];
            var nextNear = 0;

            while (!instructions.AtEnd)
            {
                var (first, second) = Table[instructions.Byte()];
                for (var n = 0; n < 2; n++)
                {
                    var instruction = n == 0 ? first : second;
                    if (instruction.Op == Op.None) continue;
                    var size = instruction.Size != 0 ? instruction.Size : instructions.Size();
                    if (size > target.Length - written) throw new RomPatchException(Corrupt);
                    switch (instruction.Op)
                    {
                        case Op.Add:
                            data.Bytes(size).CopyTo(target.AsSpan(written));
                            written += size;
                            break;
                        case Op.Run:
                            target.AsSpan(written, size).Fill(data.Byte());
                            written += size;
                            break;
                        default:
                            var here = (long)segment.Length + written;
                            var mode = instruction.Mode;
                            long address = mode switch
                            {
                                0 => (long)addresses.Number(),
                                1 => here - (long)addresses.Number(),
                                < 6 => near[mode - 2] + (long)addresses.Number(),
                                _ => same[(mode - 6) * 256 + addresses.Byte()],
                            };
                            if (address < 0 || address >= here) throw new RomPatchException(Corrupt);
                            var a = (int)address;
                            near[nextNear] = a;
                            nextNear = (nextNear + 1) % 4;
                            same[a % same.Length] = a;

                            var left = size;
                            if (a < segment.Length)
                            {
                                var count = Math.Min(left, segment.Length - a);
                                segment.Slice(a, count).CopyTo(target.AsSpan(written));
                                written += count;
                                a += count;
                                left -= count;
                            }
                            // Copie dans la fenêtre en cours, avec recouvrement possible.
                            for (var from = a - segment.Length; left > 0; left--) target[written++] = target[from++];
                            break;
                    }
                }
            }
            if (written != target.Length) throw new RomPatchException(Corrupt);
            if (adler is { } expected && Adler32(target) != expected) throw new RomPatchException(WrongRom);
            output.Write(target);
        }

        private static Reader Section(ReadOnlySpan<byte> bytes, byte compressed, int index, XzSection?[] sections)
        {
            if ((compressed & (1 << index)) == 0) return new Reader(bytes);
            var header = new Reader(bytes);
            var size = header.Size();
            return new Reader((sections[index] ??= new XzSection()).Decode(bytes[header.Position..], size));
        }

        private static uint Adler32(ReadOnlySpan<byte> data)
        {
            uint a = 1, b = 0;
            while (data.Length > 0)
            {
                var block = Math.Min(data.Length, 5552);
                foreach (var x in data[..block])
                {
                    a += x;
                    b += a;
                }
                a %= 65521;
                b %= 65521;
                data = data[block..];
            }
            return b << 16 | a;
        }

        /// <summary>Table d'instructions par défaut de la RFC 3284.</summary>
        private static (Instruction, Instruction)[] BuildTable()
        {
            var table = new List<(Instruction, Instruction)>(256);
            static Instruction I(Op op, int size, int mode = 0) => new(op, (byte)size, (byte)mode);
            table.Add((I(Op.Run, 0), default));
            for (var size = 0; size <= 17; size++) table.Add((I(Op.Add, size), default));
            for (var mode = 0; mode < 9; mode++)
            {
                table.Add((I(Op.Copy, 0, mode), default));
                for (var size = 4; size <= 18; size++) table.Add((I(Op.Copy, size, mode), default));
            }
            for (var mode = 0; mode < 6; mode++)
                for (var add = 1; add <= 4; add++)
                    for (var copy = 4; copy <= 6; copy++)
                        table.Add((I(Op.Add, add), I(Op.Copy, copy, mode)));
            for (var mode = 6; mode < 9; mode++)
                for (var add = 1; add <= 4; add++)
                    table.Add((I(Op.Add, add), I(Op.Copy, 4, mode)));
            for (var mode = 0; mode < 9; mode++) table.Add((I(Op.Copy, 4, mode), I(Op.Add, 1)));
            return table.ToArray();
        }
    }
}
