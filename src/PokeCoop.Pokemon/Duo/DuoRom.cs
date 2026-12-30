using System.Text;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Gba;
namespace PokeCoop.Pokemon.Duo;

/// <summary>
/// Prépare une copie en mémoire de la ROM avec le programme du combat à deux (source : tools/duo-gba).
/// Le fichier du joueur n'est jamais touché, et l'identité du jeu reste celle de ce fichier.
/// </summary>
public static class DuoRom
{
    const uint Place = 0x08FF4000, Magic = 0x314F5544; internal const int Room = 0x4000;
    // Jeu -> programme.
    static readonly Dictionary<string, string> Programs = new() { ["BPEF"] = "bpef.bin", ["BPEE"] = "bpee.bin" };

    public static bool Known(string code) => Programs.ContainsKey(code) && EmeraldRom.ByCode(code) is { } e && EmeraldRom.Offered(e);
    public static string? CodeOf(ReadOnlySpan<byte> rom) => rom.Length < 0xC0 ? null : Encoding.ASCII.GetString(rom.Slice(0xAC, 4));
    /// <summary>Le jeu est pris en charge et contient bien le code attendu aux points d'accroche.</summary>
    public static bool Supports(byte[] rom) => Prepare(rom) != null;
    public static byte[]? Prepare(byte[] rom) => Prepare(rom, true);
    /// <summary>Pour une partie partagée : même jeu à l'octet près pour ce qui s'exécute.</summary>
    public static byte[]? Quiet(byte[] rom) => Prepare(rom, false);

    internal static byte[] Program(string name) => GbaProgram.Load("duo." + name);

    /// <summary>ROM modifiée, ou null si le jeu n'est pas pris en charge ou a été trop transformé.</summary>
    /// <param name="active">Faux : le programme est posé mais jamais appelé (partie partagée). Un état rapide pris avec lui reste valable.</param>
    public static byte[]? Prepare(byte[] rom, bool active) =>
        rom.Length == EmeraldRom.Size && CodeOf(rom) is { } code && Programs.TryGetValue(code, out var file)
            ? GbaProgram.Install(rom, Program(file), Place, Room, Magic, active, (Gen3Experience.Place, Gen3Experience.Place + Gen3Experience.Room)) : null;
}
