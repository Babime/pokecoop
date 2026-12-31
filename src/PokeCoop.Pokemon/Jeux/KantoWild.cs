namespace PokeCoop.Pokemon.Jeux;

static class KantoWild
{
    public static WildZone? Read(string romPath, string place, string slot)
    {
        int zone = slot.StartsWith("route:", StringComparison.Ordinal)
            && int.TryParse(slot.AsSpan(6), out int id) && GameData.Location(3, id) == place
            ? id : Enumerable.Range(0, 256).FirstOrDefault(n => GameData.Location(3, n) == place, -1);
        if (zone < 0) return null;

        using var rom = new RomImage(romPath);
        // Pointeurs dans GetCurrentMapWildMonHeaderId. Le mélange conserve la routine et change les espèces des fiches.
        var (pointer, expected) = KantoRom.CodeOf(rom.At(0, KantoRom.Size)) switch
        {
            "bprf" => (0x829B4, 0x083C4030u),
            "bpgf" => (0x82988, 0x083C3E6Cu),
            _ => (0, 0u),
        };
        if (pointer == 0 || rom.U32(pointer) != expected) return null;
        uint groups = rom.Gba32(KantoRom.MapGroupsPointer);
        return rom.IsGba(groups, 43 * 4) ? WildZones.ReadGen3(rom, (int)(expected - 0x08000000), groups, zone) : null;
    }
}
