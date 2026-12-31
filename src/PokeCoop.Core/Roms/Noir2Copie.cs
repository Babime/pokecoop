namespace PokeCoop.Core.Roms;

/// <summary>
/// Reconnaît la copie de Noir 2 avec les Pokémon de tous les jeux, que PokeCoop fabrique lui-même : elle garde le code du jeu (IREO), mais ni ses numéros, ni ses règles, ni sa sauvegarde.
/// Sa marque est dans une partie de l'en-tête que la console n'utilise pas.
/// </summary>
public static class Noir2Copie
{
    public const int MarkAt = 0xA0;
    public static ReadOnlySpan<byte> Mark => "TOUS"u8;

    /// <summary>Pourquoi la banque refuse ces parties.</summary>
    public const string NoBank = "La banque est fermée pour cette partie : elle joue avec les Pokémon de tous les jeux, et sa sauvegarde a un format que la banque ne connaît pas. Rien n'a été modifié.";

    /// <summary>Reconnaît une sauvegarde de ces parties à son Pokédex agrandi, même sans sa ROM.</summary>
    public static bool IsSave(ReadOnlySpan<byte> save) => save.IndexOf("B2DEXEXT"u8) >= 0;

    /// <summary>Lit seulement l'en-tête. Faux pour un fichier absent ou illisible.</summary>
    public static bool Is(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); Span<byte> head = stackalloc byte[MarkAt + 4];
            return f.ReadAtLeast(head, head.Length, false) == head.Length && head[12..16].SequenceEqual("IREO"u8) && head[MarkAt..].SequenceEqual(Mark);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
