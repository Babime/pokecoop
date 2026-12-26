namespace PokeCoop.Bank;

public enum MonGender : byte { Male, Female, Genderless }

/// <summary>Description d'un Pokémon pour l'affichage. IV et EV dans l'ordre PV, Att, Déf, Att Spé, Déf Spé, Vit.</summary>
public sealed record BankMon(
    ushort Species, string SpeciesName, string Nickname, int Level, MonGender Gender, bool Shiny, bool IsEgg,
    int HeldItem, string HeldItemName, IReadOnlyList<string> Types, string Ability, string Nature,
    IReadOnlyList<int> IVs, IReadOnlyList<int> EVs, IReadOnlyList<string> Moves,
    string OriginGame, int Generation,
    /// <summary>Format PKHeX des données brutes (PK1 à PK5).</summary>
    string Format,
    byte[] RawData,
    /// <summary>Marqueur libre de la partie d'origine (partie randomisée) ; null = partie normale.</summary>
    string? Origin);

/// <summary>Désigne une case. Container = <see cref="BankContainer"/> ou <see cref="SaveSession.Id"/> ; Box = -1 pour l'équipe.</summary>
public readonly record struct SlotRef(string Container, int Box, int Slot)
{
    public const string BankContainer = "bank";
    public const int PartyBox = -1;
    public static SlotRef Bank(int box, int slot) => new(BankContainer, box, slot);
    public static SlotRef Party(SaveSession save, int slot) => new(save.Id, PartyBox, slot);
    public static SlotRef Pc(SaveSession save, int box, int slot) => new(save.Id, box, slot);
    public bool IsBank => Container == BankContainer;
    public bool IsParty => Box == PartyBox;
}

public sealed record BankBox(string Name, IReadOnlyList<BankMon?> Slots);

public sealed record BankResult(bool Success, string? Error, IReadOnlyList<string> Warnings)
{
    internal static BankResult Ok(IReadOnlyList<string>? warnings = null) => new(true, null, warnings ?? []);
    internal static BankResult Fail(string error) => new(false, error, []);
}

public sealed record HistoryFile(string Path, string Copy, string HashBefore, string HashAfter);
public sealed record HistoryEntry(string Id, DateTimeOffset Time, string Description, IReadOnlyList<HistoryFile> Files);
public sealed record BadEgg(SlotRef Slot, string Reason);

/// <summary>Erreur destinée à l'utilisateur (message en français).</summary>
public sealed class BankException(string message, Exception? inner = null) : Exception(message, inner);
