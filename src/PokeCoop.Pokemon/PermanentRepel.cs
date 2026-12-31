using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Gba;
using PokeCoop.Pokemon.Voyage;

namespace PokeCoop.Pokemon;

/// <summary>Active le filtre natif de niveau sans écrire dans la sauvegarde ni dans les états enregistrés.</summary>
public sealed class PermanentRepel(Jeux.GameSupport? own = null)
{
    // Noir 2 IREO rév. 0, overlay 36, CreateEncounterManager.
    // BL EncounterSave_IsRepelDepleted ; CMP r0,#0 ; BNE (ignorer l'activation du Repousse).
    internal const uint RepelCheck = 0x021A0AEC;
    const uint CallIsDepleted = 0xF978F66D;
    internal const ushort CompareWithZero = 0x2800, CompareWithSelf = 0x4280;
    const ushort SkipActivation = 0xD103;

    public const string CpuOption = "desmume_cpu_mode";
    public const string CpuInterpreter = "interpreter";

    volatile bool _enabled;
    public bool Enabled { get => _enabled; set => _enabled = value; }

    public static string? UnavailableReason(RomIdentity rom, CoreInfo core, bool sharedGame, bool hasCheats)
    {
        if (sharedGame) return "Indisponible en partie partagée.";
        if (Jeux.GameSupports.For(rom) is { } own) return own.RepelReason(rom, core, hasCheats);
        if (EmeraldRom.Is(rom)) return null;                                     // dans la copie de la cartouche : aucun code à remplacer en RAM
        if (hasCheats) return "Indisponible avec des codes de triche actifs.";
        if (!NativeFieldOverlay.IsBlack2(rom)) return $"Indisponible pour ce jeu ou cette version (pris en charge sur Noir 2 anglais et {EmeraldRom.Names}).";
        if (core.Id != "desmume") return "Indisponible avec ce moteur (utilise DeSmuME).";
        return null;
    }

    public static bool Supports(RomIdentity rom, CoreInfo core) =>
        UnavailableReason(rom, core, false, false) == null;

    /// <summary>Synchronise le filtre en RAM avec l'état demandé. Vide le cache JIT uniquement lors d'un changement.</summary>
    public void Sync(LibretroCore core)
    {
        if (own != null) { own.SyncRepel(core, Enabled); return; }
        if (core.Info.Systems.Contains(GameSystem.GameBoyAdvance)) { VoyageGen3.SetRepel(core, Enabled); return; }
        if (core.Info.Id != "desmume") return;
        bool allow = Enabled && !core.NetActive && (!DuoRam.Present(core) || DuoRam.State(core) == DuoPhase.Free);
        Sync(core, allow, () => FlushJit(core));
    }

    internal static void Sync(IGameMemory memory, bool allow, Func<bool> flushJit)
    {
        if (allow)
        {
            if (NativeFieldOverlay.Black2IsClear(memory) && IsExpected(memory, CompareWithZero)
                && memory.W16(RepelCheck + 4, CompareWithSelf) && !flushJit())
                memory.W16(RepelCheck + 4, CompareWithZero);
        }
        else if (IsExpected(memory, CompareWithSelf) && memory.W16(RepelCheck + 4, CompareWithZero))
            flushJit();
    }

    /// <summary>Capture un état de jeu toujours propre (sans la modification en RAM).</summary>
    public byte[]? CleanSaveState(LibretroCore core) => own != null ? own.CleanSaveState(core, Enabled) : CleanSaveState(core, core.SaveState);

    internal static byte[]? CleanSaveState(IGameMemory memory, Func<byte[]?> capture)
    {
        if (VoyageGen3.RepelOn(memory))
        {
            VoyageGen3.SetRepel(memory, false);
            try { return capture(); }
            finally { VoyageGen3.SetRepel(memory, true); }
        }
        bool patched = IsExpected(memory, CompareWithSelf);
        if (patched) memory.W16(RepelCheck + 4, CompareWithZero);
        try { return capture(); }
        finally { if (patched) memory.W16(RepelCheck + 4, CompareWithSelf); }
    }

    static bool FlushJit(LibretroCore core) =>
        core.GetOption(CpuOption) == CpuInterpreter || core.SaveState() is { } state && core.LoadState(state);

    static bool IsExpected(IGameMemory memory, ushort comparison)
    {
        Span<byte> code = stackalloc byte[8];
        return memory.Read(RepelCheck, code)
            && BinaryPrimitives.ReadUInt32LittleEndian(code) == CallIsDepleted
            && BinaryPrimitives.ReadUInt16LittleEndian(code[4..]) == comparison
            && BinaryPrimitives.ReadUInt16LittleEndian(code[6..]) == SkipActivation;
    }
}
