namespace PokeCoop.Pokemon.TousPokemon;

/// <summary>Reporte dans la copie ce que le mélangeur a changé dans Noir 2 : trois versions d'un fichier (d'origine, mélangée, agrandie), et les changements de la deuxième vont dans la troisième.</summary>
static class Noir2Melange
{
    /// <summary>Overlay des évolutions : le mélangeur y appelle du code qu'il ajoute à la fin du programme, absent de la copie. Boundless a déjà cette correction (Munja).</summary>
    public const int SkippedOverlay = 284;

    /// <summary>Octet par octet. Pour les fiches de même taille.</summary>
    public static void Bytes(byte[] original, byte[] mixed, byte[] into) { for (int i = 0; i < original.Length && i < mixed.Length && i < into.Length; i++) if (original[i] != mixed[i]) into[i] = mixed[i]; }

    /// <summary>Fiche d'espèce : comme <see cref="Bytes"/>, sans garder le neuvième bit d'un talent qui a changé.</summary>
    public static void Stats(byte[] original, byte[] mixed, byte[] into) { for (int k = 0; k < 3; k++) if (original[24 + k] != mixed[24 + k]) into[53 + k] = 0; Bytes(original, mixed, into); }

    /// <summary>Lignes de six octets : une ligne changée remplace celle de la copie.</summary>
    public static void Rows(byte[] original, byte[] mixed, byte[] into, int size)
    {
        for (int i = 0; i + size <= original.Length && i + size <= mixed.Length && i + size <= into.Length; i += size) if (!original.AsSpan(i, size).SequenceEqual(mixed.AsSpan(i, size))) mixed.AsSpan(i, size).CopyTo(into.AsSpan(i));
    }

    public static byte[] Text(byte[] original, byte[] mixed, byte[] into)
    {
        var a = Gen5Text.Read(original); var m = Gen5Text.Read(mixed); var b = Gen5Text.Read(into); var lines = new Dictionary<int, string>(); for (int i = 0; i < a.Count && i < m.Count && i < b.Count; i++) if (a[i] != m[i]) lines[i] = m[i];
        return lines.Count == 0 ? into : Gen5Text.Replace(into, lines);
    }

    /// <summary>Programme : un morceau changé n'est repris que là où la copie a gardé le code de Noir 2. Rend le nombre de morceaux laissés de côté.</summary>
    public static int Code(byte[] original, byte[] mixed, byte[] into, int from = 0)
    {
        const int gap = 4; int end = Math.Min(original.Length, Math.Min(mixed.Length, into.Length)), left = 0;
        for (int i = from; i < end; i++)
        {
            if (original[i] == mixed[i]) continue; int last = i; for (int k = i + 1; k < end && k <= last + gap; k++) if (original[k] != mixed[k]) last = k; int n = last + 1 - i;
            if (original.AsSpan(i, n).SequenceEqual(into.AsSpan(i, n))) mixed.AsSpan(i, n).CopyTo(into.AsSpan(i)); else left++; i = last;
        }
        return left;
    }
}
