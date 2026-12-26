using PokeCoop.Core.Emulation;
namespace PokeCoop.Core.Pokemon;

/// <summary>Où en est le jeu dans un combat à deux.</summary>
public enum DuoPhase : byte { Free, Asking, Joining, Battle, Ending }
/// <summary>Verdict sur un message venu de l'ami : abîmé, hors sujet à cet instant, à remettre au jeu, ou demande de combat (nouvelle ou retirée).</summary>
public enum DuoCheck : byte { Bad, Ignore, Good, Ask, Cancel }

/// <summary>Un jeu qui sait faire un combat de dresseur à deux. Tout ce qui lui est propre reste derrière cette interface.</summary>
public interface IDuoGame
{
    /// <summary>Deux joueurs ne se battent ensemble que si leurs programmes sont les mêmes.</summary>
    string Id { get; }
    /// <summary>Le programme du combat à deux tourne dans ce jeu.</summary>
    bool Present(IGameMemory m);
    /// <summary>Pose le programme dans un jeu déjà lancé, s'il le faut et si c'est possible. Vrai : le moteur doit relire son état pour en tenir compte.</summary>
    bool Place(IGameMemory m);
    DuoPhase Phase(IGameMemory m);
    /// <summary>Sur la carte, libre, avec un Pokémon en état de se battre.</summary>
    bool Ready(IGameMemory m);
    /// <param name="near">L'ami peut venir, là, maintenant.</param>
    /// <param name="life">Images pendant lesquelles le jeu croit encore à la liaison ; 0 : elle est coupée.</param>
    /// <param name="wait">Images d'attente de la réponse avant de se battre seul.</param>
    void Allow(IGameMemory m, bool trainers, bool leaders, bool near, byte life, ushort wait);
    List<byte[]> Take(IGameMemory m);
    /// <summary>Faux s'il n'y a pas encore la place.</summary>
    bool Give(IGameMemory m, byte[] message);
    DuoCheck Check(IGameMemory m, byte[] message);
    byte[] Refusal(byte[] ask);
}
