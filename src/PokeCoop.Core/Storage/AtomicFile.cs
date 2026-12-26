namespace PokeCoop.Core.Storage;

public static class AtomicFile
{
    /// <summary>Écrit sans jamais laisser un fichier à moitié écrit : une coupure garde l'ancienne version.</summary>
    public static void Write(string path, ReadOnlySpan<byte> data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(data); f.Flush(true); }
        File.Move(tmp, path, true);
    }
    public static void WriteText(string path, string text) => Write(path, System.Text.Encoding.UTF8.GetBytes(text));
}

/// <summary>Sauvegarde canonique d'une partie : un .sav brut, lisible par tous les émulateurs, avec copies de secours tournantes.</summary>
public sealed class SaveStore(string directory)
{
    public const int DsvFooter = 122; const int Keep = 12;
    public string Directory => directory;
    public string SavPath => Path.Combine(directory, "partie.sav");
    public string ResumePath(string coreId) => Path.Combine(directory, $"reprise.{coreId}.state");
    public string StatePath(string coreId, int slot) => Path.Combine(directory, $"etat{slot}.{coreId}.state");
    string BackupDir => Path.Combine(directory, "secours");
    public byte[]? Load() => File.Exists(SavPath) ? File.ReadAllBytes(SavPath) : null;
    DateTime _lastBackup = DateTime.MinValue;

    public void Save(byte[] data)
    {
        var old = Load(); if (old != null && old.AsSpan().SequenceEqual(data)) return;
        if (old != null && DateTime.UtcNow - _lastBackup > TimeSpan.FromMinutes(5)) { Backup(); _lastBackup = DateTime.UtcNow; }
        AtomicFile.Write(SavPath, data);
    }
    public void Backup()
    {
        if (!File.Exists(SavPath)) return;
        System.IO.Directory.CreateDirectory(BackupDir);
        File.Copy(SavPath, Path.Combine(BackupDir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.sav"), true);
        foreach (var f in Backups().Skip(Keep)) File.Delete(f);
    }
    public IReadOnlyList<string> Backups() => System.IO.Directory.Exists(BackupDir) ? System.IO.Directory.GetFiles(BackupDir, "*.sav").OrderDescending().ToList() : [];

    /// <summary>Importe un .sav ou un .dsv (DeSmuME). Les états instantanés (.st0, .state) sont refusés.</summary>
    public void Import(string path)
    {
        var d = File.ReadAllBytes(path); var ext = Path.GetExtension(path).ToLowerInvariant();
        if (d.Length == 0) throw new InvalidDataException("Ce fichier de sauvegarde est vide.");
        if (ext is not (".sav" or ".dsv" or ".srm" or ".sa1")) throw new InvalidDataException("Choisis une sauvegarde .sav ou .dsv. Les états instantanés d'autres émulateurs ne sont pas compatibles.");
        if (d.Length > 16 << 20) throw new InvalidDataException("Ce fichier est trop gros pour être une sauvegarde.");
        if (IsDsv(d)) d = d[..^DsvFooter];
        Backup(); AtomicFile.Write(SavPath, d);
        foreach (var s in System.IO.Directory.GetFiles(directory, "reprise.*.state")) File.Delete(s);
    }
    public static bool IsDsv(ReadOnlySpan<byte> d) => d.Length > DsvFooter && d[^16..].SequenceEqual("|-DESMUME SAVE-|"u8);
}
