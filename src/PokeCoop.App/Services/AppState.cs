using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
using PokeCoop.Core.Storage;
namespace PokeCoop.App.Services;

public enum DsLayout { Vertical, Horizontal, BigTop, BigBottom }
public enum ScreenFilter { None, Scanlines, Crt, Lcd }
public enum HostAccess { Internet, Local, Relay }
public enum LibrarySort { Recent, Name, Console }

public sealed class AppSettings
{
    public string PlayerId { get; set; } = Guid.NewGuid().ToString("N");
    public string Secret { get; set; } = Guid.NewGuid().ToString("N");
    public string PlayerName { get; set; } = "";
    public int Look { get; set; }
    public double Volume { get; set; } = 0.7;
    /// <summary>La musique garde sa vitesse quand le jeu est accéléré ou ralenti.</summary>
    public bool SteadyMusic { get; set; } = true;
    public bool Fullscreen { get; set; }
    public bool IntegerScale { get; set; } = true;
    public DsLayout DsLayout { get; set; } = DsLayout.Vertical;
    public ScreenFilter Filter { get; set; } = ScreenFilter.None;
    public bool ShowNames { get; set; } = true;
    public bool ShareParty { get; set; } = true;
    public bool ShareScreen { get; set; } = true;
    public bool ShareTrack { get; set; } = true;
    public bool PauseInBackground { get; set; }
    public bool Welcomed { get; set; }
    public bool MenuSounds { get; set; } = true;
    public bool AutoCable { get; set; } = true;
    public bool ShowPanel { get; set; } = true;
    public bool Rumble { get; set; } = true;
    public string LastRandomizer { get; set; } = "";
    /// <summary>Configuration du dernier monde créé, au format d'un preset.</summary>
    public string LastWorld { get; set; } = "";
    /// <summary>Vitesse tant que la touche d'accéléré est tenue.</summary>
    public double FastSpeed { get; set; } = 3;
    public bool ShowTimer { get; set; }
    /// <summary>Effet des attaques en combat, d'après la table des types.</summary>
    public bool ShowMatchup { get; set; } = true;
    /// <summary>Fiche de l'adversaire : chaque information se choisit à part.</summary>
    public bool FoeTypes { get; set; } = true;
    public bool FoeWeaknesses { get; set; } = true;
    public bool FoeStats { get; set; }
    public bool FoeEvolutions { get; set; }
    /// <summary>Noms des Pokémon, des types et des lieux en anglais plutôt qu'en français.</summary>
    public bool EnglishNames { get; set; }
    /// <summary>Tableau du défi : ne montre que les liens encore jouables.</summary>
    public bool HideBrokenLinks { get; set; }
    public bool TunnelConsent { get; set; }
    public HostAccess Access { get; set; } = HostAccess.Internet;
    public string RelayUrl { get; set; } = "";
    public Dictionary<string, string> CoreFor { get; set; } = [];
    /// <summary>Dossier où le joueur range ses ROM ; vide : pas encore choisi. PokeCoop le lit et n'y écrit jamais.</summary>
    public string RomFolder { get; set; } = "";
    /// <summary>Empreintes des jeux de ce dossier que le joueur ne veut pas voir.</summary>
    public List<string> HiddenRoms { get; set; } = [];
    public LibrarySort Sort { get; set; }
    public Dictionary<PadButtons, string> Keys { get; set; } = [];
    public Dictionary<PadButtons, PadButtons> Pad { get; set; } = [];
    /// <summary>Touches et boutons physiques qui, tenus, appuient en rafale sur A ou B. Aucun au départ.</summary>
    public Dictionary<PadButtons, string> RapidKeys { get; set; } = [];
    public Dictionary<PadButtons, PadButtons> RapidPad { get; set; } = [];

    [DllImport("user32.dll")] static extern nint GetKeyboardLayout(uint thread);
    /// <summary>Clavier français ou belge : les touches par défaut suivent leur place réelle sur le clavier.</summary>
    public static readonly bool Azerty = ((int)GetKeyboardLayout(0) & 0xFFFF) is 0x040C or 0x080C;
    public static readonly IReadOnlyDictionary<PadButtons, string> DefaultKeys = new Dictionary<PadButtons, string>
    {
        [PadButtons.Up] = "Up", [PadButtons.Down] = "Down", [PadButtons.Left] = "Left", [PadButtons.Right] = "Right",
        [PadButtons.A] = "X", [PadButtons.B] = Azerty ? "W" : "Z", [PadButtons.X] = "S", [PadButtons.Y] = Azerty ? "Q" : "A", [PadButtons.L] = Azerty ? "A" : "Q", [PadButtons.R] = Azerty ? "Z" : "W",
        [PadButtons.Start] = "Return", [PadButtons.Select] = "Back",
    };
    public static readonly PadButtons[] RapidButtons = [PadButtons.A, PadButtons.B];
    public string KeyFor(PadButtons b) => Keys.TryGetValue(b, out var k) ? k : DefaultKeys.GetValueOrDefault(b, "None");
    public PadButtons PadFor(PadButtons b) => Pad.GetValueOrDefault(b, b);
    /// <summary>Le bouton du jeu qui utilisait déjà cette touche prend l'ancienne ; une rafale sur cette touche s'efface.</summary>
    public void BindKey(PadButtons b, string key)
    {
        var old = KeyFor(b);
        foreach (var o in DefaultKeys.Keys) if (o != b && KeyFor(o) == key) Keys[o] = old;
        Keys[b] = key; ClearRapidKeys([key]);
    }
    public void BindPad(PadButtons b, PadButtons button)
    {
        var old = PadFor(b);
        foreach (var o in DefaultKeys.Keys) if (o != b && PadFor(o) == button) Pad[o] = old;
        Pad[b] = button; foreach (var r in RapidPad.Where(r => r.Value == button).Select(r => r.Key).ToArray()) RapidPad.Remove(r);
    }
    /// <summary>En jeu, une touche de rafale ne fait plus que cela, même si un bouton du jeu l'utilisait. Null : plus de rafale.</summary>
    public void BindRapidKey(PadButtons b, string? key) { if (key == null) RapidKeys.Remove(b); else { ClearRapidKeys([key]); RapidKeys[b] = key; } }
    public void BindRapidPad(PadButtons b, PadButtons? button)
    {
        RapidPad.Remove(b); if (button is not { } p) return;
        foreach (var r in RapidPad.Where(r => r.Value == p).Select(r => r.Key).ToArray()) RapidPad.Remove(r);
        RapidPad[b] = p;
    }
    public void ApplyKeys(IReadOnlyDictionary<PadButtons, string> layout) { Keys = new(layout); ClearRapidKeys(DefaultKeys.Keys.Select(KeyFor)); }
    public void ResetControls() { Keys.Clear(); Pad.Clear(); RapidKeys.Clear(); RapidPad.Clear(); }
    void ClearRapidKeys(IEnumerable<string> keys) { foreach (var k in keys) foreach (var r in RapidKeys.Where(r => r.Value == k).Select(r => r.Key).ToArray()) RapidKeys.Remove(r); }
}

/// <summary>Un jeu de la bibliothèque. La ROM reste où le joueur l'a rangée ; seules les versions randomisées ou patchées sont créées par l'application.</summary>
public sealed class GameEntry
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string RomPath { get; set; } = "";
    /// <summary>Fichier du dossier de ROM d'où vient ce jeu (la ROM, ou l'archive .zip qui la contient) ; vide : ajouté à la main.</summary>
    public string Source { get; set; } = "";
    /// <summary>Son fichier n'est plus dans le dossier de ROM : la carte disparaît, les mondes et les sauvegardes restent.</summary>
    public bool Away { get; set; }
    public long Size { get; set; }
    /// <summary>Titre écrit dans l'en-tête de la ROM. Le suivi des jeux Game Boy s'en sert.</summary>
    public string Header { get; set; } = "";
    public GameSystem System { get; set; }
    public string GameCode { get; set; } = "";
    public int Revision { get; set; }
    public string Sha1 { get; set; } = "";
    public string? BaseSha1 { get; set; }
    public long Seed { get; set; }
    public string? RandomizerJson { get; set; }
    /// <summary>Pokémon de tous les jeux et type Fée (<see cref="AllMons"/>). Le mélange est alors vide si le joueur n'en a pas demandé.</summary>
    public bool AllMons { get; set; }
    /// <summary>Numéro de l'outil qui a fait le mélange ; vide pour les plus anciens.</summary>
    public string MixTool { get; set; } = "";
    public string? CoreId { get; set; }
    /// <summary>Défi solo (Nuzlocke). En salon, ce sont les règles de l'hôte.</summary>
    public ChallengeRules? Challenge { get; set; }
    /// <summary>Part d'XP des équipiers en réserve. Zéro désactive le MultiXP.</summary>
    public int MultiXp { get; set; }
    /// <summary>Catégories modernes : chaque attaque est physique ou spéciale, quel que soit son type.</summary>
    public bool MoveSplit { get; set; }
    /// <summary>Nom donné par le joueur à la partie habituelle ; vide : le titre du jeu.</summary>
    public string WorldName { get; set; } = "";
    public string LastPlace { get; set; } = "";
    public int Badges { get; set; } = -1;
    public List<PartyMon> Party { get; set; } = [];
    public List<CheatCode> Cheats { get; set; } = [];
    /// <summary>Mondes de ce jeu, seul ou à plusieurs, retrouvés d'une séance à l'autre.</summary>
    public List<RunEntry> Runs { get; set; } = [];
    /// <summary>Temps et date de la partie habituelle ; les mondes à part ont les leurs.</summary>
    public double PlaySeconds { get; set; }
    public DateTime LastPlayed { get; set; }
    public DateTime Added { get; set; } = DateTime.Now;
    public string? Summary { get; set; }
    [JsonIgnore] public bool Randomized => RandomizerJson != null;
    /// <summary>Le jeu ne peut pas être lancé. Une copie mélangée retirée du disque n'en fait pas partie : elle se refait.</summary>
    [JsonIgnore] public bool Missing => !File.Exists(RomPath) && !Mixes.CanRemake(this);
    [JsonIgnore] public string SystemName => System switch { GameSystem.GameBoy => "Game Boy", GameSystem.GameBoyColor => "Game Boy Color", GameSystem.GameBoyAdvance => "GBA", GameSystem.NintendoDS => "Nintendo DS", _ => "?" };
    [JsonIgnore] public DateTime LastActivity => Runs.Select(r => r.LastPlayed).Append(LastPlayed).Max();
    [JsonIgnore] public string PlayTimeText => Time(PlaySeconds + Runs.Where(r => r.OwnSave).Sum(r => r.PlaySeconds));
    public static string Time(double s) => s < 60 ? "Jamais joué" : $"{(int)(s / 3600)} h {(int)(s / 60) % 60:00}";
    /// <summary>La taille et le titre de l'en-tête sont gardés : le jeu reste reconnu même si son fichier est débranché.</summary>
    public RomIdentity Identity() { Complete(); return new(RomPath, System, Header != "" ? Header : Title, GameCode, Revision, Size, Sha1); }
    /// <summary>Remplit ce que les fiches des versions d'avant n'avaient pas.</summary>
    internal bool Complete()
    {
        if (Size > 0 && Header != "") return false;
        try
        {
            if (!File.Exists(RomPath)) return false; using var f = new FileStream(RomPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); Size = f.Length; var h = new byte[0x150]; f.ReadAtLeast(h, h.Length, false);
            var (at, n) = System switch { GameSystem.GameBoyAdvance => (0xA0, 12), GameSystem.NintendoDS => (0, 12), _ => (0x134, 15) }; Header = new([.. h.Skip(at).Take(n).TakeWhile(c => c != 0).Where(c => c is >= 32 and < 127).Select(c => (char)c)]); if (Header.Trim() == "") Header = "?"; return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
/// <summary>Un monde, créé seul ou dans un salon. Le même identifiant chez chaque participant : n'importe lequel peut rouvrir le salon.</summary>
public sealed class RunEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string HostName { get; set; } = "";
    public ChallengeRules Rules { get; set; } = new();
    /// <summary>Partie à part, commencée de zéro. Sinon, la course se joue sur la sauvegarde habituelle du jeu.</summary>
    public bool OwnSave { get; set; }
    public RandomizerPlan Plan { get; set; } = RandomizerPlan.Off;
    public SpeedRule Speed { get; set; }
    public int TopSpeed { get; set; } = 4;
    /// <summary>Le salon avance au rythme du PC le plus lent.</summary>
    public bool SameSpeed { get; set; }
    /// <summary>Part d'XP fixée par l'hôte pour tous ; -1 : chacun règle la sienne.</summary>
    public int MultiXp { get; set; } = -1;
    /// <summary>Catégories modernes, fixées par l'hôte pour tous ; null : le réglage du jeu.</summary>
    public bool? MoveSplit { get; set; }
    /// <summary>Ordre des joueurs dans le tableau des liens.</summary>
    public string[] Seats { get; set; } = [];
    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime LastPlayed { get; set; }
    public string LastPlace { get; set; } = "";
    public int Badges { get; set; } = -1;
    public List<PartyMon> Party { get; set; } = [];
    /// <summary>Pokémon perdus et fin du défi, d'après le tableau à la dernière séance.</summary>
    public int Falls { get; set; }
    public bool Over { get; set; }
    public double PlaySeconds { get; set; }
    /// <summary>L'identifiant arrive par le réseau et sert de nom de dossier : rien d'autre que des chiffres hexadécimaux.</summary>
    public static bool ValidId(string? id) => id is { Length: >= 8 and <= 32 } && id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
public sealed class CheatCode { public string Name { get; set; } = ""; public string Code { get; set; } = ""; public bool Enabled { get; set; } = true; }

/// <summary>État de l'application : dossiers, réglages, bibliothèque.</summary>
public static class AppState
{
    /// <summary>Presse-papiers, remplaçable pour que les essais automatiques ne touchent pas à celui du joueur.</summary>
    public static Action<string> Copy = System.Windows.Clipboard.SetText;
    /// <summary>Ouvre une page dans le navigateur, remplaçable pour la même raison.</summary>
    public static Action<string> OpenPage = url => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    public static Func<string?> Paste = () => System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : null;

    public static async Task<bool> TryCopy(string text)
    {
        const int clipboardBusy = unchecked((int)0x800401D0);
        const int attempts = 4;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            try { Copy(text); return true; }
            catch (System.Runtime.InteropServices.COMException e)
            {
                if (e.HResult != clipboardBusy || attempt == attempts) return false;
                await Task.Delay(75);
            }
        }
        return false;
    }
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    public static string AppDir { get; } = AppContext.BaseDirectory;
    /// <summary>
    /// Dossier où « portable.txt » et « Données » ont leur place, ou null s'il n'y en a pas. Une copie qui sait se mettre à jour tourne dans
    /// « current », remplacé à chaque version : ses données vont un cran au-dessus. Une copie installée est effacée en entier à la désinstallation : rien n'y va.
    /// </summary>
    internal static string? PortableRoot(string appDir)
    {
        var dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir)); var parent = Path.GetDirectoryName(dir);
        if (parent == null || !Path.GetFileName(dir).Equals("current", StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(parent, "Update.exe"))) return dir;
        return File.Exists(Path.Combine(parent, ".portable")) ? parent : null;
    }
    /// <summary>Mode portable : un fichier "portable.txt" à côté du programme garde tout dans son dossier.</summary>
    public static string DataDir { get; } = Environment.GetEnvironmentVariable("POKECOOP_DATA") is { Length: > 0 } d ? Path.GetFullPath(d)
        : PortableRoot(AppDir) is { } root && File.Exists(Path.Combine(root, "portable.txt")) ? Path.Combine(root, "Données") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PokeCoop");
    public static string RomsDir => Path.Combine(DataDir, "Roms");
    public static string ComponentsDir => Path.Combine(DataDir, "Composants");
    public static PresetStore Presets => new(Path.Combine(DataDir, "Presets"));
    public static string BankDir => Path.Combine(DataDir, "Banque");
    public static string ShotsDir => Path.Combine(DataDir, "Captures");
    public static AppSettings Settings { get; private set; } = new();
    public static List<GameEntry> Library { get; private set; } = [];
    static string LogPath => Path.Combine(DataDir, "journal.txt");

    public static void Load()
    {
        Directory.CreateDirectory(DataDir);
        try { if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 2_000_000) File.Delete(LogPath); } catch (IOException) { }
        LibretroCore.Log = Log;
        Settings = Read<AppSettings>("reglages.json") ?? new(); Library = Read<List<GameEntry>>("bibliotheque.json") ?? [];
        if (Settings.PlayerName == "") Settings.PlayerName = "Dresseur" + Random.Shared.Next(100, 999);
        // Une bibliothèque d'avant : les titres que PokeCoop avait mal choisis (un hack nommé comme son jeu de départ) sont corrigés.
        bool better = false; foreach (var g in Library) { better |= g.Complete(); better |= GameNames.Correct(g); } if (better) SaveLibrary();
        PokeCoop.Pokemon.Names.English = Settings.EnglishNames; SaveSettings(); LibretroCore.Username = Settings.PlayerId[..Math.Min(10, Settings.PlayerId.Length)];
    }
    static T? Read<T>(string name) where T : class
    {
        var p = Path.Combine(DataDir, name); if (!File.Exists(p)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(p), Json); }
        catch (Exception e) when (e is JsonException or IOException) { Log($"{name} illisible : {e.Message}"); try { File.Copy(p, p + ".abime", true); } catch (IOException) { } return null; }
    }
    public static void SaveSettings() => AtomicFile.WriteText(Path.Combine(DataDir, "reglages.json"), JsonSerializer.Serialize(Settings, Json));
    public static void SaveLibrary() => AtomicFile.WriteText(Path.Combine(DataDir, "bibliotheque.json"), JsonSerializer.Serialize(Library, Json));
    static readonly object LogLock = new();
    public static void Log(string s) { try { lock (LogLock) File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss} {s}\n"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    public static string GameDir(GameEntry g) => Path.Combine(DataDir, "Parties", g.Id);
    public static SaveStore Saves(GameEntry g) => new(Path.Combine(GameDir(g), "Sauvegarde"));
    public static string RunDir(GameEntry g, RunEntry r) => RunEntry.ValidId(r.Id) ? Path.Combine(GameDir(g), "Mondes", r.Id) : throw new InvalidDataException("Identifiant de monde invalide.");
    public static SaveStore Saves(GameEntry g, RunEntry? r) => r is { OwnSave: true } ? new(Path.Combine(RunDir(g, r), "Sauvegarde")) : Saves(g);
    public static string CoverPath(GameEntry g) => Path.Combine(GameDir(g), "image.png");

    public static string CorePath(CoreInfo c)
    {
        foreach (var dir in new[] { Environment.GetEnvironmentVariable("POKECOOP_CORES"), Path.Combine(AppDir, "moteurs"), Path.Combine(ComponentsDir, "moteurs") })
            if (dir != null && File.Exists(Path.Combine(dir, c.FileName))) return Path.Combine(dir, c.FileName);
        return Path.Combine(AppDir, "moteurs", c.FileName);
    }
    public static CoreInfo CoreFor(GameEntry g, bool online, RoomMode mode)
    {
        // Seul DeSmuME garde la sauvegarde agrandie de ces parties : melonDS la croit abîmée et repart de zéro.
        if (g.AllMons) return CoreCatalog.Get("desmume");
        if (g.CoreId != null && CoreCatalog.All.FirstOrDefault(c => c.Id == g.CoreId) is { } own && !(online && mode == RoomMode.SharedGame)) return own;
        return CoreCatalog.Default(g.System, online && mode == RoomMode.SharedWorld);
    }

    static readonly object Gate = new();
    /// <summary>Ajoute un jeu choisi par le joueur, où qu'il soit rangé.</summary>
    public static GameEntry AddRom(string path, string? title = null)
    {
        var source = path; path = RomFile.Unpack(path, RomsDir); var id = RomFile.Identify(path); if (Settings.HiddenRoms.Remove(id.Sha1)) SaveSettings();
        var g = Enter(id, title ?? GameNames.For(id, source)); if (g.RomPath != path) { g.RomPath = path; if (g.Source != "" && !RomFolder.Holds(path)) g.Source = ""; } g.Away = false; SaveLibrary(); return g;
    }
    /// <summary>La fiche de cette ROM : celle de la bibliothèque, celle laissée par un jeu retiré, ou une nouvelle.</summary>
    internal static GameEntry Enter(RomIdentity id, string title)
    {
        lock (Gate)
        {
            if (Library.FirstOrDefault(g => g.Sha1 == id.Sha1) is { } known) return known;
            var e = Read<GameEntry>(Path.Combine("Parties", id.Sha1[..12], "fiche.json")) is { } back && back.Sha1 == id.Sha1 ? back : new GameEntry { Id = id.Sha1[..12], Title = title, System = id.System, GameCode = id.GameCode, Revision = id.Revision, Sha1 = id.Sha1 };
            (e.RomPath, e.Source, e.Away, e.Size, e.Header) = (id.Path, "", false, id.Size, id.Title == "" ? "?" : id.Title);
            Library = [.. Library, e]; return e;   // une nouvelle liste : la page qui lit l'ancienne n'est pas dérangée
        }
    }
    /// <summary>Les jeux à montrer, chacun une fois : ni les copies mélangées, qui appartiennent à leur monde, ni ceux dont le fichier est parti du dossier.</summary>
    public static IEnumerable<GameEntry> Games => Library.Where(g => !g.Randomized && !g.Away && !Settings.HiddenRoms.Contains(g.Sha1)).DistinctBy(g => g.Sha1);
    /// <summary>Titre d'un jeu masqué, d'après la fiche laissée dans son dossier.</summary>
    public static string HiddenTitle(string sha1) => Read<GameEntry>(Path.Combine("Parties", sha1[..Math.Min(12, sha1.Length)], "fiche.json"))?.Title ?? "Jeu masqué";
    /// <summary>Les sauvegardes restent sur le disque, et la fiche avec elles : ajouter la même ROM ramène les mondes.</summary>
    public static void Remove(GameEntry g) { AtomicFile.WriteText(Path.Combine(GameDir(g), "fiche.json"), JsonSerializer.Serialize(g, Json)); lock (Gate) Library = [.. Library.Where(x => x != g)]; SaveLibrary(); }
}
