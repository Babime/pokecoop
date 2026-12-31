using PKHeX.Core;
using PokeCoop.Pokemon;
using GameData = PokeCoop.Pokemon.GameData;

/// <summary>
/// Fabrique une partie de test à partir d'une sauvegarde faite juste après l'introduction : une équipe, des badges, un Super Bonbon, et le joueur dans les hautes herbes.
/// Personne n'a besoin de jouer pour essayer un nouveau jeu. Générations 5 seulement pour l'instant : ailleurs, seules l'équipe et les badges changent.
/// </summary>
internal static class Partie
{
    static readonly (ushort Species, byte Level, ushort[] Moves)[] Team = [(25, 20, [85, 33, 45, 98]), (19, 24, [33, 98]), (16, 15, [33, 16])];

    const int LastCenter = 0x70; const ushort Ogoesse = 3; const int RareCandy = 50;

    /// <param name="place">Lieu voulu, comme PokeCoop l'affiche : « Route 3 ». Suivi de « x,y », le joueur est sur cette case au lieu d'être dans l'herbe. « - » : il reste où il est.</param>
    public static (byte[] Save, string Note) Make(byte[] save, string romPath, string place, int badges)
    {
        var s = SaveUtil.GetVariantSAV(save) ?? throw new InvalidDataException("ERREUR partie : sauvegarde illisible. Le jeu a-t-il vraiment sauvegardé ?"); int slot = 0;
        foreach (var (species, level, moves) in Team)
        {
            var m = s.BlankPKM; m.Species = species; m.PID = 0x51A3C000u + (uint)(slot + 1) * 7919; m.Language = s.Language; m.Version = s.Version;
            // Le dresseur de la partie : sinon l'équipe désobéit.
            m.OriginalTrainerName = s.OT; m.OriginalTrainerGender = s.Gender; m.TID16 = s.TID16; m.SID16 = s.SID16;
            m.Ball = 4; m.MetLevel = 2; m.MetLocation = 1; m.MetDate = new DateOnly(2026, 1, 1); m.OriginalTrainerFriendship = 70; m.IV_HP = m.IV_ATK = m.IV_DEF = m.IV_SPA = m.IV_SPD = m.IV_SPE = 15;
            m.CurrentLevel = level; m.Nickname = SpeciesName.GetSpeciesNameGeneration(species, s.Language, s.Generation); m.SetMoves(moves); m.HealPP(); m.Gender = m.GetSaneGender(); m.RefreshAbility(0);
            m.ResetPartyStats(); m.RefreshChecksum(); s.SetPartySlotAtIndex(m, slot++);
        }
        if (s is not SAV5 five) return (s.Write().ToArray(), $"équipe de {slot}, lieu inchangé");
        int cut = place.LastIndexOf(' '); int[]? at = cut > 0 && place[(cut + 1)..].Split(',') is [var px, var py] ? [int.Parse(px), int.Parse(py)] : null; if (at != null) place = place[..cut];
        // Un seul : s'il sert après un refus, c'est que le jeu l'avait gardé.
        var bag = five.Inventory; var medicine = bag.First(p => p.Type == InventoryType.Medicine); medicine.RemoveAll(); medicine.GiveItem(five, RareCandy, 1); five.Inventory = bag;
        five.Misc.Badges = (1 << badges) - 1;
        if (place == "-") return (s.Write().ToArray(), $"équipe de {slot}, {badges} badges, lieu inchangé");
        var (zone, x, y) = Find(romPath, place, s is SAV5B2W2, at);
        // PKHeX appelle Z la hauteur, et Y la case du nord au sud.
        var p = five.PlayerPosition; p.M = zone; p.X = x; p.Y = y; p.Z = 0;
        // Dernier Centre visité : une partie neuve n'a que la maison, où une scène du début attend encore. Même numéro dans Noir et Noir 2.
        if (BitConverter.ToUInt16(p.Data[LastCenter..]) <= 1) BitConverter.TryWriteBytes(p.Data[LastCenter..], Ogoesse);
        return (s.Write().ToArray(), $"équipe de {slot}, {badges} badges, {place} : zone {zone}, case {x},{y}, Centre {BitConverter.ToUInt16(p.Data[LastCenter..])}");
    }

    /// <summary>
    /// Noir 2 agrandi protège sa sauvegarde par une empreinte : elle ne se modifie pas de l'extérieur. On verse donc dans la mémoire du jeu le sac, l'équipe
    /// et l'avancement d'une partie de Noir 2, avec de quoi capturer et faire monter de niveau ; le jeu sauvegarde ensuite lui-même.
    /// </summary>
    public static IEnumerable<(uint Address, byte[] Data)> Pour(byte[] save, Func<uint, int, byte[]?> read)
    {
        const uint inMemory = 0x0223A6B4; const int masterBall = 1; int[] kept = [25, 26, 45], stones = [80, 81, 82, 83, 84, 85, 107, 108, 109];
        // Le dresseur de la partie en cours : sinon l'équipe désobéit.
        if (SaveUtil.GetVariantSAV(save) is SAV5B2W2 { AllBlocks: var all } && read(inMemory + (uint)all[27].Offset, 0x20) is { } me) me.CopyTo(save, all[27].Offset);
        if (SaveUtil.GetVariantSAV(Make(save, "", "-", 0).Save) is not SAV5B2W2 s) throw new InvalidDataException("ERREUR verser : il faut une sauvegarde de Noir 2");
        var bag = s.Inventory; var things = bag.First(p => p.Type == InventoryType.Items); things.GiveItem(s, masterBall, 30); foreach (int stone in stones) things.GiveItem(s, (ushort)stone, 9); bag.First(p => p.Type == InventoryType.Medicine).GiveItem(s, RareCandy, 30); s.Inventory = bag; var made = s.Write().ToArray();
        foreach (int i in kept) { var b = s.AllBlocks[i]; yield return (inMemory + (uint)b.Offset, made[b.Offset..(b.Offset + b.Length)]); }
    }

    /// <summary>Une case d'herbe entourée d'herbe, dans la zone demandée ; ou la zone qui contient la case voulue. Cartes : a/0/1/2 (zones), a/0/0/9 (plans), a/0/0/8 (cases de 8 octets, nature puis droits dans les quatre derniers).</summary>
    static (int Zone, int X, int Y) Find(string romPath, string place, bool second, int[]? at)
    {
        using var rom = new RomImage(romPath);
        if (rom.NdsFile("a/0/1/2") is not { } a || rom.NdsFile("a/0/0/9") is not { } b || rom.NdsFile("a/0/0/8", 1 << 28) is not { } c) throw new InvalidDataException("ERREUR partie : cartes illisibles");
        var zones = RomImage.Narc(a)[0].ToArray(); var plans = RomImage.Narc(b); var maps = RomImage.Narc(c); var best = (Around: 0, Zone: 0, X: 0, Y: 0);
        for (int z = 0; (z + 1) * 48 <= zones.Length; z++)
        {
            if (zones[z * 48 + 20] == 255 || GameData.Location(5, zones[z * 48 + 26], second) != place) continue;
            var plan = plans[BitConverter.ToUInt16(zones, z * 48 + 4)].ToArray(); bool shared = BitConverter.ToUInt32(plan, 0) != 0; int w = BitConverter.ToUInt16(plan, 4), h = BitConverter.ToUInt16(plan, 6), n = w * h;
            if (at is [var tx, var ty])
            {
                if (tx / 32 < w && ty / 32 < h && (!shared || BitConverter.ToUInt32(plan, 8 + (n + ty / 32 * w + tx / 32) * 4) == z)) return (z, tx, ty); continue;
            }
            for (int i = 0; i < n; i++)
            {
                uint map = BitConverter.ToUInt32(plan, 8 + i * 4); if (map >= maps.Count || shared && BitConverter.ToUInt32(plan, 8 + (n + i) * 4) != z) continue;
                var m = maps[(int)map].ToArray(); int cells = (int)BitConverter.ToUInt32(m, 8); if (cells + 4 + 32 * 32 * 8 > m.Length || BitConverter.ToUInt16(m, cells) != 32) continue;
                bool Tall(int x, int y) => BitConverter.ToUInt32(m, cells + 4 + (y * 32 + x) * 8 + 4) == 0x00240004;
                for (int y = 2; y < 30; y++) for (int x = 2; x < 30; x++)
                {
                    if (!Tall(x, y) || !Tall(x - 1, y) || !Tall(x + 1, y)) continue; int around = 0; for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) if (Tall(x + dx, y + dy)) around++;
                    if (around > best.Around) best = (around, z, i % w * 32 + x, i / w * 32 + y);
                }
            }
        }
        return best.Around > 0 ? (best.Zone, best.X, best.Y) : throw new InvalidDataException($"ERREUR partie : {(at == null ? "pas de hautes herbes" : "pas de case " + string.Join(',', at))} à « {place} »");
    }
}
