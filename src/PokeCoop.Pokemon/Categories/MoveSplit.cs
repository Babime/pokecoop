using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Gba;
using PokeCoop.Pokemon.Jeux;
namespace PokeCoop.Pokemon.Categories;

/// <summary>Physique ou spéciale selon l'attaque, comme depuis la génération 4, dans un jeu qui le décide par le type.</summary>
public interface IMoveSplit
{
    /// <summary>Avant chaque image : un état rapide peut rapporter l'ancien réglage.</summary>
    void Apply(IGameMemory memory, bool on);
    bool Active(IGameMemory memory);
    /// <summary>Catégorie d'une attaque qui fait des dégâts, quand le réglage est actif.</summary>
    bool Physical(int move);
}

public static class MoveSplits
{
    /// <summary>Le réglage de ce jeu ; null s'il n'existe pas ou si son programme n'a pas pu être posé.</summary>
    /// <param name="copy">La copie préparée pour cette partie.</param>
    public static IMoveSplit? For(GameSupport? support, byte[]? copy) => copy == null ? null : support != null ? support.Split : EmeraldSplit.In(copy) ? EmeraldSplit.Instance : null;
    /// <summary>D'après le fichier du joueur, sans rien préparer.</summary>
    public static bool Offered(RomIdentity rom)
    {
        try { return File.Exists(rom.Path) && (GameSupports.For(rom) is { } own ? own.Split != null : EmeraldRom.Is(rom)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>Émeraude française, randomisée ou non. Programme : tools/categories-gba.</summary>
public sealed class EmeraldSplit : IMoveSplit
{
    internal const uint Place = 0x08FFC000, Setting = 0x0203FFF0, Magic = 0x4C505331; internal const int Room = 0x2000, Moves = 355;
    public static readonly EmeraldSplit Instance = new();
    EmeraldSplit() { }

    /// <summary>Copie avec le programme, ou null si le jeu n'est pas celui attendu.</summary>
    /// <param name="active">Faux en partie partagée : le programme est posé mais jamais appelé.</param>
    public static byte[]? Prepare(byte[] rom, bool active) =>
        EmeraldRom.Of(rom) is { } e && EmeraldRom.Offered(e) ? GbaProgram.Install(rom, Program, Place, Room, Magic, active) : null;
    internal static bool In(byte[] copy) => copy.Length == EmeraldRom.Size && BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan((int)(Place & 0xFFFFFF))) == Magic;

    public void Apply(IGameMemory memory, bool on) { if (memory.U32(Setting) is var now && now != (on ? Magic : 0)) memory.Write(Setting, BitConverter.GetBytes(on ? Magic : 0)); }
    public bool Active(IGameMemory memory) => memory.U32(Setting) == Magic;
    public bool Physical(int move) => move is <= 0 or >= Moves || (Special[move >> 3] >> (move & 7) & 1) == 0;

    static readonly byte[] Program = GbaProgram.Load("categories.bpef.bin");
    /// <summary>La table du programme lui-même : ce que PokeCoop affiche est ce que le jeu calcule. Elle commence par les attaques 0 à 63.</summary>
    static readonly byte[] Special = Program.AsSpan(Program.AsSpan().IndexOf((ReadOnlySpan<byte>)[0x00, 0x20, 0x01, 0x00, 0x00, 0x00, 0xBA, 0xFF]), (Moves + 7) / 8).ToArray();
}
