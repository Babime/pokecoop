using System.Buffers.Binary;
using System.Text;
using PKHeX.Core;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;

namespace PokeCoop.Pokemon;

/// <summary>Lit l'icône d'équipe depuis la cartouche du joueur, via les tables de l'en-tête GBA.</summary>
public static class SpeciesIcon
{
    public static SpriteImage? ReadGba(string romPath, ushort nationalDex)
    {
        if (nationalDex is 0 or > 386) return null;
        using var rom = new RomImage(romPath);
        var code = rom.At(0xAC, 3);
        if (!code.SequenceEqual("BPE"u8) && !code.SequenceEqual("BPR"u8) && !code.SequenceEqual("BPG"u8)) return null;

        uint icons = rom.U32(0x138), indexes = rom.U32(0x13C), palettes = rom.U32(0x140);
        if (!rom.IsGba(icons, 412 * 4) || !rom.IsGba(indexes, 412) || !rom.IsGba(palettes, 3 * 8)) return null;
        uint species = nationalDex <= 251 ? nationalDex : FindInternalSpecies(nationalDex);
        if (species == 0 || new Gen3Species(rom, true).Get((ushort)species).Dex != nationalDex) return null;

        var tiles = rom.Gba(rom.Gba32(icons + species * 4), 512);
        byte paletteId = rom.Gba(indexes + species, 1)[0];
        if (paletteId >= 6) return null;
        var palette = rom.Gba(rom.Gba32(palettes + paletteId * 8u), 32);
        if (tiles.IsEmpty || palette.IsEmpty) return null;
        return Decode(tiles, palette);
    }

    /// <summary>Noir 2 en anglais et Noir en français (IREO et IRBF, révision 0). La palette de chaque espèce est dans l'ARM9 chargé par le jeu : null tant qu'il ne l'est pas.</summary>
    public static Func<ushort, SpriteImage?>? ReadGen5(IGameMemory memory, string romPath)
    {
        using var rom = new RomImage(romPath);
        if (rom.At(0x1E, 1) is not [0]) return null;
        // Palettes dans l'ARM9, et première icône de l'archive : Noir 2 a un fichier de plus au début.
        var (table, first) = Encoding.ASCII.GetString(rom.At(0x0C, 4)) switch { "IREO" => (0x0209054Cu, 8), "IRBF" => (0x0209E3F4u, 7), _ => (0u, 0) };
        if (table == 0 || memory.Bytes(table, 650) is not { Length: 650 } paletteIds || paletteIds[1] != 0x11 || paletteIds[4] != 0 || paletteIds[8] != 0x22) return null;
        if (rom.NdsFile("a/0/0/7") is not { } archive) return null;
        var files = RomImage.Narc(archive);
        if (files.Count <= first + 649 * 2) return null;
        var palette = files[0].AsSpan();
        if (palette.Length < 136 || !palette[..4].SequenceEqual("RLCN"u8) || !palette.Slice(16, 4).SequenceEqual("TTLP"u8)) return null;

        var numbers = TousPokemon.Noir2Numeros.Of(romPath);
        return dex =>
        {
            if (numbers != null ? numbers.Id(dex) == 0 : dex is 0 or > 649) return null;
            var (file, palette) = numbers?.Icon(dex) ?? (first + 2 * dex, null);
            int bank = palette ?? paletteIds[dex] & 15;
            if (bank >= 3 || file >= files.Count) return null;
            var icon = files[file].AsSpan();
            if (icon.Length < 560 || !icon[..4].SequenceEqual("RGCN"u8) || !icon.Slice(16, 4).SequenceEqual("RAHC"u8)) return null;
            return Decode(icon.Slice(48, 512), files[0].AsSpan().Slice(40 + bank * 32, 32));
        };
    }

    internal static SpriteImage Decode(ReadOnlySpan<byte> tiles, ReadOnlySpan<byte> palette)
    {
        const int size = 32;
        var pixels = new int[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int tile = (y / 8) * 4 + x / 8;
            int packed = tiles[tile * 32 + (y % 8) * 4 + (x % 8) / 2];
            int index = (packed >> ((x % 2) * 4)) & 15;
            if (index == 0) continue;
            int color = BinaryPrimitives.ReadUInt16LittleEndian(palette[(2 * index)..]);
            int r = (color & 31) * 255 / 31, g = (color >> 5 & 31) * 255 / 31, b = (color >> 10 & 31) * 255 / 31;
            pixels[y * size + x] = unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
        }
        return new(size, size, pixels);
    }

    static uint FindInternalSpecies(ushort dex)
    {
        for (ushort species = 277; species <= 411; species++)
            if (SpeciesConverter.GetNational3(species) == dex) return species;
        return 0;
    }
}
