using System.Runtime.CompilerServices;
using System.Text.Json;

[assembly: InternalsVisibleTo("PokeCoop.Bank.Tests")]

namespace PokeCoop.Bank;

/// <summary>
/// Banque partagée entre les sauvegardes : bank.json, historique et journal de reprise dans un dossier.
/// Créer l'objet termine (ou annule) une écriture interrompue : à faire au démarrage, avant de lancer un jeu.
/// </summary>
public sealed partial class PokemonBank
{
    public const int SlotsPerBox = 60;
    public const int DefaultBoxCount = 30;
    public const int HistoryLimit = 50;
    const string TempSuffix = ".pkbank-new";

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    internal sealed record BoxData(string Name, Entry?[] Slots);
    sealed record BankFile(int Version, List<BoxData> Boxes);
    sealed record Pending(string Path, byte[] Content, string ExpectedHash);

    readonly string _directory;
    readonly string _file;
    List<BoxData> _boxes = [];
    string _diskHash = "";

    /// <summary>Change dès que le contenu des cases change.</summary>
    internal int ContentVersion { get; private set; }
    /// <summary>Tests : appelé avant chaque remplacement de fichier, pour simuler une coupure.</summary>
    internal Action<int, string>? BeforeReplace { get; set; }

    /// <summary>Message à montrer si une écriture interrompue a été réparée à l'ouverture, sinon null.</summary>
    public string? RecoveryReport { get; private set; }

    public PokemonBank(string directory)
    {
        _directory = Path.GetFullPath(directory);
        _file = Path.Combine(_directory, "bank.json");
        Directory.CreateDirectory(_directory);
        using var _ = Lock();
        RecoveryReport = Recover();
        if (!File.Exists(_file))
        {
            _boxes = Enumerable.Range(1, DefaultBoxCount).Select(i => new BoxData($"Boîte {i}", new Entry?[SlotsPerBox])).ToList();
            var bytes = Serialize(_boxes);
            WriteAtomic(_file, bytes);
        }
        Reload();
    }

    public int BoxCount => _boxes.Count;
    public IReadOnlyList<BankBox> Boxes => Enumerable.Range(0, BoxCount).Select(GetBox).ToArray();
    public BankBox GetBox(int box) => new(_boxes[box].Name, _boxes[box].Slots.Select(e => e is null ? null : Mons.Describe(e)).ToArray());
    public BankMon? Get(int box, int slot) => _boxes[box].Slots[slot] is { } e ? Mons.Describe(e) : null;

    public int AddBox(string? name = null)
    {
        Edit(boxes => boxes.Add(new BoxData(name ?? $"Boîte {boxes.Count + 1}", new Entry?[SlotsPerBox])));
        return BoxCount - 1;
    }

    public void RenameBox(int box, string name) => Edit(boxes => boxes[box] = boxes[box] with { Name = name });

    void Edit(Action<List<BoxData>> change)
    {
        using var _ = Lock();
        Reload();
        var boxes = _boxes.ToList();
        change(boxes);
        var bytes = Serialize(boxes);
        WriteAtomic(_file, bytes);
        _boxes = boxes;
        _diskHash = SaveSession.HashOf(bytes);
    }

    internal Entry?[] SlotsOf(int box) => _boxes[box].Slots;

    void Reload()
    {
        var bytes = File.ReadAllBytes(_file);
        var hash = SaveSession.HashOf(bytes);
        if (hash == _diskHash) return;
        BankFile data;
        try { data = JsonSerializer.Deserialize<BankFile>(bytes, Json) ?? throw new JsonException("vide"); }
        catch (JsonException ex) { throw new BankException($"Fichier de la banque illisible : {_file}. Une copie existe dans l'historique.", ex); }
        // Ne considère le contenu modifié que si les cases ont changé (pas seulement les noms).
        static string Cases(List<BoxData> b) => JsonSerializer.Serialize(b.SelectMany(x => x.Slots));
        if (Cases(_boxes) != Cases(data.Boxes)) ContentVersion++;
        _boxes = data.Boxes;
        _diskHash = hash;
    }

    static byte[] Serialize(List<BoxData> boxes) => JsonSerializer.SerializeToUtf8Bytes(new BankFile(1, boxes), Json);

    // ----- Écriture d'une transaction -----

    internal void Commit(IReadOnlyList<SaveSession> saves, int expectedContent,
        IReadOnlyDictionary<(string Container, int Box), (Entry?[] Before, Entry?[] After)> changes,
        Func<string, int> order, string description)
    {
        using var _ = Lock();
        RecoveryReport = Recover() ?? RecoveryReport;
        Reload();
        if (ContentVersion != expectedContent)
            throw new BankException("La banque a été modifiée entre-temps. Annulez et recommencez l'opération.");

        var writes = new List<(int Order, Pending File)>();
        foreach (var save in saves)
        {
            var mine = changes.Where(c => c.Key.Container == save.Id).ToDictionary(c => c.Key.Box, c => c.Value);
            if (mine.Count == 0) continue;
            EnsureUnchanged(save.Path, save.Hash);
            writes.Add((order(save.Id), new Pending(save.Path, save.Build(mine), save.Hash)));
        }

        var bankChanges = changes.Where(c => c.Key.Container == SlotRef.BankContainer).ToArray();
        if (bankChanges.Length > 0)
        {
            var boxes = _boxes.ToList();
            foreach (var ((_, box), (_, after)) in bankChanges) boxes[box] = boxes[box] with { Slots = after.ToArray() };
            writes.Add((order(SlotRef.BankContainer), new Pending(_file, Serialize(boxes), _diskHash)));
        }

        // Les fichiers qui perdent des Pokémon sont écrits avant ceux qui en gagnent.
        Apply(writes.OrderBy(w => w.Order).Select(w => w.File).ToList(), description);
        Reload();
        foreach (var save in saves)
            if (changes.Keys.Any(k => k.Container == save.Id))
                save.Load(File.ReadAllBytes(save.Path));
    }

    static void EnsureUnchanged(string path, string hash)
    {
        if (!File.Exists(path) || SaveSession.HashOf(File.ReadAllBytes(path)) != hash)
            throw new BankException($"« {Path.GetFileName(path)} » a changé depuis son ouverture (jeu en cours ?). Fermez le jeu, rouvrez la sauvegarde et recommencez. Rien n'a été écrit.");
    }

    void Apply(List<Pending> files, string description)
    {
        if (files.Count == 0) return;

        // 1. Copie de l'état actuel (historique, qui sert aussi à défaire une écriture interrompue).
        var next = History.Select(h => int.Parse(h.Id.Split('_')[0])).DefaultIfEmpty(0).Max() + 1;
        var now = DateTimeOffset.Now;
        var id = $"{next:D8}_{now:yyyyMMdd-HHmmss}";
        var folder = Path.Combine(HistoryRoot, id);
        Directory.CreateDirectory(folder);
        var records = new List<HistoryFile>();
        for (int i = 0; i < files.Count; i++)
        {
            var copy = $"{i}_{Path.GetFileName(files[i].Path)}";
            var before = File.ReadAllBytes(files[i].Path);
            if (SaveSession.HashOf(before) != files[i].ExpectedHash) EnsureUnchanged(files[i].Path, files[i].ExpectedHash);
            WriteAtomic(Path.Combine(folder, copy), before);
            records.Add(new HistoryFile(files[i].Path, copy, files[i].ExpectedHash, SaveSession.HashOf(files[i].Content)));
        }
        var entry = new HistoryEntry(id, now, description, records);

        // 2. Nouveaux contenus à côté des cibles, puis journal : à partir d'ici l'écriture est rejouable.
        foreach (var f in files) WriteDurable(f.Path + TempSuffix, f.Content);
        WriteAtomic(Path.Combine(folder, "entry.json"), JsonSerializer.SerializeToUtf8Bytes(entry, Json));
        WriteAtomic(JournalPath, JsonSerializer.SerializeToUtf8Bytes(entry, Json));

        // 3. Remplacements.
        try
        {
            for (int i = 0; i < files.Count; i++)
            {
                BeforeReplace?.Invoke(i, files[i].Path);
                EnsureUnchanged(files[i].Path, files[i].ExpectedHash);
                File.Move(files[i].Path + TempSuffix, files[i].Path, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BankException)
        {
            RollBack(entry);
            throw ex as BankException ?? new BankException($"Écriture impossible ({ex.Message}). Les fichiers sont restés dans leur état précédent.", ex);
        }
        File.Delete(JournalPath);
        Prune();
    }

    // ----- Reprise -----

    string JournalPath => Path.Combine(_directory, "journal.json");

    string? Recover()
    {
        if (!File.Exists(JournalPath)) return null;
        var entry = JsonSerializer.Deserialize<HistoryEntry>(File.ReadAllBytes(JournalPath), Json)!;
        static string Current(string path) => File.Exists(path) ? SaveSession.HashOf(File.ReadAllBytes(path)) : "";

        // Si rien n'a bougé depuis la coupure, on termine l'écriture ; sinon on revient à l'état d'avant.
        bool canFinish = entry.Files.All(f =>
            Current(f.Path) == f.HashAfter ||
            (Current(f.Path) == f.HashBefore && Current(f.Path + TempSuffix) == f.HashAfter));
        if (!canFinish)
        {
            var kept = RollBack(entry);
            return kept.Count == 0
                ? "Une écriture interrompue a été annulée : un fichier avait changé entre-temps."
                : $"Une écriture interrompue n'a pas pu être entièrement annulée ({string.Join(", ", kept)} a changé depuis). Vérifiez l'historique.";
        }
        foreach (var f in entry.Files)
        {
            if (Current(f.Path) == f.HashBefore) File.Move(f.Path + TempSuffix, f.Path, overwrite: true);
            File.Delete(f.Path + TempSuffix);
        }
        File.Delete(JournalPath);
        return "Une écriture interrompue a été terminée.";
    }

    /// <summary>Remet les fichiers déjà remplacés dans leur état d'avant. Renvoie ceux modifiés par ailleurs (laissés tels quels).</summary>
    List<string> RollBack(HistoryEntry entry)
    {
        var kept = new List<string>();
        foreach (var f in entry.Files)
        {
            var hash = File.Exists(f.Path) ? SaveSession.HashOf(File.ReadAllBytes(f.Path)) : "";
            if (hash == f.HashAfter) WriteAtomic(f.Path, File.ReadAllBytes(Path.Combine(HistoryRoot, entry.Id, f.Copy)));
            else if (hash != f.HashBefore) kept.Add(Path.GetFileName(f.Path));
            File.Delete(f.Path + TempSuffix);
        }
        File.Delete(JournalPath);
        return kept;
    }

    // ----- Historique -----

    string HistoryRoot => Path.Combine(_directory, "history");

    /// <summary>Du plus récent au plus ancien.</summary>
    public IReadOnlyList<HistoryEntry> History
    {
        get
        {
            if (!Directory.Exists(HistoryRoot)) return [];
            var list = new List<HistoryEntry>();
            foreach (var folder in Directory.GetDirectories(HistoryRoot))
            {
                var meta = Path.Combine(folder, "entry.json");
                if (File.Exists(meta)) list.Add(JsonSerializer.Deserialize<HistoryEntry>(File.ReadAllBytes(meta), Json)!);
            }
            return list.OrderByDescending(e => e.Id, StringComparer.Ordinal).ToArray();
        }
    }

    /// <summary>
    /// Revient à l'état précédant ce Commit. Les opérations plus récentes sont défaites aussi (sinon un Pokémon
    /// pourrait exister en double). Les sauvegardes ouvertes doivent ensuite être rouvertes.
    /// </summary>
    /// <param name="overwriteExternalChanges">Écraser même si un fichier a changé depuis (progression de jeu perdue).</param>
    public BankResult Restore(HistoryEntry entry, bool overwriteExternalChanges = false)
    {
        try
        {
            using var _ = Lock();
            RecoveryReport = Recover() ?? RecoveryReport;
            var newer = History.Where(e => string.CompareOrdinal(e.Id, entry.Id) >= 0).ToArray(); // récent -> ancien
            if (newer.Length == 0 || newer[^1].Id != entry.Id) return BankResult.Fail("Cette entrée de l'historique n'existe plus.");

            var targets = new Dictionary<string, (string Copy, string Expected)>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in newer)
                foreach (var f in e.Files)
                {
                    var expected = targets.TryGetValue(f.Path, out var t) ? t.Expected : f.HashAfter; // état laissé par le dernier Commit
                    targets[f.Path] = (Path.Combine(HistoryRoot, e.Id, f.Copy), expected);
                }

            var files = new List<Pending>();
            var warnings = new List<string>();
            foreach (var (path, (copy, expected)) in targets)
            {
                var current = File.Exists(path) ? SaveSession.HashOf(File.ReadAllBytes(path)) : null;
                if (current is null) return BankResult.Fail($"Fichier introuvable : {path}.");
                // La banque peut différer par un simple renommage de boîte.
                if (current != expected && !path.Equals(_file, StringComparison.OrdinalIgnoreCase))
                {
                    if (!overwriteExternalChanges)
                        return BankResult.Fail($"« {Path.GetFileName(path)} » a changé depuis (jeu joué ?). Restaurer effacerait cette progression.");
                    warnings.Add($"Progression plus récente écrasée dans « {Path.GetFileName(path)} ».");
                }
                files.Add(new Pending(path, File.ReadAllBytes(copy), current));
            }
            Apply(files, $"Restauration : avant « {entry.Description} »");
            Reload();
            return BankResult.Ok(warnings);
        }
        catch (BankException ex) { return BankResult.Fail(ex.Message); }
    }

    void Prune()
    {
        foreach (var old in History.Skip(HistoryLimit))
            Directory.Delete(Path.Combine(HistoryRoot, old.Id), recursive: true);
    }

    // ----- Fichiers -----

    FileStream Lock()
    {
        try { return new FileStream(Path.Combine(_directory, "bank.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BankException("La banque est utilisée par une autre fenêtre. Réessayez.", ex);
        }
    }

    static void WriteDurable(string path, byte[] data)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        stream.Write(data);
        stream.Flush(flushToDisk: true);
    }

    static void WriteAtomic(string path, byte[] data)
    {
        WriteDurable(path + ".tmp", data);
        File.Move(path + ".tmp", path, overwrite: true);
    }
}
