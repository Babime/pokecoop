namespace PokeCoop.Core.Emulation;

/// <summary>Un moteur d'émulation libretro et ses réglages par défaut.</summary>
public sealed record CoreInfo(
    string Id, string DisplayName, string FileName, GameSystem[] Systems, string License, string SourceUrl,
    bool SupportsLink, IReadOnlyDictionary<string, string> DefaultOptions,
    /// <summary>Option du moteur : nombre d'images calculées sans être dessinées entre deux images dessinées. Null : ne sait pas faire.</summary>
    string? SkipOption = null)
{
    public override string ToString() => DisplayName;
}

public static class CoreCatalog
{
    static readonly GameSystem[] Gba = [GameSystem.GameBoyAdvance];
    static readonly GameSystem[] Gb = [GameSystem.GameBoy, GameSystem.GameBoyColor];
    static readonly GameSystem[] Nds = [GameSystem.NintendoDS];

    public static readonly IReadOnlyList<CoreInfo> All =
    [
        new("mgba", "mGBA (fidèle)", "mgba_libretro.dll", [.. Gba, .. Gb], "MPL-2.0", "https://github.com/libretro/mgba", false,
            new Dictionary<string, string> { ["mgba_skip_bios"] = "ON", ["mgba_use_bios"] = "OFF", ["mgba_sgb_borders"] = "OFF", ["mgba_gb_model"] = "Autodetect" }),
        new("gpsp", "gpSP (câble link en ligne, très léger)", "gpsp_libretro.dll", Gba, "GPL-2.0", "https://github.com/libretro/gpsp", true,
            new Dictionary<string, string> { ["gpsp_bios"] = "auto", ["gpsp_boot_mode"] = "game", ["gpsp_serial"] = "auto" }),
        new("dcgb", "DoubleCherryGB (câble link Game Boy)", "DoubleCherryGB_libretro.dll", Gb, "GPL-2.0", "https://github.com/TimOelrichs/doublecherryGB-libretro", true,
            new Dictionary<string, string>()),
        new("desmume", "DeSmuME (rapide)", "desmume_libretro.dll", Nds, "GPL-2.0", "https://github.com/libretro/desmume", false,
            new Dictionary<string, string> { ["desmume_cpu_mode"] = "jit", ["desmume_screens_layout"] = "top/bottom", ["desmume_pointer_type"] = "touch", ["desmume_pointer_mouse"] = "enabled", ["desmume_num_cores"] = "2", ["desmume_firmware_language"] = "French", ["desmume_opengl_mode"] = "disabled", ["desmume_screens_gap"] = "0" }, "desmume_frameskip"),
        new("melondsds", "melonDS DS (sans fil DS)", "melondsds_libretro.dll", Nds, "GPL-3.0", "https://github.com/JesseTG/melonds-ds", true,
            new Dictionary<string, string> { ["melonds_render_mode"] = "software", ["melonds_number_of_screen_layouts"] = "1", ["melonds_screen_layout1"] = "top-bottom", ["melonds_screen_gap"] = "0", ["melonds_touch_mode"] = "touch", ["melonds_show_cursor"] = "disabled", ["melonds_jit_enable"] = "enabled", ["melonds_threaded_renderer"] = "enabled", ["melonds_boot_mode"] = "direct", ["melonds_sysfile_mode"] = "builtin", ["melonds_mac_address_mode"] = "from-username" }),
    ];

    public static CoreInfo Get(string id) => All.First(c => c.Id == id);
    public static IEnumerable<CoreInfo> For(GameSystem s) => All.Where(c => c.Systems.Contains(s));
    /// <summary>Moteur conseillé : fidèle en solo, compatible câble link dès qu'on est dans un salon.</summary>
    public static CoreInfo Default(GameSystem s, bool online) => s switch
    {
        GameSystem.GameBoyAdvance => Get(online ? "gpsp" : "mgba"),
        GameSystem.GameBoy or GameSystem.GameBoyColor => Get(online ? "dcgb" : "mgba"),
        _ => Get("desmume"),
    };
}
