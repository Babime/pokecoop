using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Pokemon.Categories;
using PokeCoop.Pokemon.Experience;
namespace PokeCoop.Pokemon.Jeux;

/// <summary>Reconnaît le menu d'attaque sur l'image du jeu, et dit où écrire l'efficacité.</summary>
public interface IMoveMenu
{
    /// <summary>Boutons visibles, un bit par attaque ; 0 : le menu n'est pas à l'écran.</summary>
    /// <param name="moves">Nombre d'attaques du Pokémon qui joue.</param>
    int Read(ReadOnlySpan<int> pixels, int width, int height, int moves);
    /// <summary>Bord droit, milieu et taille du texte pour l'attaque <paramref name="i"/>, en pixels de l'écran qui porte le menu.</summary>
    (double Right, double Middle, double Size) Tag(int i);
}

/// <summary>
/// Tout ce que PokeCoop sait faire de propre à un jeu : un fichier par jeu dans ce dossier. Ce qui n'est pas redéfini garde le comportement
/// commun. Émeraude française et Noir 2 anglais sont antérieurs à ce registre et restent branchés directement.
/// </summary>
public abstract class GameSupport
{
    /// <summary>Nom du jeu, tel que le suivi et les limites de niveau l'emploient.</summary>
    public abstract string Name { get; }
    /// <summary>Tri rapide sur l'en-tête et la taille, vrai aussi pour une copie mélangée. L'empreinte peut être vide. Le code du jeu se vérifie dans <see cref="Prepare"/> ou en mémoire.</summary>
    public abstract bool Matches(RomIdentity rom);

    /// <summary>Suivi propre au jeu ; null : le lecteur commun de sa génération.</summary>
    public virtual IGameTracker? Tracker(IGameMemory memory, RomIdentity rom) => null;
    /// <summary>La carte est libre pour dessiner les amis ; null : inconnu, on dessine toujours.</summary>
    public virtual bool? FieldClear(IGameMemory memory) => null;
    /// <summary>Limites par badge, puis celle de la Ligue ; null : la table commune.</summary>
    public virtual int[]? LevelCaps => null;

    /// <summary>GBA : copie en mémoire avec les programmes de PokeCoop. Null : le jeu tourne tel quel. Le fichier du joueur n'est jamais touché.</summary>
    /// <param name="active">Faux en partie partagée : rien ne doit changer ce que le jeu exécute.</param>
    public virtual byte[]? Prepare(byte[] rom, bool active) => null;
    public virtual byte[]? Prepare(byte[] rom, bool active, out IGameExperience? experience)
    {
        var copy = Prepare(rom, active);
        experience = Experience(copy != null);
        return copy;
    }
    /// <summary>MultiXP et plafond. Appelé après <see cref="Prepare"/>.</summary>
    /// <param name="prepared">La copie de <see cref="Prepare"/> a pu être faite.</param>
    public virtual IGameExperience? Experience(bool prepared) => null;

    /// <summary>Rassemblement et Unstuck.</summary>
    public virtual ITravelGame? Travel(RomIdentity rom) => null;
    /// <summary>Combat de dresseur à deux.</summary>
    public virtual IDuoGame? Duo(RomIdentity rom, bool prepared) => null;
    /// <summary>Partie partagée : l'état du jeu peut être envoyé maintenant.</summary>
    public virtual bool CanShareState(IGameMemory memory) => true;

    /// <summary>Pourquoi le Repousse permanent n'existe pas ici ; null : il marche.</summary>
    public virtual string? RepelReason(CoreInfo core, bool hasCheats) => "Indisponible pour ce jeu.";
    public virtual string? RepelReason(RomIdentity rom, CoreInfo core, bool hasCheats) => RepelReason(core, hasCheats);
    /// <summary>À chaque image : met le jeu dans l'état demandé.</summary>
    public virtual void SyncRepel(LibretroCore core, bool enabled) { }
    /// <summary>État rapide sans trace du Repousse permanent.</summary>
    public virtual byte[]? CleanSaveState(LibretroCore core, bool enabled) => core.SaveState();

    /// <summary>Catégories modernes : physique ou spéciale selon l'attaque. Son programme est posé par <see cref="Prepare(byte[], bool)"/>. Null : ce jeu garde sa règle.</summary>
    public virtual IMoveSplit? Split => null;

    /// <summary>Efficacité écrite dans le menu d'attaque ; null : dans un panneau à côté.</summary>
    public virtual IMoveMenu? Moves => null;
    /// <summary>Pokémon sauvages d'un lieu lus dans la ROM ; null : les sources communes.</summary>
    public virtual WildZone? Wild(string romPath, string place, string slot, bool mixed) => null;
    /// <summary>Lecteur d'icônes par numéro national ; null : le lecteur commun. Appelé sur le fil d'émulation, une fois la partie lancée ; null tant que ce n'est pas prêt.</summary>
    public virtual Func<ushort, SpriteImage?>? Icons(IGameMemory memory, string romPath) => null;
}

/// <summary>Les jeux qui ont leur propre fichier.</summary>
public static class GameSupports
{
    public static readonly IReadOnlyList<GameSupport> All = [new RougeFeu(), new VertFeuille(), new RadicalRed(), new Noir(), new Noir2Tous()];
    public static GameSupport? For(RomIdentity rom) => All.FirstOrDefault(g => g.Matches(rom));
    public static GameSupport? Named(string name) => All.FirstOrDefault(g => g.Name == name);
    /// <summary>D'après le fichier seul, sans calculer son empreinte.</summary>
    internal static GameSupport? For(string romPath, string gameCode)
    {
        var f = new FileInfo(romPath); if (!f.Exists) return null; using var rom = new RomImage(romPath);
        bool ds = rom.At(12, 4).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(gameCode));
        return For(new(romPath, ds ? GameSystem.NintendoDS : GameSystem.GameBoyAdvance, "", gameCode, rom.At(ds ? 0x1E : 0xBC, 1) is [var r] ? r : 0, f.Length, ""));
    }
}
