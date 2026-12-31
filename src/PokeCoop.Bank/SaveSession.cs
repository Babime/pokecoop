using System.Security.Cryptography;
using PKHeX.Core;
using PokeCoop.Core.Roms;

namespace PokeCoop.Bank;

/// <summary>Une sauvegarde ouverte. Rien n'est écrit sur le disque sans <see cref="BankTransaction.Commit"/>.</summary>
public sealed class SaveSession
{
    const int DsvFooterSize = 122;

    SaveFile _sav = null!;
    byte[] _original = null!;
    string? _rom;

    public string Path { get; }
    /// <summary>Identifiant du conteneur dans les <see cref="SlotRef"/>.</summary>
    public string Id { get; }
    /// <summary>Marqueur libre de la partie (ex. graine de randomisation) ; null = partie normale.</summary>
    public string? Origin { get; }
    public bool IsReadOnly => ReadOnlyReason != null;
    public string? ReadOnlyReason { get; private set; }

    public string TrainerName { get; private set; } = "";
    public string Game { get; private set; } = "";
    public int Generation => Hack is null ? _sav.Generation : 3;
    public TimeSpan PlayTime { get; private set; }
    public IReadOnlyList<BankMon> Party { get; private set; } = [];
    public IReadOnlyList<BankBox> Boxes { get; private set; } = [];

    internal SaveFile Sav => _sav;
    /// <summary>Sauvegarde de Radical Red, au format propre à ce jeu ; null pour tous les autres.</summary>
    internal RadicalRedSave? Hack { get; private set; }
    internal int BoxCount => Hack is null ? _sav.BoxCount : RadicalRedSave.BoxCount;
    /// <summary>Retrouve la ROM d'une sauvegarde, réglé par l'application. Un jeu modifié ne se lit qu'avec elle.</summary>
    public static Func<string, string?>? RomOf { get; set; }
    internal string Hash { get; private set; } = "";
    internal int Version { get; private set; }

    SaveSession(string path, string? origin)
    {
        Path = path;
        Id = "save:" + path.ToLowerInvariant();
        Origin = origin;
    }

    public static SaveSession Open(string savPath, string? origin = null, string? romPath = null)
    {
        var session = new SaveSession(System.IO.Path.GetFullPath(savPath), origin) { _rom = romPath };
        session._rom ??= RomOf?.Invoke(session.Path);
        if (Noir2Copie.Is(session._rom)) throw new BankException(Noir2Copie.NoBank); // Avant même de lire la sauvegarde.
        byte[] bytes;
        try { bytes = File.ReadAllBytes(session.Path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BankException($"Sauvegarde non reconnue : lecture impossible ({ex.Message}).", ex);
        }
        session.Load(bytes);
        return session;
    }

    internal void Load(byte[] bytes)
    {
        if (bytes.Length == 0) throw new BankException("Sauvegarde non reconnue : le fichier est vide.");
        if (Noir2Copie.IsSave(bytes)) throw new BankException(Noir2Copie.NoBank);
        if (RadicalRedRom.Open(_rom) is { } rom && !bytes.All(b => b is 0 or 0xFF)) { LoadHack(bytes, rom); return; }
        SaveFile? sav;
        try { sav = SaveUtil.GetVariantSAV(bytes.ToArray()); }
        catch (Exception ex) { throw new BankException($"Sauvegarde non reconnue : fichier illisible ({ex.Message}).", ex); }
        if (sav is null)
        {
            var blank = bytes.Take(Math.Max(0, bytes.Length - DsvFooterSize)).All(b => b is 0 or 0xFF);
            throw new BankException(blank
                ? "Sauvegarde non reconnue : elle est vide (aucune partie enregistrée)."
                : $"Sauvegarde non reconnue : format inconnu ({bytes.Length} octets).");
        }
        if (sav.Generation is < 1 or > 5 || sav is SAV3Colosseum or SAV3XD or SAV3RSBox or SAV4BR or SAV1StadiumJ or SAV1Stadium or SAV2Stadium)
            throw new BankException("Sauvegarde non reconnue : seuls les jeux principaux des générations 1 à 5 sont pris en charge.");

        _sav = sav;
        _original = bytes;
        Hash = HashOf(bytes);
        Version++;
        ReadOnlyReason = Diagnose(sav);

        TrainerName = sav.OT;
        Game = SaveGameName(sav);
        PlayTime = new TimeSpan(sav.PlayedHours, sav.PlayedMinutes, sav.PlayedSeconds);
        Party = ReadParty().Select(Mons.Describe).ToArray();
        Boxes = Enumerable.Range(0, sav.BoxCount)
            .Select(b => new BankBox(BoxName(b), ReadBox(b).Select(e => e is null ? null : Mons.Describe(e)).ToArray()))
            .ToArray();
    }

    string SaveGameName(SaveFile sav)
    {
        // Les deux jeux écrivent le même format de sauvegarde. La ROM associée précise l'édition.
        if (sav is SAV3FRLG && _rom != null)
        {
            try
            {
                using var rom = File.OpenRead(_rom);
                rom.Position = 0xAC;
                Span<byte> code = stackalloc byte[4];
                if (rom.ReadAtLeast(code, code.Length, false) == code.Length)
                {
                    if (code[..3].SequenceEqual("BPG"u8)) return Mons.GameName(GameVersion.LG);
                    if (code[..3].SequenceEqual("BPR"u8)) return Mons.GameName(GameVersion.FR);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return Mons.GameName(sav.Version);
    }

    void LoadHack(byte[] bytes, RadicalRedRom rom)
    {
        Hack = RadicalRedSave.Read(bytes, rom) ?? throw new BankException("Sauvegarde non reconnue : aucune partie entière de Radical Red dans ce fichier.");
        _original = bytes; Hash = HashOf(bytes); Version++;
        ReadOnlyReason = Hack.Problem() is { } p ? p + " Ouverture en lecture seule : rien ne sera écrit." : null;
        TrainerName = Hack.TrainerName; Game = "Radical Red"; PlayTime = Hack.PlayTime;
        Party = ReadParty().Select(Mons.Describe).ToArray();
        Boxes = Enumerable.Range(0, RadicalRedSave.BoxCount).Select(b => new BankBox(Hack.BoxName(b) is { Length: > 0 } n ? n : $"Boîte {b + 1}", ReadBox(b).Select(e => e is null ? null : Mons.Describe(e)).ToArray())).ToArray();
    }

    static string? Diagnose(SaveFile sav)
    {
        const string hack = "Probablement un jeu modifié (hack comme Radical Red) au format différent, ou une sauvegarde abîmée. Ouverture en lecture seule : rien ne sera écrit.";
        if (!sav.ChecksumsValid) return "Sommes de contrôle non conformes. " + hack;
        if (!sav.State.Exportable) return "PKHeX ne sait pas réécrire cette sauvegarde. Ouverture en lecture seule.";
        for (int i = 0; i < sav.PartyCount; i++)
            if (Mons.BadReason(sav.GetPartySlotAtIndex(i), sav) is not null)
                return "Données de l'équipe illisibles. " + hack;
        return null;
    }

    string BoxName(int box)
    {
        var name = _sav is IBoxDetailNameRead n ? n.GetBoxName(box) : "";
        return string.IsNullOrWhiteSpace(name) ? $"Boîte {box + 1}" : name;
    }

    // En lecture seule, les cases illisibles sont omises plutôt qu'affichées de travers.
    Entry? Read(PKM pk) => pk.Species == 0 || (IsReadOnly && Mons.BadReason(pk, _sav) is not null) ? null : Entry.From(pk, Origin);

    internal List<Entry> ReadParty()
    {
        if (Hack is { } h) return [.. Enumerable.Range(0, Math.Min(h.PartyCount, 6)).Select(i => h.Party(i, Origin)).Where(e => e is { Card: not null }).Select(e => e!)];
        var list = new List<Entry>();
        for (int i = 0; i < Math.Min(_sav.PartyCount, 6); i++)
            if (Read(_sav.GetPartySlotAtIndex(i)) is { } e) list.Add(e);
        return list;
    }

    // Gen 1 : tant que le joueur n'a jamais changé de boîte, les autres boîtes contiennent n'importe quoi.
    static bool Uninitialized(SaveFile sav, int box) => sav is SAV1 { BoxesInitialized: false } g && box != g.CurrentBox;

    internal Entry?[] ReadBox(int box) => Hack is { } h
        ? Enumerable.Range(0, RadicalRedSave.SlotCount).Select(s => h.Box(box, s, Origin) is { Card: not null } e ? e : null).ToArray()
        : Uninitialized(_sav, box)
        ? new Entry?[_sav.BoxSlotCount]
        : Enumerable.Range(0, _sav.BoxSlotCount).Select(s => Read(_sav.GetBoxSlotAtIndex(box, s))).ToArray();

    internal IReadOnlyList<BadEgg> FindBadEggs()
    {
        var list = new List<BadEgg>();
        if (Hack is { } h)
        {
            for (int i = 0; i < Math.Min(h.PartyCount, 6); i++) if (h.Party(i, null) is { Card: null }) list.Add(new(SlotRef.Party(this, i), "données illisibles"));
            for (int b = 0; b < RadicalRedSave.BoxCount; b++) for (int s = 0; s < RadicalRedSave.SlotCount; s++) if (h.Box(b, s, null) is { Card: null }) list.Add(new(SlotRef.Pc(this, b, s), "données illisibles"));
            return list;
        }
        void Check(PKM pk, SlotRef slot)
        {
            if (pk.Species != 0 && Mons.BadReason(pk, _sav) is { } reason) list.Add(new BadEgg(slot, reason));
        }
        for (int i = 0; i < Math.Min(_sav.PartyCount, 6); i++) Check(_sav.GetPartySlotAtIndex(i), SlotRef.Party(this, i));
        for (int b = 0; b < _sav.BoxCount; b++)
            for (int s = 0; s < _sav.BoxSlotCount && !Uninitialized(_sav, b); s++)
                Check(_sav.GetBoxSlotAtIndex(b, s), SlotRef.Pc(this, b, s));
        return list;
    }

    /// <summary>Contenu du fichier après application des cases modifiées (sans rien écrire sur le disque).</summary>
    internal byte[] Build(IReadOnlyDictionary<int, (Entry?[] Before, Entry?[] After)> changes)
    {
        if (Hack is { } h) return h.Build(changes);
        var sav = SaveUtil.GetVariantSAV(_original.ToArray())!;
        // Comme le jeu au premier changement de boîte : vider les autres boîtes avant de les déclarer valides.
        if (sav is SAV1 { BoxesInitialized: false } gen1 && changes.Keys.Any(b => b >= 0 && b != gen1.CurrentBox))
        {
            for (int b = 0; b < sav.BoxCount; b++)
                for (int i = 0; i < sav.BoxSlotCount && b != gen1.CurrentBox; i++)
                    sav.SetBoxSlotAtIndex(sav.BlankPKM, b, i, PKMImportSetting.Skip, PKMImportSetting.Skip);
            gen1.BoxesInitialized = true;
        }

        foreach (var (box, (before, after)) in changes.OrderBy(c => c.Key))
        {
            for (int i = 0; i < after.Length; i++)
            {
                if (ReferenceEquals(before[i], after[i])) continue;
                if (box == SlotRef.PartyBox)
                {
                    if (after[i] is not { } e) continue;
                    var pk = e.ToPkm();
                    if (pk.Stat_HPMax == 0 || pk.Stat_Level == 0) pk.ResetPartyStats();
                    sav.SetPartySlotAtIndex(pk, i, PKMImportSetting.Skip, PKMImportSetting.UseDefault);
                }
                else if (after[i] is { } e)
                    sav.SetBoxSlotAtIndex(e.ToPkm(), box, i, PKMImportSetting.Skip, PKMImportSetting.UseDefault);
                else
                    sav.SetBoxSlotAtIndex(sav.BlankPKM, box, i, PKMImportSetting.Skip, PKMImportSetting.Skip);
            }
            if (box == SlotRef.PartyBox)
                for (int i = sav.PartyCount - 1; i >= after.Count(e => e is not null); i--)
                    sav.DeletePartySlot(i);
        }

        var output = sav.Write().ToArray();
        if (output.Length != _original.Length)
            throw new BankException("Écriture refusée : la taille de la sauvegarde changerait.");
        // Pied DeSmuME (.dsv) : recopié tel quel.
        if (output.Length > DsvFooterSize && _original.AsSpan().EndsWith("|-DESMUME SAVE-|"u8))
            _original.AsSpan(_original.Length - DsvFooterSize).CopyTo(output.AsSpan(output.Length - DsvFooterSize));

        var check = SaveUtil.GetVariantSAV(output.ToArray());
        if (check is null || !check.ChecksumsValid || check.GetType() != sav.GetType())
            throw new BankException("Écriture refusée : la sauvegarde produite ne se relit pas correctement.");
        return output;
    }

    internal static string HashOf(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
}
