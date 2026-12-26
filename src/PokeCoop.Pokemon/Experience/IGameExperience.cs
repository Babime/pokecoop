using PokeCoop.Core.Emulation;

namespace PokeCoop.Pokemon.Experience;

/// <summary>Game-specific experience adapter. The play session selects policy and calls it before each frame.</summary>
public interface IGameExperience
{
    string GameName { get; }
    string StateRevision { get; }
    int ReadBadges(IGameMemory memory);
    bool Apply(IGameMemory memory, int share, int cap);
    /// <summary>Synchronized game: keep whatever a local state brought inert. Depends on the game memory only.</summary>
    void Silence(IGameMemory memory);
}
