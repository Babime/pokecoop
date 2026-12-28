using PokeCoop.Core.Emulation;
namespace PokeCoop.Core.Pokemon;

/// <summary>Où en est un déplacement : rien, en attente que le jeu soit libre, carte en train de changer, arrivé.</summary>
public enum TravelPhase : byte { None, Asked, Moving, Arrived }

/// <summary>Un jeu qui sait déplacer le joueur avec son propre changement de carte. Tout ce qui lui est propre reste derrière cette interface.</summary>
public interface ITravelGame
{
    /// <summary>Un endroit donné par un joueur n'a de sens que dans le même jeu.</summary>
    string Id { get; }
    /// <summary>Sur la carte, sans combat, dialogue, menu ni changement de carte en cours.</summary>
    bool Ready(IGameMemory m);
    /// <summary>Pourquoi ce joueur ne peut pas être déplacé depuis cet endroit ; null : il peut.</summary>
    string? Stuck(IGameMemory m);
    /// <summary>Endroit exact du joueur, à envoyer aux autres ; null tant que le jeu n'est pas libre.</summary>
    /// <param name="problem">Pourquoi personne ne pourrait arriver ici ; null : attendre suffit.</param>
    byte[]? Here(IGameMemory m, out string? problem);
    /// <summary>L'endroit reçu existe vraiment dans ce jeu et on peut y arriver.</summary>
    bool Valid(byte[] spot);
    /// <summary>Le dernier Centre Pokémon est connu.</summary>
    bool HasHome(IGameMemory m);
    /// <summary>Demande le départ vers <paramref name="spot"/>, ou vers le dernier Centre Pokémon si null. Faux : ce jeu n'est pas celui attendu.</summary>
    bool Go(IGameMemory m, byte[]? spot);
    TravelPhase Phase(IGameMemory m);
    /// <summary>Oublie un départ qui n'a pas encore eu lieu, ou une arrivée déjà lue.</summary>
    void Clear(IGameMemory m);
}
