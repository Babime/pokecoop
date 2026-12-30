using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Voyage;
namespace PokeCoop.Pokemon.Gba;

/// <summary>
/// Pokémon Émeraude anglaise (BPEE v0) et française (BPEF v0), randomisées ou non. Les deux versions partagent les mêmes adresses en
/// mémoire vive ; celles de la cartouche changent. Un jeu reconstruit à partir du code d'Émeraude a ses propres adresses : il est refusé.
/// </summary>
public static class EmeraldRom
{
    /// <param name="Code">Code du jeu dans l'en-tête, qui nomme aussi ses programmes.</param>
    internal sealed record Edition(string Code, int LockControls, int Groups, int Wild, int Growth, int Species, uint RareCandy, uint FieldInput, uint FieldLoop, uint ChooseMove);

    internal static readonly Edition English = new("BPEE", 0x98E54, 0x486578, 0x552D48, 0x31F72C, 0x3203CC, 0x081B7405, 0x08085E05, 0x08085E5D, 0x08057BFD);
    internal static readonly Edition French = new("BPEF", 0x98E64, 0x48B464, 0x557C34, 0x32729C, 0x327F3C, 0x081B7041, 0x08085E15, 0x08085E6D, 0x08057BFD);
    public const string Names = "Émeraude anglaise ou française, randomisée ou non";
    internal const int Size = 0x1000000;

    internal static Edition? ByCode(string code) => code == English.Code ? English : code == French.Code ? French : null;
    // LockPlayerFieldControls, avec l'adresse de sa variable : ldr r1 ; mov r0,#1 ; strb ; bx lr ; .word sLockFieldControls
    static ReadOnlySpan<byte> Lock => [0x01, 0x49, 0x01, 0x20, 0x08, 0x70, 0x70, 0x47, 0x2C, 0x0F, 0x00, 0x03];
    internal static byte[] LockCode => Lock.ToArray();

    internal static Edition? Of(ReadOnlySpan<byte> rom) =>
        rom.Length == Size && rom[0xBC] == 0 && ByCode(System.Text.Encoding.ASCII.GetString(rom.Slice(0xAC, 4))) is { } e && rom.Slice(e.LockControls, Lock.Length).SequenceEqual(Lock) ? e : null;
    internal static Edition? Of(RomIdentity rom)
    {
        if (rom is not { System: GameSystem.GameBoyAdvance, Revision: 0 } || ByCode(rom.GameCode) is not { } e) return null;
        using var image = new RomImage(rom.Path); return image.Length == Size && image.At(e.LockControls, Lock.Length).SequenceEqual(Lock) ? e : null;
    }
    public static bool Is(RomIdentity rom) => Of(rom) != null;

    /// <summary>
    /// Copie avec tous les programmes que ce jeu accepte : MultiXP et plafond, combat à deux, déplacements et Repousse. Null si aucun ne va.
    /// Le fichier du joueur n'est jamais touché.
    /// </summary>
    /// <param name="active">Faux en partie partagée : tout est posé, rien n'est appelé, et chaque joueur exécute exactement le même jeu.</param>
    public static byte[]? Prepare(byte[] rom, bool active, out Gen3Experience? experience)
    {
        experience = null; if (Of(rom) == null) return null; var r = rom;
        if (Gen3Experience.Prepare(r, active, out var xp) is { } a) { r = a; experience = xp; }
        r = DuoRom.Prepare(r, active) ?? r;                                             // après l'expérience : il l'appelle pour chaque joueur
        r = VoyageGen3.Prepare(r, active) ?? r;
        return ReferenceEquals(r, rom) ? null : r;
    }
}
