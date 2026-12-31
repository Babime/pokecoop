using System.Buffers.Binary;
using System.Collections.Concurrent;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Gba;

namespace PokeCoop.Pokemon.Jeux;

/// <summary>
/// Les programmes de PokeCoop pour Rouge Feu et Vert Feuille en français, révision 0 (sources : tools/kanto-gba).
/// Chacun est posé seulement si toutes les fonctions du jeu dont il se sert sont exactement celles attendues.
/// </summary>
static class KantoRom
{
    public const int Size = 0x1000000;
    /// <summary>Adresse, dans le code du jeu, du tableau des cartes. La même dans les deux éditions.</summary>
    public const uint MapGroupsPointer = 0x0805532C;
    const uint Cartridge = 0x08000000, CodeEnd = 0x081F0000;
    const int Checked = 16;

    /// <param name="Red">Somme du code de Rouge Feu dont le programme se sert.</param>
    /// <param name="Green">La même pour Vert Feuille.</param>
    internal sealed record Program(string Name, uint Address, int Room, uint Magic, uint Red, uint Green)
    {
        public byte[] Load(string code) => GbaProgram.Load($"jeux.kanto-{Name}-{code}.bin");
        public uint Expected(string code) => code == "bprf" ? Red : Green;
    }

    internal static readonly Program Repel = new("repel", 0x08FFC000, 0x1000, 0x3150524B, 0x6473F01C, 0xB1FC119A);
    internal static readonly Program Travel = new("travel", 0x08FFD000, 0x1000, 0x3254564B, 0xCCE42758, 0xACC6CBA7);
    internal static readonly Program Experience = new("experience", 0x08FF8000, 0x2000, 0x32505850, 0x5FC47B7C, 0x5FC47B7C);
    internal static readonly Program[] Programs = [Repel, Travel, Experience];

    /// <summary>Édition reconnue par l'en-tête : « bprf », « bpgf » ou null.</summary>
    public static string? CodeOf(ReadOnlySpan<byte> rom)
    {
        if (rom.Length != Size || rom[0xBC] != 0) return null;
        var code = rom.Slice(0xAC, 4);
        return code.SequenceEqual("BPRF"u8) ? "bprf" : code.SequenceEqual("BPGF"u8) ? "bpgf" : null;
    }

    /// <summary>Somme du début de chaque fonction du jeu que le programme appelle ou détourne.</summary>
    internal static uint Fingerprint(ReadOnlySpan<byte> rom, ReadOnlySpan<byte> program)
    {
        var addresses = new SortedSet<uint>();
        for (int at = 0; at + 4 <= program.Length; at += 4)
            if (BinaryPrimitives.ReadUInt32LittleEndian(program[at..]) is >= Cartridge + 0x200 and < CodeEnd and var address && (address & 1) != 0)
                addresses.Add(address & ~1u);

        var code = new byte[addresses.Count * Checked];
        int next = 0;
        foreach (uint address in addresses)
            rom.Slice((int)(address - Cartridge), Checked).CopyTo(code.AsSpan(next++ * Checked));
        return Crc32.Of(code);
    }

    static bool Fits(ReadOnlySpan<byte> rom, string code, Program program) => Fingerprint(rom, program.Load(code)) == program.Expected(code);

    static readonly ConcurrentDictionary<(string Path, long Length, DateTime Date, string Name), bool> Known = new();

    /// <summary>Ce fichier de jeu accepte ce programme.</summary>
    public static bool Supports(RomIdentity rom, Program program)
    {
        var file = new FileInfo(rom.Path);
        return file.Exists && Known.GetOrAdd((file.FullName, file.Length, file.LastWriteTimeUtc, program.Name), _ =>
        {
            using var image = new RomImage(rom.Path);
            return image.Length == Size && image.At(0, Size) is var bytes && CodeOf(bytes) is { } code
                && !bytes.Slice((int)(program.Address - Cartridge), program.Room).ContainsAnyExcept((byte)0xFF)
                && Fits(bytes, code, program);
        });
    }

    /// <summary>Copie avec tous les programmes que ce jeu accepte ; null si aucun ne va.</summary>
    public static byte[]? Prepare(byte[] rom, bool active, out HashSet<string> installed)
    {
        installed = [];
        if (CodeOf(rom) is not { } code) return null;
        var copy = rom;
        foreach (var program in Programs)
            if (Fits(rom, code, program)
                && GbaProgram.Install(copy, program.Load(code), program.Address, program.Room, program.Magic, active) is { } next)
            {
                copy = next;
                installed.Add(program.Name);
            }
        return installed.Count > 0 ? copy : null;
    }
}
