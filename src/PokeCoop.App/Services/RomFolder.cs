using System.IO;
using System.IO.Compression;
using System.Text.Json;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Roms;
using PokeCoop.Core.Storage;
namespace PokeCoop.App.Services;

public enum FolderState { None, Reading, Ready, Absent }
/// <summary>Un fichier du dossier que PokeCoop ne montre pas comme un jeu, et pourquoi.</summary>
public sealed record SkippedFile(string Path, string Why, bool Broken);
/// <summary>Une ROM trouvée dans le dossier. Source : le fichier du joueur, l'archive .zip s'il y en a une.</summary>
public sealed record FoundRom(string Source, RomIdentity Rom);
/// <param name="Busy">Des fichiers étaient encore en cours de copie : il faudra relire.</param>
public sealed record FolderReading(string Folder, FolderState State, IReadOnlyList<FoundRom> Found, IReadOnlyList<SkippedFile> Skipped, bool Busy);

/// <summary>
/// Le dossier de ROM du joueur : lu à l'ouverture et à chaque changement. PokeCoop n'y écrit rien, n'y déplace rien et n'y efface rien.
/// Une empreinte n'est calculée qu'une fois par fichier (même chemin, même taille, même date).
/// </summary>
public static class RomFolder
{
    /// <summary>Fichiers de jeu ou archives que PokeCoop ne sait pas lancer. Le reste (sauvegardes, images, textes) n'est même pas cité.</summary>
    static readonly Dictionary<string, string> Foreign = new(StringComparer.OrdinalIgnoreCase)
    {
        [".3ds"] = "Nintendo 3DS", [".cia"] = "Nintendo 3DS", [".cci"] = "Nintendo 3DS", [".cxi"] = "Nintendo 3DS", [".nsp"] = "Nintendo Switch", [".xci"] = "Nintendo Switch", [".nes"] = "NES", [".sfc"] = "Super Nintendo", [".smc"] = "Super Nintendo",
        [".n64"] = "Nintendo 64", [".z64"] = "Nintendo 64", [".v64"] = "Nintendo 64", [".iso"] = "GameCube ou Wii", [".rvz"] = "GameCube ou Wii", [".wbfs"] = "GameCube ou Wii", [".gcm"] = "GameCube ou Wii", [".7z"] = "archive", [".rar"] = "archive",
    };
    sealed class Known { public string Path { get; set; } = ""; public long Size { get; set; } public long Date { get; set; } public string Rom { get; set; } = ""; public string Sha1 { get; set; } = ""; public GameSystem System { get; set; } public string Title { get; set; } = ""; public string Code { get; set; } = ""; public int Revision { get; set; } public long RomSize { get; set; } public string Why { get; set; } = ""; }

    static string CacheFile => Path.Combine(AppState.DataDir, "empreintes.json");
    /// <summary>Les ROM sorties d'une archive .zip du dossier, chacune dans son coin : deux archives peuvent contenir un fichier du même nom.</summary>
    static string Extracted => Path.Combine(AppState.RomsDir, "Archives");
    static Dictionary<string, Known>? _cache; static readonly object CacheLock = new();
    static Dictionary<string, Known> Cache()
    {
        lock (CacheLock)
        {
            if (_cache != null) return _cache;
            try { if (File.Exists(CacheFile) && JsonSerializer.Deserialize<List<Known>>(File.ReadAllText(CacheFile), AppState.Json) is { } l) return _cache = l.GroupBy(k => k.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase); }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { AppState.Log("[dossier] empreintes : " + e.Message); }
            return _cache = new(StringComparer.OrdinalIgnoreCase);
        }
    }
    /// <summary>Pour les essais : oublie ce qui est en mémoire, comme après un redémarrage.</summary>
    internal static void Forget() { lock (CacheLock) _cache = null; Hashed = 0; }
    /// <summary>Empreintes calculées depuis le lancement.</summary>
    internal static int Hashed;

    static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
    static bool Under(string file, string dir) => dir != "" && Path.GetFullPath(file).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    /// <summary>Ce fichier est dans le dossier du joueur, ou sort d'une de ses archives.</summary>
    public static bool Holds(string file) => file != "" && (Under(file, AppState.Settings.RomFolder) || Under(file, Extracted));

    /// <summary>Pourquoi ce dossier ne convient pas ; null : il convient.</summary>
    public static string? Refuse(string folder)
    {
        if (!Directory.Exists(folder)) return "Ce dossier est introuvable.";
        if (Path.GetPathRoot(Environment.SystemDirectory) is { } root && Same(folder, root) || Same(folder, Environment.GetFolderPath(Environment.SpecialFolder.Windows))) return "C'est le disque de Windows en entier. Choisis le dossier où tu ranges tes ROM.";
        if (Same(folder, AppState.DataDir) || Under(folder, AppState.DataDir)) return "Ce dossier appartient à PokeCoop : il y range tes parties. Choisis celui où tu ranges tes ROM.";
        return null;
    }

    // ---- Lecture (hors du fil d'interface) ------------------------------------------------------
    /// <summary>Lit le dossier et ses sous-dossiers. Aucune exception pour un fichier : il est cité dans les fichiers laissés de côté.</summary>
    /// <param name="step">Numéro du fichier, nombre de fichiers, nom.</param>
    public static FolderReading Read(string folder, Action<int, int, string>? step = null, CancellationToken ct = default)
    {
        if (folder == "") return new("", FolderState.None, [], [], false);
        List<FileInfo> files;
        try
        {
            if (!Directory.Exists(folder)) return new(folder, FolderState.Absent, [], [], false);
            _ = Directory.EnumerateFileSystemEntries(folder).Any();   // un dossier interdit se voit ici, pas en silence
            files = [.. new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden | FileAttributes.ReparsePoint })
                .Where(f => Wanted(f.Extension) && !Under(f.FullName, AppState.DataDir)).OrderBy(f => f.FullName, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[dossier] " + e.Message); return new(folder, FolderState.Absent, [], [], false); }
        var cache = Cache(); var found = new List<FoundRom>(); var skipped = new List<SkippedFile>(); bool busy = false, news = false; int n = 0;
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested(); n++;
            if (Foreign.TryGetValue(f.Extension, out var what)) { skipped.Add(new(f.FullName, what == "archive" ? "Archive que PokeCoop ne sait pas ouvrir : sors-en la ROM, ou refais-la en .zip." : $"Jeu {what}.", false)); continue; }
            try
            {
                f.Refresh(); if (!f.Exists) continue; Known? k; lock (CacheLock) k = cache.GetValueOrDefault(f.FullName);
                if (k == null || k.Size != f.Length || k.Date != f.LastWriteTimeUtc.Ticks || k.Rom != "" && k.Why == "" && !File.Exists(k.Rom))
                {
                    step?.Invoke(n, files.Count, f.Name); k = Examine(f); f.Refresh(); if (!f.Exists) continue; if (f.Length != k.Size || f.LastWriteTimeUtc.Ticks != k.Date) { busy = true; continue; }
                    lock (CacheLock) cache[f.FullName] = k; news = true;
                }
                if (k.Why == Nothing) continue; if (k.Why != "") { skipped.Add(new(f.FullName, k.Why, true)); continue; }
                found.Add(new(f.FullName, new(k.Rom != "" ? k.Rom : f.FullName, k.System, k.Title, k.Code, k.Revision, k.RomSize, k.Sha1)));
            }
            catch (IOException e) when ((e.HResult & 0xFFFF) is 32 or 33) { busy = true; skipped.Add(new(f.FullName, "Fichier utilisé par un autre programme, ou encore en cours de copie. PokeCoop réessaie tout seul.", true)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { skipped.Add(new(f.FullName, e is UnauthorizedAccessException ? "Windows refuse la lecture de ce fichier." : e.Message, true)); }
        }
        if (news) Keep(); if (!Directory.Exists(folder)) return new(folder, FolderState.Absent, [], [], false);   // débranché pendant la lecture
        return new(folder, FolderState.Ready, found, skipped, busy);
    }
    static bool Wanted(string ext) => RomFile.Extensions.Contains(ext.ToLowerInvariant()) || ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) || Foreign.ContainsKey(ext);
    static void Keep() { try { lock (CacheLock) AtomicFile.WriteText(CacheFile, JsonSerializer.Serialize(_cache!.Values.ToList(), AppState.Json)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[dossier] " + e.Message); } }

    const string Nothing = "-";
    /// <summary>Calcule l'empreinte d'un fichier. Une archive sans ROM n'intéresse personne : elle n'est pas citée.</summary>
    static Known Examine(FileInfo f)
    {
        var k = new Known { Path = f.FullName, Size = f.Length, Date = f.LastWriteTimeUtc.Ticks }; var path = f.FullName;
        if (f.Length == 0) { k.Why = "Fichier vide."; return k; }
        try
        {
            if (f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using (var z = ZipFile.OpenRead(path)) if (!z.Entries.Any(e => RomFile.Extensions.Contains(Path.GetExtension(e.Name).ToLowerInvariant()))) { k.Why = Nothing; return k; }
                path = k.Rom = RomFile.Unpack(path, Path.Combine(Extracted, Crc32.Of(System.Text.Encoding.UTF8.GetBytes(f.FullName.ToLowerInvariant())).ToString("x8")));
            }
            if (!Genuine(path)) { k.Why = "Ce n'est pas une ROM Game Boy, GBA ou DS, ou le fichier est abîmé."; return k; }
            var id = RomFile.Identify(path); Interlocked.Increment(ref Hashed); (k.Sha1, k.System, k.Title, k.Code, k.Revision, k.RomSize) = (id.Sha1, id.System, id.Title, id.GameCode, id.Revision, id.Size); return k;
        }
        catch (InvalidDataException e) { k.Why = f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) ? "Archive abîmée ou illisible." : e.Message; return k; }
    }
    /// <summary>Un fichier qui porte seulement la bonne extension ne suffit pas : la console vérifie elle aussi ces octets.</summary>
    static bool Genuine(string path)
    {
        using var f = File.OpenRead(path); var h = new byte[0x200]; int n = f.ReadAtLeast(h, h.Length, false); if (n < 0x150) return false;
        return h[0xC0] == 0x24 && h[0xC1] == 0xFF || h[4] == 0x24 && h[5] == 0xFF || h[0xB2] == 0x96 || h[0x104] == 0xCE && h[0x105] == 0xED;
    }

    // ---- Mise à jour de la bibliothèque ---------------------------------------------------------
    /// <summary>
    /// Accorde la bibliothèque avec ce qui a été lu. Un jeu vu deux fois garde une seule fiche. Un jeu dont le fichier est parti est caché, sa fiche et ses mondes restent.
    /// Si le dossier n'est pas là (disque débranché), rien ne change. Vrai si la bibliothèque a changé.
    /// </summary>
    public static bool Apply(FolderReading r)
    {
        if (r.State != FolderState.Ready) return false; bool changed = false; var seen = new Dictionary<string, FoundRom>();
        foreach (var f in r.Found)
        {
            if (AppState.Settings.HiddenRoms.Contains(f.Rom.Sha1)) continue; var known = AppState.Library.FirstOrDefault(g => g.Sha1 == f.Rom.Sha1); if (known is { Randomized: true }) continue;
            // Deux fichiers pour le même jeu : celui déjà utilisé reste, sinon le premier.
            if (seen.TryGetValue(f.Rom.Sha1, out _) && !(known != null && known.RomPath.Equals(f.Rom.Path, StringComparison.OrdinalIgnoreCase))) continue; seen[f.Rom.Sha1] = f;
        }
        foreach (var f in seen.Values)
        {
            var known = AppState.Library.FirstOrDefault(g => g.Sha1 == f.Rom.Sha1); var g = known ?? AppState.Enter(f.Rom, GameNames.For(f.Rom, f.Source)); changed |= known == null;
            // Une ROM ajoutée à la main et toujours à sa place reste où le joueur l'a mise.
            if (known != null && known.Source == "" && File.Exists(known.RomPath) && !Holds(known.RomPath)) { changed |= known.Away; known.Away = false; continue; }
            if (g.Source == f.Source && g.RomPath == f.Rom.Path && !g.Away) continue;
            (g.Source, g.RomPath, g.Away, g.Size) = (f.Source, f.Rom.Path, false, f.Rom.Size); changed = true;
        }
        foreach (var g in AppState.Library.Where(g => g.Source != "" && !g.Away && !seen.ContainsKey(g.Sha1)).ToList())
        {
            // Un fichier occupé ou illisible n'est pas un fichier parti.
            if (File.Exists(g.Source) && Under(g.Source, r.Folder)) continue; g.Away = true; changed = true;
            if (Under(g.RomPath, Extracted) && !Worlds.Of(g).Any()) try { File.Delete(g.RomPath); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[dossier] " + e.Message); }
        }
        if (changed) AppState.SaveLibrary(); return changed;
    }

    // ---- Surveillance ---------------------------------------------------------------------------
    /// <summary>Résultat de la dernière lecture.</summary>
    public static FolderReading Last { get; private set; } = new("", FolderState.None, [], [], false);
    public static FolderState State { get; private set; }
    /// <summary>« 3 / 9 · nom du fichier » pendant une lecture.</summary>
    public static string Progress { get; private set; } = "";
    /// <summary>Sur le fil d'interface : la bibliothèque (true) ou seulement l'état du dossier (false) a changé.</summary>
    public static event Action<bool>? Changed;
    static FileSystemWatcher? _watch; static CancellationTokenSource? _stop; static SynchronizationContext? _ui; static Timer? _later; static int _run; static bool _reading, _again;

    /// <summary>Choisit un autre dossier, ou aucun. Les jeux de l'ancien quittent l'écran, avec leurs fiches gardées.</summary>
    public static void Choose(string folder)
    {
        AppState.Settings.RomFolder = folder == "" ? "" : Path.GetFullPath(folder); AppState.SaveSettings();
        if (folder == "") { foreach (var g in AppState.Library.Where(g => g.Source != "")) if (File.Exists(g.RomPath)) g.Source = ""; AppState.SaveLibrary(); }   // sans dossier, ses jeux restent comme s'ils avaient été ajoutés à la main
        Start();
    }
    /// <summary>À appeler sur le fil d'interface : lit le dossier puis le surveille.</summary>
    public static void Start()
    {
        Stop(); _ui = SynchronizationContext.Current; if (AppState.Settings.RomFolder == "") { Last = new("", FolderState.None, [], [], false); State = FolderState.None; Changed?.Invoke(false); return; }
        Scan();
    }
    public static void Stop() { _stop?.Cancel(); _stop = null; _watch?.Dispose(); _watch = null; _later?.Dispose(); _later = null; _run++; _reading = _again = false; Progress = ""; }

    /// <summary>Relit le dossier. Une seule lecture à la fois ; une demande pendant ce temps en ajoute une à la suite.</summary>
    public static async void Scan()
    {
        if (_reading) { _again = true; return; } _reading = true; int run = _run; var folder = AppState.Settings.RomFolder; var stop = _stop = new(); if (State is not FolderState.Ready || Last.Folder != folder) { State = FolderState.Reading; Changed?.Invoke(false); }
        FolderReading r; var ui = _ui; long shown = 0;
        try
        {
            r = await Task.Run(() => Read(folder, (n, all, name) => { if (Environment.TickCount64 - shown < 120) return; shown = Environment.TickCount64; ui?.Post(_ => { if (run != _run) return; Progress = $"{n} / {all} · {name}"; Changed?.Invoke(false); }, null); }, stop.Token));
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { AppState.Log("[dossier] " + e); r = new(folder, FolderState.Absent, [], [], false); }
        if (run != _run) return; bool changed = Apply(r); Last = r; State = r.State; Progress = ""; _reading = false; Changed?.Invoke(changed); Watch(folder);
        if (_again) { _again = false; Scan(); return; }
        // Un disque débranché ou une copie en cours : on revient voir. Le reste du temps, Windows prévient.
        if (r.State == FolderState.Absent) After(4000); else if (r.Busy) After(2500); else Pulse(folder);
    }
    static void After(int ms) { int run = _run; _later?.Dispose(); _later = new(_ => _ui?.Post(_ => { if (run == _run) Scan(); }, null), null, ms, Timeout.Infinite); }
    /// <summary>Windows ne prévient pas quand le dossier lui-même est débranché, déplacé ou renommé : un coup d'œil de temps en temps suffit.</summary>
    static void Pulse(string folder) { int run = _run; _later?.Dispose(); _later = new(_ => { if (!Directory.Exists(folder)) _ui?.Post(_ => { if (run == _run && State == FolderState.Ready) Scan(); }, null); }, null, 3000, 3000); }
    static void Watch(string folder)
    {
        if (State == FolderState.Absent) { _watch?.Dispose(); _watch = null; return; } if (_watch != null) return;
        try
        {
            var w = new FileSystemWatcher(folder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size, InternalBufferSize = 32768 }; int run = _run;
            // Une copie envoie des centaines de signaux : on attend que ça se calme.
            void Soon() => _ui?.Post(_ => { if (run == _run) After(900); }, null);
            w.Created += (_, _) => Soon(); w.Deleted += (_, _) => Soon(); w.Renamed += (_, _) => Soon(); w.Changed += (_, _) => Soon();
            w.Error += (_, _) => _ui?.Post(_ => { if (run != _run) return; _watch?.Dispose(); _watch = null; After(900); }, null); w.EnableRaisingEvents = true; _watch = w;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { AppState.Log("[dossier] surveillance : " + e.Message); }
    }
}
