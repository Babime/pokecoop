using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PokeCoop.Core.Emulation;
namespace PokeCoop.Core.Roms;

/// <summary>Identité d'une ROM lue dans son en-tête. Aucune ROM n'est fournie : le fichier vient du joueur.</summary>
public sealed record RomIdentity(string Path, GameSystem System, string Title, string GameCode, int Revision, long Size, string Sha1)
{
    public string Region => GameCode.Length == 4 ? GameCode[3] switch { 'E' or 'O' => "USA", 'F' => "France", 'P' => "Europe", 'J' => "Japon", 'D' => "Allemagne", 'S' => "Espagne", 'I' => "Italie", 'K' => "Corée", _ => "" } : "";
}

public static class RomFile
{
    public static readonly string[] Extensions = [".gba", ".nds", ".gb", ".gbc"];
    public static readonly string[] PatchExtensions = [".ips", ".bps", ".ups", ".xdelta", ".vcdiff"];

    public static GameSystem Detect(string path, ReadOnlySpan<byte> h)
    {
        if (h.Length >= 0x180 && h[0xC0] == 0x24 && h[0xC1] == 0xFF && h[0xC2] == 0xAE) return GameSystem.NintendoDS;
        if (h.Length >= 0xC0 && h[4] == 0x24 && h[5] == 0xFF && h[6] == 0xAE) return GameSystem.GameBoyAdvance;
        if (h.Length >= 0x150 && h[0x104] == 0xCE && h[0x105] == 0xED && h[0x106] == 0x66) return (h[0x143] & 0x80) != 0 ? GameSystem.GameBoyColor : GameSystem.GameBoy;
        return System.IO.Path.GetExtension(path).ToLowerInvariant() switch
        { ".gba" => GameSystem.GameBoyAdvance, ".nds" => GameSystem.NintendoDS, ".gbc" => GameSystem.GameBoyColor, ".gb" => GameSystem.GameBoy, _ => GameSystem.Unknown };
    }

    public static RomIdentity Identify(string path)
    {
        using var f = File.OpenRead(path);
        var h = new byte[0x200]; int n = f.ReadAtLeast(h, h.Length, false);
        var sys = Detect(path, h.AsSpan(0, n));
        if (sys == GameSystem.Unknown) throw new InvalidDataException("Ce fichier n'est pas une ROM Game Boy, GBA ou DS.");
        var (title, code, rev) = sys switch
        {
            GameSystem.GameBoyAdvance => (Ascii(h, 0xA0, 12), Ascii(h, 0xAC, 4), (int)h[0xBC]),
            GameSystem.NintendoDS => (Ascii(h, 0, 12), Ascii(h, 12, 4), (int)h[0x1E]),
            _ => (Ascii(h, 0x134, 15), "", (int)h[0x14C]),
        };
        f.Position = 0;
        return new(path, sys, title, code, rev, f.Length, Convert.ToHexString(SHA1.HashData(f)).ToLowerInvariant());
    }

    static string Ascii(byte[] h, int o, int n) => new(Encoding.ASCII.GetString(h, o, n).TakeWhile(c => c != 0).Where(c => c is >= ' ' and < (char)127).ToArray());

    /// <summary>Extrait la première ROM d'un .zip vers un dossier ; renvoie le chemin tel quel si ce n'est pas une archive.</summary>
    public static string Unpack(string path, string targetDir)
    {
        if (!System.IO.Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase)) return path;
        using var z = ZipFile.OpenRead(path);
        var e = z.Entries.FirstOrDefault(e => Extensions.Contains(System.IO.Path.GetExtension(e.Name).ToLowerInvariant())) ?? throw new InvalidDataException("Aucune ROM dans cette archive.");
        if (e.Length > 1L << 30) throw new InvalidDataException("ROM trop volumineuse.");
        Directory.CreateDirectory(targetDir);
        var dst = System.IO.Path.Combine(targetDir, System.IO.Path.GetFileName(e.Name)); e.ExtractToFile(dst, true); return dst;
    }
}
