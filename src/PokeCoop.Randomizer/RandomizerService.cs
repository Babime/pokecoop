using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace PokeCoop.Randomizer;

public sealed record RandomizeResult(string OutputPath, string? LogPath, string Sha1);

/// <summary>Erreur à montrer telle quelle au joueur ; <see cref="Details"/> contient la sortie de l'outil.</summary>
public sealed class RandomizerException(string message, string? details = null, Exception? inner = null) : Exception(message, inner)
{
    public string? Details { get; } = details;
}

/// <summary>Pilote UPR-FVX (GPL-3), installé à part dans <c>componentDir</c>, avec son Java embarqué.</summary>
public sealed class RandomizerService(string componentDir)
{
    /// <summary>Le changer empêche de refaire à l'identique les mélanges déjà joués (voir Mixes) : il faudrait alors garder aussi l'ancien outil.</summary>
    public const string ToolVersion = "1.6.3";
    public const string DownloadUrl =
        "https://github.com/upr-fvx/universal-pokemon-randomizer-fvx/releases/download/vFVX1.6.3/UPR_FVX-v1_6_3-Windows.zip";
    public const long DownloadSize = 41_474_900;
    public const string DownloadSha256 = "43bf2badbaa06b35bdab10ef438a1b2db4a78dd66d2683ec3c60e1f18edc60e9";

    private static readonly string[] RomExtensions = [".gb", ".gbc", ".sgb", ".gba", ".nds"];

    public string ComponentDir { get; } = Path.GetFullPath(componentDir);

    private string JarPath => Path.Combine(ComponentDir, "UPR-FVX.jar");
    private string JavaPath => Path.Combine(ComponentDir, "java", "bin", "java.exe");

    public bool IsInstalled => File.Exists(JarPath) && File.Exists(JavaPath);

    public async Task InstallAsync(IProgress<double>? progress, CancellationToken ct)
    {
        var parent = Path.GetDirectoryName(ComponentDir)!;
        Directory.CreateDirectory(parent);
        var zip = Path.Combine(parent, $".upr-{Guid.NewGuid():N}.zip");
        try
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("PokeCoop");
                using var response = await http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var output = File.Create(zip);
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > DownloadSize) throw new RandomizerException("Le fichier téléchargé n'est pas celui attendu (trop gros).");
                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    progress?.Report(0.9 * total / DownloadSize);
                }
            }
            catch (Exception e) when (e is HttpRequestException or IOException ||
                                      (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                throw new RandomizerException("Le téléchargement du randomizer a échoué. Vérifie ta connexion Internet.", e.Message, e);
            }
            await Task.Run(() => InstallFromZip(zip), ct).ConfigureAwait(false);
            progress?.Report(1);
        }
        finally
        {
            TryDeleteFile(zip);
        }
    }

    /// <summary>Installe depuis un zip officiel déjà présent. L'empreinte est vérifiée : son contenu sera exécuté.</summary>
    public void InstallFromZip(string path)
    {
        using (var stream = File.OpenRead(path))
        {
            var hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (hash != DownloadSha256)
                throw new RandomizerException($"Ce fichier n'est pas le zip officiel d'UPR-FVX {ToolVersion} pour Windows (empreinte différente).");
        }
        var staging = ComponentDir + $".tmp-{Guid.NewGuid():N}";
        try
        {
            ExtractSafely(path, staging);
            UprDeterminismFix.Apply(Path.Combine(staging, "UPR-FVX.jar"));
            if (Directory.Exists(ComponentDir)) Directory.Delete(ComponentDir, true);
            Directory.Move(staging, ComponentDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RandomizerException("Impossible d'installer le randomizer (fichiers utilisés ou dossier protégé).", e.Message, e);
        }
        finally
        {
            TryDeleteDirectory(staging);
        }
    }

    internal static void ExtractSafely(string zipPath, string destination)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(zipPath);
        if (zip.Entries.Sum(e => e.Length) > 1L << 30) throw new RandomizerException("Archive anormalement grosse.");
        Directory.CreateDirectory(root);
        foreach (var entry in zip.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new RandomizerException("Archive refusée : elle tente d'écrire hors du dossier d'installation.");
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(target);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
        }
    }

    public async Task<RandomizeResult> RunAsync(string romPath, string outputPath, RandomizerSettings settings, long seed,
        IProgress<string>? progress, CancellationToken ct)
    {
        if (!IsInstalled) throw new RandomizerException("Le randomizer n'est pas encore installé.");
        romPath = Path.GetFullPath(romPath);
        outputPath = Path.GetFullPath(outputPath);
        if (!File.Exists(romPath)) throw new RandomizerException("ROM introuvable.");
        EnsureDistinct(romPath, outputPath);
        CheckGenerations(romPath, settings);
        var settingsString = settings.ToUprString();

        var outputDir = Path.GetDirectoryName(outputPath)!;
        Directory.CreateDirectory(outputDir);
        var run = Guid.NewGuid().ToString("N");
        var work = Path.Combine(outputDir, $".rnd-{run}");
        // L'outil déballe les ROM DS dans « tmp_<nom de la ROM> » à côté du jar : sans nom unique,
        // deux randomisations simultanées s'écrasent et produisent une ROM différente.
        var copyName = "src" + run;
        var toolTemp = Path.Combine(ComponentDir, "tmp_" + copyName);
        try
        {
            Directory.CreateDirectory(work);
            // Les listes de noms (dresseurs, surnoms) sont lues relativement au dossier courant.
            CopyNameLists(work);
            // La copie sert aussi quand le chemin contient des caractères que Java lit mal.
            var source = romPath;
            var extension = Path.GetExtension(romPath).ToLowerInvariant();
            if (extension == ".nds" || !romPath.All(char.IsAscii))
            {
                source = copyName + extension;
                await Task.Run(() => File.Copy(romPath, Path.Combine(work, source)), ct).ConfigureAwait(false);
            }

            progress?.Report("Randomisation en cours…");
            var (exitCode, console) = await RunJavaAsync(work,
                ["-Xmx2048M", "-Dstdout.encoding=UTF-8", "-Dstderr.encoding=UTF-8", "-jar", JarPath, "cli",
                    "-i", source, "-o", "out", "-S", settingsString, "-z", seed.ToString(System.Globalization.CultureInfo.InvariantCulture), "-l"],
                progress, ct).ConfigureAwait(false);

            var produced = Directory.EnumerateFiles(work, "out.*")
                .FirstOrDefault(f => !f.EndsWith(".log", StringComparison.OrdinalIgnoreCase));
            // L'outil annonce parfois un succès sans rien écrire : seul le fichier produit fait foi.
            if (exitCode != 0 || produced is null || new FileInfo(produced).Length == 0)
                throw new RandomizerException(Explain(console), console);

            var finalPath = WithExtension(outputPath, Path.GetExtension(produced));
            EnsureDistinct(romPath, finalPath);
            string sha1;
            await using (var stream = File.OpenRead(produced))
                sha1 = Convert.ToHexString(await SHA1.HashDataAsync(stream, ct).ConfigureAwait(false)).ToLowerInvariant();
            ct.ThrowIfCancellationRequested();

            string? logPath = null;
            var producedLog = produced + ".log";
            if (File.Exists(producedLog))
            {
                logPath = finalPath + ".log";
                File.Move(producedLog, logPath, true);
            }
            File.Move(produced, finalPath, true);
            progress?.Report("Terminé.");
            return new RandomizeResult(finalPath, logPath, sha1);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            throw new RandomizerException("Impossible d'écrire la ROM randomisée ou de lancer le randomizer (disque plein, fichier ouvert ou dossier protégé ?).", e.Message, e);
        }
        finally
        {
            TryDeleteDirectory(work);
            TryDeleteDirectory(toolTemp);
        }
    }

    private void CopyNameLists(string work)
    {
        var data = Path.Combine(ComponentDir, "data");
        if (!Directory.Exists(data)) return;
        foreach (var folder in Directory.GetDirectories(data))
        {
            if (Path.GetFileName(folder) == "custom_player_graphics") continue;
            var target = Path.Combine(work, "data", Path.GetFileName(folder));
            Directory.CreateDirectory(target);
            foreach (var file in Directory.GetFiles(folder))
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }
    }

    private async Task<(int ExitCode, string Console)> RunJavaAsync(string workDir, string[] args, IProgress<string>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(JavaPath)
        {
            WorkingDirectory = workDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) start.ArgumentList.Add(a);
        // Des options héritées d'une autre installation Java pourraient changer le résultat.
        foreach (var variable in new[] { "JAVA_TOOL_OPTIONS", "_JAVA_OPTIONS", "JDK_JAVA_OPTIONS", "CLASSPATH" })
            start.Environment.Remove(variable);

        var console = new StringBuilder();
        void Line(object _, DataReceivedEventArgs e)
        {
            if (e.Data is null) return;
            // On garde la fin (les erreurs y sont) : l'outil peut écrire des milliers de lignes de débogage.
            lock (console)
            {
                console.AppendLine(e.Data);
                if (console.Length > 64_000) console.Remove(0, console.Length - 32_000);
            }
            if (e.Data.StartsWith("WARNING:", StringComparison.Ordinal)) progress?.Report(e.Data);
        }

        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += Line;
        process.ErrorDataReceived += Line;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        lock (console) return (process.ExitCode, console.ToString());
    }

    internal static string Explain(string console)
    {
        bool Has(string s) => console.Contains(s, StringComparison.Ordinal);
        if (Has("UNSUPPORTED_ROM"))
            return "Le randomizer ne reconnaît pas cette ROM : jeu non géré, version non prise en charge, hack trop modifié ou fichier abîmé.";
        if (Has("ENCRYPTED_ROM")) return "Cette ROM est chiffrée : il faut une copie déchiffrée.";
        if (Has("INVALID_TOO_SHORT")) return "Ce fichier est trop petit pour être une ROM Pokémon.";
        if (Has("; INVALID_")) return "Ce fichier n'est pas une ROM : il faut la décompresser ou appliquer le patch d'abord.";
        if (Has("UNREADABLE")) return "Le randomizer n'arrive pas à lire la ROM.";
        if (Has("OutOfMemoryError") || Has("EXTRA_MEMORY_NOT_AVAILABLE")) return "Pas assez de mémoire libre pour randomiser ce jeu.";
        if (Has("RomOpener.openRomFile"))
            return "Le randomizer n'arrive pas à lire cette ROM : c'est un ROM hack trop différent du jeu d'origine " +
                   "(Radical Red, par exemple, a ses propres options aléatoires en jeu) ou un fichier abîmé.";
        if (Has("Invalid settings")) return "Le randomizer refuse ces réglages.";
        return "Le randomizer n'a pas pu appliquer ces réglages à cette ROM. C'est fréquent avec les ROM hacks ; " +
               "essaie avec moins d'options ou avec le jeu d'origine.";
    }

    private static void CheckGenerations(string romPath, RandomizerSettings settings)
    {
        if (!settings.Bool("limitPokemon")) return;
        if (RomGeneration.Detect(romPath) is not { } generation || generation < 2) return;
        if (!Enumerable.Range(1, generation).Any(g => settings.Bool($"gen{g}")))
            throw new RandomizerException($"La limite de générations exclut tous les Pokémon de ce jeu : coche au moins une génération entre 1 et {generation}.");
    }

    private static void EnsureDistinct(string romPath, string outputPath)
    {
        if (string.Equals(romPath, outputPath, StringComparison.OrdinalIgnoreCase))
            throw new RandomizerException("La ROM randomisée doit avoir un autre nom que la ROM d'origine.");
    }

    private static string WithExtension(string path, string extension)
    {
        var current = Path.GetExtension(path);
        if (current.Equals(extension, StringComparison.OrdinalIgnoreCase)) return path;
        return RomExtensions.Contains(current, StringComparer.OrdinalIgnoreCase)
            ? Path.ChangeExtension(path, extension)
            : path + extension;
    }

    private static void TryDeleteFile(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Génération d'un jeu d'après son en-tête, pour n'afficher que les réglages utiles.</summary>
public static class RomGeneration
{
    public static int? Detect(string romPath)
    {
        var header = new byte[0x150];
        using (var stream = File.OpenRead(romPath))
            if (stream.ReadAtLeast(header, header.Length, false) < header.Length) return null;
        var extension = Path.GetExtension(romPath).ToLowerInvariant();
        string Text(int at, int length) => Encoding.ASCII.GetString(header, at, length);

        if (extension == ".nds")
        {
            var code = Text(0x0C, 3);
            if (code is "ADA" or "APA" or "CPU" or "IPK" or "IPG") return 4;
            if (code is "IRB" or "IRA" or "IRE" or "IRD") return 5;
            return null;
        }
        if (extension == ".gba")
            return Text(0xAC, 3) is "AXV" or "AXP" or "BPE" or "BPR" or "BPG" ? 3 : null;
        if (extension is ".gb" or ".gbc" or ".sgb")
        {
            var title = Text(0x134, 15);
            if (!title.StartsWith("POKEMON", StringComparison.Ordinal) && !title.StartsWith("PM_", StringComparison.Ordinal)) return null;
            return title.Contains("GLD") || title.Contains("SLV") || title.StartsWith("PM_CRYSTAL", StringComparison.Ordinal) ? 2 : 1;
        }
        return null;
    }
}
