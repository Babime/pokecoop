using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PokeCoop.Randomizer;

// Fabrique le paquet Linux dist\Linux\pokecoop_<version>_amd64.deb à partir de dist\PokeCoop, le programme Windows déjà fabriqué
// par tools\publier.ps1 ou tools\livrer.ps1. Marche sous Windows, sans Linux ni compilateur, et ne met rien en ligne.
//   dotnet run -c Release --project tools\PokeCoop.Linux
const string UprLinuxUrl = "https://github.com/upr-fvx/universal-pokemon-randomizer-fvx/releases/download/vFVX1.6.3/UPR_FVX-v1_6_3-Linux_x86.zip";
const string UprLinuxSha256 = "2a84f84d68be25dab1584000ab68587c435b330ab2225ea18ffe330e4909587e";

try
{
    var racine = Racine(); var ici = Path.Combine(racine, "tools", "PokeCoop.Linux"); var programme = Path.Combine(racine, "dist", "PokeCoop"); var sortie = Path.Combine(racine, "dist", "Linux");
    var version = System.Xml.Linq.XDocument.Load(Path.Combine(racine, "Directory.Build.props")).Descendants("Version").Single().Value;
    Verifier(programme, version, ici);

    Directory.CreateDirectory(sortie); var travail = Path.Combine(sortie, "travail"); if (Directory.Exists(travail)) Directory.Delete(travail, true); Directory.CreateDirectory(travail);
    var zipWindows = await Telecharger(RandomizerService.DownloadUrl, RandomizerService.DownloadSha256, sortie);
    var zipLinux = await Telecharger(UprLinuxUrl, UprLinuxSha256, sortie);
    // Le même outil, corrigé de la même façon que chez les joueurs Windows. Seul son Java change.
    var outil = Path.Combine(travail, "outil"); new RandomizerService(outil).InstallFromZip(zipWindows);
    var javaLinux = Path.Combine(travail, "linux"); ZipFile.ExtractToDirectory(zipLinux, javaLinux);

    var p = new Paquet(File.GetLastWriteTimeUtc(Path.Combine(programme, "PokeCoop.dll")));
    p.Dossier("opt/pokecoop/programme", programme);
    p.Dossier("opt/pokecoop/randomizer/java", Path.Combine(javaLinux, "java"), n => n.StartsWith("bin/") || n is "lib/jexec" or "lib/jspawnhelper");
    p.Texte("opt/pokecoop/randomizer/lancer", Path.Combine(ici, "randomizer", "lancer"), true);
    p.Fichier("opt/pokecoop/randomizer/Boot.class", Path.Combine(ici, "randomizer", "Boot.class"));
    p.Dossier("opt/pokecoop/randomizer/composant", outil, garder: n => n == "UPR-FVX.jar" || n.StartsWith("data/"));
    p.Fichier("opt/pokecoop/randomizer/composant/java/bin/java.exe", Path.Combine(ici, "randomizer", "java.exe"));
    p.Donnees("opt/pokecoop/randomizer/version", Encoding.ASCII.GetBytes($"{RandomizerService.ToolVersion} {Sha256(Path.Combine(outil, "UPR-FVX.jar"))} {Sha256(Path.Combine(ici, "randomizer", "java.exe"))}\n"));
    p.Texte("usr/bin/pokecoop", Path.Combine(ici, "paquet", "pokecoop"), true);
    p.Texte("usr/share/applications/pokecoop.desktop", Path.Combine(ici, "paquet", "pokecoop.desktop"));
    p.Texte("usr/share/doc/pokecoop/copyright", Path.Combine(ici, "paquet", "LICENCES-LINUX.txt"));
    foreach (var (taille, png) in Icones(Path.Combine(racine, "src", "PokeCoop.App", "Assets", "pokecoop.ico"))) p.Donnees($"usr/share/icons/hicolor/{taille}x{taille}/apps/pokecoop.png", png);

    var deb = Path.Combine(sortie, $"pokecoop_{version}_amd64.deb");
    p.Ecrire(deb, $"""
        Package: pokecoop
        Version: {version}
        Architecture: amd64
        Maintainer: PokeCoop <https://github.com/Babime/pokecoop/issues>
        Installed-Size: {p.TailleKo}
        Depends: wine64 (>= 8.0) | winehq-stable (>= 8.0) | winehq-devel (>= 8.0) | winehq-staging (>= 8.0), fonts-dejavu-core
        Recommends: zenity, xdg-utils
        Section: games
        Priority: optional
        Homepage: https://github.com/Babime/pokecoop
        Description: Jouer à ses jeux Pokémon à plusieurs, à distance
         Jeux GBA, Game Boy et Nintendo DS, dans un même monde ou sur une même
         partie. Aucun jeu n'est fourni : chaque joueur ajoute ses propres ROM.
         .
         C'est le programme Windows, lancé avec Wine : les joueurs Linux et
         Windows de la même version peuvent jouer ensemble.

        """.ReplaceLineEndings("\n"));
    Directory.Delete(travail, true);
    Console.WriteLine($"Prêt : {deb} ({new FileInfo(deb).Length / 1048576} Mo)\nSHA256 : {Sha256(deb)}\nRien n'est en ligne. Une fois la version {version} publiée pour Windows :\n  gh release upload v{version} \"{deb}\"");
    return 0;
}
catch (Exception e) when (e is RefusException or RandomizerException or HttpRequestException or IOException) { Console.Error.WriteLine("Refusé : " + e.Message); return 1; }

static string Racine()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "PokeCoop.sln"))) return d.FullName;
    throw new RefusException("dossier du projet introuvable.");
}

static void Verifier(string programme, string version, string ici)
{
    var dll = Path.Combine(programme, "PokeCoop.dll");
    if (!File.Exists(dll) || !File.Exists(Path.Combine(programme, "PokeCoop.exe"))) throw new RefusException($"{programme} est vide. Lance d'abord tools\\publier.ps1.");
    // En salon, PokeCoop compare les numéros : le paquet doit porter celui du programme qu'il contient.
    var trouvee = (FileVersionInfo.GetVersionInfo(dll).ProductVersion ?? "").Split('+')[0];
    if (trouvee != version) throw new RefusException($"dist\\PokeCoop contient la version {trouvee}, pas la {version}. Relance tools\\publier.ps1.");
    var interdits = Directory.EnumerateFiles(programme, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".gba" or ".gb" or ".gbc" or ".nds" or ".sav" or ".dsv" or ".state" or ".pdb" || Path.GetFileName(f) is "Update.exe" or "portable.txt").Select(Path.GetFileName).ToArray();
    if (interdits.Length > 0) throw new RefusException("ces fichiers ne doivent pas partir dans le paquet : " + string.Join(", ", interdits));
    foreach (var ligne in File.ReadLines(Path.Combine(programme, "moteurs", "SHA256.txt")).Where(l => l.Length > 66))
        if (Sha256(Path.Combine(programme, "moteurs", ligne[66..].Trim())) != ligne[..64]) throw new RefusException("un moteur ne correspond pas à son empreinte : " + ligne[66..]);
    if (RandomizerService.ToolVersion != "1.6.3") throw new RefusException("le randomizer a changé : remesure les crans avant de continuer (docs/linux.md).");
    foreach (var ligne in File.ReadLines(Path.Combine(ici, "randomizer", "compile.txt")).Where(l => l.Length > 66))
    {
        var octets = File.ReadAllBytes(Path.Combine(ici, "randomizer", ligne[66..].Trim()));
        if (Convert.ToHexString(SHA256.HashData(ligne.TrimEnd().EndsWith(".c") || ligne.TrimEnd().EndsWith(".java") ? Paquet.Unix(octets) : octets)).ToLowerInvariant() != ligne[..64]) throw new RefusException($"{ligne[66..]} a changé : relance randomizer/compiler.sh.");
    }
}

static async Task<string> Telecharger(string url, string sha256, string dossier)
{
    var fichier = Path.Combine(dossier, Path.GetFileName(url));
    if (File.Exists(fichier) && Sha256(fichier) == sha256) return fichier;
    Console.WriteLine("Téléchargement de " + Path.GetFileName(url));
    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
    var octets = await http.GetByteArrayAsync(url);
    if (Convert.ToHexString(SHA256.HashData(octets)).ToLowerInvariant() != sha256) throw new RefusException($"{Path.GetFileName(url)} n'est pas le fichier attendu (empreinte différente).");
    File.WriteAllBytes(fichier, octets); return fichier;
}

static string Sha256(string fichier) { using var f = File.OpenRead(fichier); return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant(); }

/// Les images PNG rangées dans le .ico de Windows.
static IEnumerable<(int Taille, byte[] Png)> Icones(string ico)
{
    var d = File.ReadAllBytes(ico);
    for (int i = 0; i < BitConverter.ToUInt16(d, 4); i++) { int e = 6 + 16 * i, taille = d[e] == 0 ? 256 : d[e], n = BitConverter.ToInt32(d, e + 8), o = BitConverter.ToInt32(d, e + 12); yield return (taille, d[o..(o + n)]); }
}

sealed class RefusException(string message) : Exception(message);

/// <summary>Un .deb : une archive « ar » avec le numéro de format, la fiche du paquet et ses fichiers.</summary>
sealed class Paquet(DateTime date)
{
    readonly SortedDictionary<string, (byte[] Octets, bool Programme)> _fichiers = new(StringComparer.Ordinal);
    public long TailleKo => _fichiers.Values.Sum(f => (f.Octets.Length + 4095L) / 4096 * 4);

    public void Donnees(string nom, byte[] octets, bool programme = false) => _fichiers.Add(nom, (octets, programme));
    public void Fichier(string nom, string source, bool programme = false) => Donnees(nom, File.ReadAllBytes(source), programme);
    /// <summary>Git peut avoir mis des fins de ligne Windows, que les scripts Linux refusent.</summary>
    public void Texte(string nom, string source, bool programme = false) => Donnees(nom, Unix(File.ReadAllBytes(source)), programme);
    public static byte[] Unix(byte[] texte) => texte.Where((o, i) => o != '\r' || i + 1 >= texte.Length || texte[i + 1] != '\n').ToArray();
    public void Dossier(string nom, string source, Func<string, bool>? programme = null, Func<string, bool>? garder = null)
    {
        foreach (var f in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relatif = Path.GetRelativePath(source, f).Replace('\\', '/');
            if (garder?.Invoke(relatif) ?? true) Fichier($"{nom}/{relatif}", f, programme?.Invoke(relatif) ?? false);
        }
    }

    public void Ecrire(string deb, string fiche)
    {
        var sommes = string.Concat(_fichiers.Select(f => $"{Convert.ToHexString(MD5.HashData(f.Value.Octets)).ToLowerInvariant()}  {f.Key}\n"));
        var controle = Tar(new SortedDictionary<string, (byte[], bool)>(StringComparer.Ordinal) { ["control"] = (Encoding.UTF8.GetBytes(fiche), false), ["md5sums"] = (Encoding.UTF8.GetBytes(sommes), false) });
        var neuf = deb + ".neuf";
        using (var s = File.Create(neuf))
        {
            s.Write("!<arch>\n"u8);
            foreach (var (nom, octets) in new[] { ("debian-binary", "2.0\n"u8.ToArray()), ("control.tar.gz", controle), ("data.tar.gz", Tar(_fichiers)) })
            {
                s.Write(Encoding.ASCII.GetBytes($"{nom,-16}{new DateTimeOffset(date).ToUnixTimeSeconds(),-12}{0,-6}{0,-6}{"100644",-8}{octets.Length,-10}`\n"));
                s.Write(octets); if (octets.Length % 2 == 1) s.WriteByte((byte)'\n');
            }
        }
        File.Move(neuf, deb, true);
    }

    byte[] Tar(SortedDictionary<string, (byte[] Octets, bool Programme)> fichiers)
    {
        const UnixFileMode lire = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead, lancer = lire | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        var m = new MemoryStream();
        using (var gz = new GZipStream(m, CompressionLevel.SmallestSize, true))
        using (var tar = new TarWriter(gz, TarEntryFormat.Gnu))
        {
            void Entree(TarEntryType type, string nom, UnixFileMode droits, byte[]? octets)
            {
                var e = new GnuTarEntry(type, "./" + nom) { Mode = droits, ModificationTime = date, UserName = "root", GroupName = "root" };
                if (octets != null) e.DataStream = new MemoryStream(octets);
                tar.WriteEntry(e);
            }
            Entree(TarEntryType.Directory, "", lancer, null); var vus = new HashSet<string>();
            foreach (var (nom, f) in fichiers)
            {
                for (int i = nom.IndexOf('/'); i > 0; i = nom.IndexOf('/', i + 1)) if (vus.Add(nom[..i])) Entree(TarEntryType.Directory, nom[..(i + 1)], lancer, null);
                Entree(TarEntryType.RegularFile, nom, f.Programme ? lancer : lire, f.Octets);
            }
        }
        return m.ToArray();
    }
}
