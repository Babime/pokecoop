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
    /// <summary>
    /// Génération 5, CreateEncounterManager : BL EncounterSave_IsRepelDepleted ; CMP r0,#0 ; BNE (ignorer l'activation du Repousse).
    /// Le jeu fait ensuite comme avec l'objet : l'herbe qui bouge, elle, donne toujours son Pokémon.
    /// </summary>
    /// <param name="Check">Adresse de ce BL.</param>
    /// <param name="CallIsDepleted">Ses quatre octets, pour ne rien écrire dans un code inattendu.</param>
    /// <param name="Clear">La carte est libre.</param>
    internal sealed record Gen5(uint Check, uint CallIsDepleted, Func<IGameMemory, bool> Clear);
    /// <summary>Noir 2 IREO rév. 0, overlay 36.</summary>
    internal static readonly Gen5 Black2 = new(0x021A0AEC, 0xF978F66D, NativeFieldOverlay.Black2IsClear);
    /// <summary>Noir 2 agrandi : au même endroit, l'appel passe par le code ajouté, qui répond pareil.</summary>
    internal static readonly Gen5 Black2All = Black2 with { CallIsDepleted = 0xF8EAF65F };
    /// <summary>Noir IRBF rév. 0, overlay 21.</summary>
    internal static readonly Gen5 Black = new(0x021A93A0, 0xF8F4F664, NativeFieldOverlay.BlackIsClear);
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
        if (!hasCheats && !NativeFieldOverlay.IsBlack2(rom)) return $"Indisponible pour ce jeu ou cette version (pris en charge sur Noir 2 anglais, Noir français et {EmeraldRom.Names}).";
        return Gen5Reason(core, hasCheats);
    }
    internal static string? Gen5Reason(CoreInfo core, bool hasCheats) =>
        hasCheats ? "Indisponible avec des codes de triche actifs." : core.Id != "desmume" ? "Indisponible avec ce moteur (utilise DeSmuME)." : null;

    public static bool Supports(RomIdentity rom, CoreInfo core) =>
        UnavailableReason(rom, core, false, false) == null;

    /// <summary>Synchronise le filtre en RAM avec l'état demandé. Vide le cache JIT uniquement lors d'un changement.</summary>
    public void Sync(LibretroCore core)
    {
        if (own != null) { own.SyncRepel(core, Enabled); return; }
        if (core.Info.Systems.Contains(GameSystem.GameBoyAdvance)) { VoyageGen3.SetRepel(core, Enabled); return; }
        SyncGen5(core, Enabled, Black2);
    }
    internal static void SyncGen5(LibretroCore core, bool enabled, Gen5 game)
    {
        if (core.Info.Id != "desmume") return;
        bool allow = enabled && !core.NetActive && (!DuoRam.Present(core) || DuoRam.State(core) == DuoPhase.Free);
        Sync(core, allow, () => FlushJit(core), game);
    }

    internal static void Sync(IGameMemory memory, bool allow, Func<bool> flushJit, Gen5 game)
    {
        if (allow)
        {
            if (game.Clear(memory) && IsExpected(memory, CompareWithZero, game)
                && memory.W16(game.Check + 4, CompareWithSelf) && !flushJit())
                memory.W16(game.Check + 4, CompareWithZero);
        }
        else if (IsExpected(memory, CompareWithSelf, game) && memory.W16(game.Check + 4, CompareWithZero))
            flushJit();
    }

    /// <summary>Capture un état de jeu toujours propre (sans la modification en RAM).</summary>
    public byte[]? CleanSaveState(LibretroCore core) => own != null ? own.CleanSaveState(core, Enabled) : CleanSaveState(core, core.SaveState, Black2);

    internal static byte[]? CleanSaveState(IGameMemory memory, Func<byte[]?> capture, Gen5 game)
    {
        if (VoyageGen3.RepelOn(memory))
        {
            VoyageGen3.SetRepel(memory, false);
            try { return capture(); }
            finally { VoyageGen3.SetRepel(memory, true); }
        }
        bool patched = IsExpected(memory, CompareWithSelf, game);
        if (patched) memory.W16(game.Check + 4, CompareWithZero);
        try { return capture(); }
        finally { if (patched) memory.W16(game.Check + 4, CompareWithSelf); }
    }

    static bool FlushJit(LibretroCore core) =>
        core.GetOption(CpuOption) == CpuInterpreter || core.SaveState() is { } state && core.LoadState(state);

    static bool IsExpected(IGameMemory memory, ushort comparison, Gen5 game)
    {
        Span<byte> code = stackalloc byte[8];
        return memory.Read(game.Check, code)
            && BinaryPrimitives.ReadUInt32LittleEndian(code) == game.CallIsDepleted
            && BinaryPrimitives.ReadUInt16LittleEndian(code[4..]) == comparison
            && BinaryPrimitives.ReadUInt16LittleEndian(code[6..]) == SkipActivation;
    }
}
