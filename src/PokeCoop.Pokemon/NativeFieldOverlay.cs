using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Gba;

namespace PokeCoop.Pokemon;

/// <summary>Vérifie si l'interface native laisse la carte libre pour la surimpression.</summary>
internal static class NativeFieldOverlay
{
    const uint EmeraldControls = 0x03000F2C; // sLockFieldControls, tools/duo-gba/jeux
    internal const uint Black2GameSystem = 0x021410F4; // g_GameSystem, pokebw2 config/b2_us/arm9/symbols.txt
    internal const uint BlackGameSystem = 0x021461C8;  // le même dans Noir français, retrouvé par sa forme : un pointeur vers une fiche dont le 2e mot vaut cette adresse + 8

    /// <summary>Noir 2 anglais rév. 0, randomisé ou non : le randomizer garde ces adresses, et le Repousse vérifie le code avant d'y toucher.</summary>
    internal static bool IsBlack2(RomIdentity rom) => rom is { System: GameSystem.NintendoDS, GameCode: "IREO", Revision: 0 };

    /// <summary>Émeraude française, randomisée ou non : l'adresse est relue dans le code du jeu. L'anglaise d'origine est reconnue à son empreinte.</summary>
    internal static uint EmeraldLock(RomIdentity rom) => EmeraldRom.Is(rom) || IsOriginalEnglish(rom) ? EmeraldControls : 0;

    static bool IsOriginalEnglish(RomIdentity rom) => rom is { System: GameSystem.GameBoyAdvance, GameCode: "BPEE", Revision: 0 } &&
        string.Equals(rom.Sha1, "f3ae088181bf583e55daf962a92bb46f4f1d07b7", StringComparison.OrdinalIgnoreCase);

    internal static bool EmeraldIsClear(IGameMemory memory, uint controls)
    {
        Span<byte> locked = stackalloc byte[1];
        return controls != 0 && memory.Read(controls, locked) && locked[0] == 0;
    }

    internal static bool Black2IsClear(IGameMemory memory) => Gen5IsClear(memory, Black2GameSystem, 0x35);
    /// <summary>Noir français rév. 0 (IRBF).</summary>
    internal static bool BlackIsClear(IGameMemory memory) => Gen5IsClear(memory, BlackGameSystem, 0x31);

    /// <param name="running">Place de eventRunning : la fiche de Noir est plus courte d'un mot.</param>
    static bool Gen5IsClear(IGameMemory memory, uint gameSystem, int running)
    {
        uint system = memory.U32(gameSystem);
        Span<byte> state = stackalloc byte[0x38];
        if (!IsDsPointer(system) || !memory.Read(system, state)) return false;
        // GameSystem (pokebw2 include/system/game/game_system.h).
        // Le fournisseur d'événements et la carte existent. Aucun événement de champ ne tourne,
        // y compris à l'image de fermeture (eventRunning est relevé au début de la boucle).
        return IsDsPointer(BinaryPrimitives.ReadUInt32LittleEndian(state[0x10..]) & ~1u)
            && IsDsPointer(BinaryPrimitives.ReadUInt32LittleEndian(state[0x20..]))
            && BinaryPrimitives.ReadUInt32LittleEndian(state[0x18..]) == 0
            && state[running] == 0;
    }

    static bool IsDsPointer(uint ptr) => ptr is >= 0x02000000 and < 0x02400000;
}
