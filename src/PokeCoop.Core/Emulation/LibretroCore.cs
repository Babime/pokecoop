using System.Runtime.InteropServices;
using System.Text;
namespace PokeCoop.Core.Emulation;

public sealed class CoreException(string message) : Exception(message);

public delegate void NetpacketSend(ushort target, byte[] data, bool reliable);

/// <summary>
/// Charge un moteur libretro et l'exécute image par image.
/// Un moteur garde son état dans des variables globales : une seule instance par fichier DLL et par processus,
/// et tous les appels doivent venir du même fil.
/// </summary>
public sealed unsafe class LibretroCore : IDisposable, IGameMemory
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte EnvironmentCb(uint cmd, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void VideoCb(nint data, uint w, uint h, nuint pitch);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void AudioCb(short l, short r);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate nuint AudioBatchCb(nint data, nuint frames);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void PollCb();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate short InputCb(uint port, uint device, uint index, uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void LogCb(int level, nint fmt, nint a, nint b, nint c);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte RumbleCb(uint port, int effect, ushort strength);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void NetSendCb(int flags, nint buf, nuint len, ushort client);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void NetPollCb();

    [StructLayout(LayoutKind.Sequential)] struct GameInfo { public nint Path, Data; public nuint Size; public nint Meta; }
    [StructLayout(LayoutKind.Sequential)] struct AvInfo { public uint W, H, MaxW, MaxH; public float Aspect; public double Fps, Rate; }
    [StructLayout(LayoutKind.Sequential)] struct SysInfo { public nint Name, Version, Ext; public byte NeedFullpath, BlockExtract; }
    [StructLayout(LayoutKind.Sequential)] struct MemDesc { public ulong Flags; public nint Ptr; public nuint Offset, Start, Select, Disconnect, Len; public nint Space; }
    readonly record struct Map(uint Start, uint Length, nint Ptr, bool Const);

    readonly nint _lib;
    readonly List<Delegate> _keep = [];
    readonly List<nint> _allocs = [];
    readonly Dictionary<string, string> _options = [];
    readonly Dictionary<string, nint> _optionPtrs = [];
    readonly Dictionary<string, string[]> _optionChoices = [];
    readonly List<Map> _maps = [];
    readonly nint _systemDir, _saveDir;
    nint _netStart, _netReceive, _netStop, _netPoll, _netConnected, _netDisconnected;
    NetSendCb? _netSendCb; NetPollCb? _netPollCb;
    Action? _netPump;
    NetpacketSend? _netSend;
    int _pixelFormat;
    bool _optionsDirty, _loaded; volatile bool _disposed;
    InputState _input;
    int[] _frame = new int[256 * 384];
    short[] _audio = new short[8192];

    public CoreInfo Info { get; }
    public GameSystem System { get; private set; }
    public string LibraryName { get; }
    public string LibraryVersion { get; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>Image courante, en BGRA 32 bits (0xFFRRGGBB), Width x Height.</summary>
    public int[] Frame => _frame;
    public double Fps { get; private set; } = 60;
    public double SampleRate { get; private set; } = 32768;
    /// <summary>Son produit par la dernière image, stéréo entrelacé.</summary>
    public ReadOnlySpan<short> Audio => _audio.AsSpan(0, AudioCount);
    int AudioCount;
    public long FrameCount { get; private set; }
    /// <summary>Le dernier appel à <see cref="Run"/> a dessiné une image. Sinon, <see cref="Frame"/> montre encore la précédente.</summary>
    public bool Drew { get; private set; }
    VirtualClock? _clock; double _clockStart; long _clockFrames;
    /// <summary>Heure locale vue par le jeu, en secondes depuis 1970. L'affecter fait passer le moteur sur une horloge qui avance avec les images.</summary>
    public double Clock
    {
        get => _clock == null ? (DateTime.Now - DateTime.UnixEpoch).TotalSeconds : _clockStart + _clockFrames / Fps;
        set { _clockStart = value; _clockFrames = 0; if (_clock == null && OperatingSystem.IsWindows()) _clock = new(_lib, () => Clock); }
    }
    public bool HasNetpacket => _netStart != 0;
    public bool NetActive { get; private set; }
    public IReadOnlyDictionary<string, string[]> OptionChoices => _optionChoices;
    public static Action<string>? Log { get; set; }
    /// <summary>Identifiant stable du joueur. melonDS en tire l'adresse réseau de la console : deux joueurs avec la même ne peuvent pas se relier sans fil.</summary>
    public static string? Username { get; set; }
    public event Action<int>? Rumble;

    public LibretroCore(CoreInfo info, string dllPath, string systemDir, string saveDir, IReadOnlyDictionary<string, string>? options = null)
    {
        Info = info;
        if (!File.Exists(dllPath)) throw new CoreException($"Moteur introuvable : {Path.GetFileName(dllPath)}");
        Directory.CreateDirectory(systemDir); Directory.CreateDirectory(saveDir);
        foreach (var (k, v) in info.DefaultOptions) _options[k] = v;
        if (options != null) foreach (var (k, v) in options) _options[k] = v;
        _systemDir = Utf8(systemDir); _saveDir = Utf8(saveDir); _saves = saveDir;
        _lib = NativeLibrary.Load(dllPath);
        SysInfo si = default;
        ((delegate* unmanaged[Cdecl]<SysInfo*, void>)Sym("retro_get_system_info"))(&si);
        _readsFile = si.NeedFullpath != 0;
        LibraryName = Marshal.PtrToStringUTF8(si.Name) ?? info.Id;
        LibraryVersion = Marshal.PtrToStringUTF8(si.Version) ?? "?";
        Set("retro_set_environment", new EnvironmentCb(OnEnvironment));
        Set("retro_set_video_refresh", new VideoCb(OnVideo));
        Set("retro_set_audio_sample", new AudioCb(OnAudio));
        Set("retro_set_audio_sample_batch", new AudioBatchCb(OnAudioBatch));
        Set("retro_set_input_poll", new PollCb(() => { }));
        Set("retro_set_input_state", new InputCb(OnInput));
        ((delegate* unmanaged[Cdecl]<void>)Sym("retro_init"))();
    }

    nint Sym(string n) => NativeLibrary.GetExport(_lib, n);
    nint Utf8(string s) { var p = Marshal.StringToCoTaskMemUTF8(s); _allocs.Add(p); return p; }
    nint Keep(Delegate d) { _keep.Add(d); return Marshal.GetFunctionPointerForDelegate(d); }
    void Set(string name, Delegate d) => ((delegate* unmanaged[Cdecl]<nint, void>)Sym(name))(Keep(d));

    /// <param name="prepare">Transforme la copie donnée au moteur ; le fichier reste intact.</param>
    public void Load(string romPath, GameSystem system, Func<byte[], byte[]?>? prepare = null)
    {
        System = system;
        // Une ROM DS pèse jusqu'à 512 Mo. DeSmuME lit lui-même le fichier et rien n'est changé dans la ROM : inutile de la garder en mémoire.
        bool direct = _readsFile && system == GameSystem.NintendoDS;
        var data = direct ? [] : File.ReadAllBytes(romPath); Prepared = false;
        if (prepare?.Invoke(data) is { } other)
        {
            // gpSP relit le fichier lui-même : la copie est posée dans le dossier de travail, jamais à côté de la ROM du joueur.
            data = other; Prepared = true; var dir = Path.Combine(_saves, "copie"); Directory.CreateDirectory(dir);
            romPath = _tempRom = Path.Combine(dir, Path.GetFileName(romPath)); File.WriteAllBytes(romPath, data);
        }
        var gi = new GameInfo { Path = Utf8(romPath), Size = (nuint)data.Length };
        if (data.Length > 0)
        {
            gi.Data = _romCopy = Marshal.AllocHGlobal(data.Length); // certains moteurs lisent la ROM sur place : à garder en vie
            Marshal.Copy(data, 0, gi.Data, data.Length);
        }
        else Warm(romPath);
        if (((delegate* unmanaged[Cdecl]<GameInfo*, byte>)Sym("retro_load_game"))(&gi) == 0)
            throw new CoreException($"{LibraryName} refuse cette ROM.");
        _loaded = true;
        AvInfo av = default;
        ((delegate* unmanaged[Cdecl]<AvInfo*, void>)Sym("retro_get_system_av_info"))(&av);
        ApplyAv(av);
        ((delegate* unmanaged[Cdecl]<uint, uint, void>)Sym("retro_set_controller_port_device"))(0, 1);
        BuildFallbackMaps();
    }
    /// <summary>Fait passer la ROM une fois dans le cache de Windows, sans la garder : sur un disque lent, le jeu n'attend pas à chaque nouvelle zone.</summary>
    void Warm(string path) => Task.Run(() =>
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            var b = new byte[1 << 16]; while (!_disposed && f.Read(b) > 0) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    });
    readonly bool _readsFile; nint _romCopy; readonly string _saves; string? _tempRom;
    /// <summary>Le moteur joue une copie transformée de la ROM.</summary>
    public bool Prepared { get; private set; }

    void ApplyAv(in AvInfo av)
    {
        if (av.Fps is > 10 and < 200) Fps = av.Fps;
        if (av.Rate is > 4000 and < 400000) SampleRate = av.Rate;
        if (Width == 0) { Width = (int)av.W; Height = (int)av.H; }
    }

    void BuildFallbackMaps()
    {
        var ptr = ((delegate* unmanaged[Cdecl]<uint, nint>)Sym("retro_get_memory_data"))(2);
        var size = (uint)((delegate* unmanaged[Cdecl]<uint, nuint>)Sym("retro_get_memory_size"))(2);
        if (ptr == 0 || size == 0) return;
        switch (System)
        {
            case GameSystem.NintendoDS when !_maps.Any(m => m.Start == 0x02000000):
                _maps.Add(new(0x02000000, Math.Min(size, 0x1000000), ptr, false)); break;
            case GameSystem.GameBoyAdvance when !_maps.Any(m => m.Start == 0x02000000):
                _maps.Add(new(0x02000000, Math.Min(size, 0x40000), ptr, false)); break;
            case GameSystem.GameBoy or GameSystem.GameBoyColor when size >= 0x2000:
                // Banque 1 toujours visible en D000 : c'est là que Pokémon range sa partie.
                _maps.RemoveAll(m => m.Start is >= 0xC000 and < 0xE000);
                _maps.Add(new(0xC000, 0x2000, ptr, false)); break;
        }
    }

    public void Run(InputState input)
    {
        if (!_loaded) return;
        _input = input; AudioCount = 0; Drew = false;
        if (NetActive && _netPoll != 0) ((delegate* unmanaged[Cdecl]<void>)_netPoll)();
        ((delegate* unmanaged[Cdecl]<void>)Sym("retro_run"))();
        FrameCount++; _clockFrames++;
    }

    public void Reset() => ((delegate* unmanaged[Cdecl]<void>)Sym("retro_reset"))();

    // ---- États et sauvegardes -------------------------------------------------------------

    /// <summary>Juste avant d'enregistrer un état : retirer ici ce qui ne doit pas y figurer.</summary>
    internal event Action? Saving;

    public byte[]? SaveState()
    {
        Saving?.Invoke();
        var n = ((delegate* unmanaged[Cdecl]<nuint>)Sym("retro_serialize_size"))();
        if (n == 0) return null;
        var b = new byte[(int)n];
        fixed (byte* p = b) return ((delegate* unmanaged[Cdecl]<byte*, nuint, byte>)Sym("retro_serialize"))(p, n) != 0 ? b : null;
    }

    public bool LoadState(byte[] state)
    {
        if (state.Length == 0) return false;
        fixed (byte* p = state) return ((delegate* unmanaged[Cdecl]<byte*, nuint, byte>)Sym("retro_unserialize"))(p, (nuint)state.Length) != 0;
    }

    Span<byte> SaveRamSpan()
    {
        var ptr = ((delegate* unmanaged[Cdecl]<uint, nint>)Sym("retro_get_memory_data"))(0);
        var size = (int)((delegate* unmanaged[Cdecl]<uint, nuint>)Sym("retro_get_memory_size"))(0);
        return ptr == 0 || size <= 0 ? default : new Span<byte>((void*)ptr, size);
    }
    /// <summary>Sauvegarde de la cartouche (.sav), ou null si le moteur écrit lui-même son fichier.</summary>
    public byte[]? GetSaveRam() { var s = SaveRamSpan(); return s.IsEmpty ? null : s.ToArray(); }
    public bool SetSaveRam(byte[] data)
    {
        var s = SaveRamSpan(); if (s.IsEmpty) return false;
        data.AsSpan(0, Math.Min(data.Length, s.Length)).CopyTo(s); return true;
    }

    public void SetCheats(IEnumerable<string> codes)
    {
        ((delegate* unmanaged[Cdecl]<void>)Sym("retro_cheat_reset"))();
        uint i = 0;
        foreach (var c in codes)
        {
            var p = Marshal.StringToCoTaskMemUTF8(c);
            ((delegate* unmanaged[Cdecl]<uint, byte, nint, void>)Sym("retro_cheat_set"))(i++, 1, p);
            Marshal.FreeCoTaskMem(p);
        }
    }

    public void SetOption(string key, string value) { _options[key] = value; _optionsDirty = true; }
    public string? GetOption(string key) => _options.GetValueOrDefault(key);

    // ---- Mémoire --------------------------------------------------------------------------

    bool Locate(uint a, int len, out nint p, out bool ro)
    {
        foreach (var m in _maps)
            if (a >= m.Start && (ulong)a + (uint)len <= (ulong)m.Start + m.Length) { p = m.Ptr + (nint)(a - m.Start); ro = m.Const; return true; }
        p = 0; ro = true; return false;
    }
    public bool Read(uint address, Span<byte> d)
    {
        if (!_loaded || !Locate(address, d.Length, out var p, out _)) { d.Clear(); return false; }
        new ReadOnlySpan<byte>((void*)p, d.Length).CopyTo(d); return true;
    }
    public bool Write(uint address, ReadOnlySpan<byte> s)
    {
        if (!_loaded || !Locate(address, s.Length, out var p, out var ro) || ro) return false;
        s.CopyTo(new Span<byte>((void*)p, s.Length)); return true;
    }
    public IReadOnlyList<MemoryRegion> Regions => _maps.Where(m => !m.Const && IsRam(m.Start)).Select(m => new MemoryRegion($"{m.Start:X8}", m.Start, (int)m.Length)).ToList();
    bool IsRam(uint start) => System switch
    {
        GameSystem.GameBoyAdvance => start is 0x02000000 or 0x03000000,
        GameSystem.NintendoDS => start == 0x02000000,
        _ => start is >= 0xC000 and < 0xE000,
    };
    public IEnumerable<string> DescribeMaps() => _maps.Select(m => $"{m.Start:X8}+{m.Length:X}{(m.Const ? " ro" : "")}");

    // ---- Intérieur de la DLL (réglage du son) ----------------------------------------------

    byte* Pe => (byte*)_lib + *(int*)((byte*)_lib + 0x3C);
    /// <summary>Zones de constantes de la DLL : ni modifiables, ni exécutables.</summary>
    internal IEnumerable<(nint Start, int Length)> ConstantSections
    {
        get
        {
            var l = new List<(nint, int)>(); byte* pe = Pe; if (*(uint*)pe != 0x4550) return l;
            byte* s = pe + 24 + *(ushort*)(pe + 20);
            for (int i = 0; i < *(ushort*)(pe + 6); i++, s += 40)
                if ((*(uint*)(s + 36) & 0xE0000040) == 0x40000040) l.Add(((nint)_lib + (nint)(*(uint*)(s + 12)), (int)*(uint*)(s + 8)));
            return l;
        }
    }
    /// <summary>DeSmuME : mémoire qui suit les 32 premiers Mo après la mémoire principale, dont celle de l'ARM7. Vide si elle n'est pas dans la DLL.</summary>
    internal ReadOnlySpan<uint> Arm7Memory
    {
        get
        {
            const int skip = 0x2000000, size = 0x200000; if (!_loaded || !Locate(0x02000000, 4, out var ram, out _)) return default;
            nint start = ram + skip, end = _lib + (nint)(*(uint*)(Pe + 24 + 56));
            return ram < _lib || start >= end ? default : new((void*)start, (int)Math.Min(size, end - start) / 4);
        }
    }

    // ---- Câble link en réseau (interface "netpacket") -------------------------------------

    /// <param name="pump">Appelé quand le moteur attend des paquets : doit livrer ceux déjà reçus via <see cref="NetReceive"/>.</param>
    public bool NetStart(ushort clientId, NetpacketSend send, Action pump)
    {
        if (_netStart == 0) return false;
        if (NetActive) NetStop();
        _netSend = send; _netPump = pump;
        _netSendCb = (flags, buf, len, client) =>
        {
            if (buf == 0 || len == 0) return;
            var b = new byte[(int)len]; Marshal.Copy(buf, b, 0, b.Length);
            _netSend?.Invoke(client, b, (flags & 1) != 0);
        };
        _netPollCb = () => _netPump?.Invoke();
        NetActive = true;
        ((delegate* unmanaged[Cdecl]<ushort, nint, nint, void>)_netStart)(clientId,
            Marshal.GetFunctionPointerForDelegate(_netSendCb), Marshal.GetFunctionPointerForDelegate(_netPollCb));
        return true;
    }
    public void NetReceive(ushort from, ReadOnlySpan<byte> data)
    {
        if (!NetActive || _netReceive == 0) return;
        fixed (byte* p = data) ((delegate* unmanaged[Cdecl]<byte*, nuint, ushort, void>)_netReceive)(p, (nuint)data.Length, from);
    }
    public bool NetPeerConnected(ushort id) => !NetActive || _netConnected == 0 || ((delegate* unmanaged[Cdecl]<ushort, byte>)_netConnected)(id) != 0;
    public void NetPeerDisconnected(ushort id) { if (NetActive && _netDisconnected != 0) ((delegate* unmanaged[Cdecl]<ushort, void>)_netDisconnected)(id); }
    public void NetStop()
    {
        if (!NetActive) return;
        if (_netStop != 0) ((delegate* unmanaged[Cdecl]<void>)_netStop)();
        NetActive = false; _netSend = null; _netPump = null;
    }

    // ---- Rappels du moteur ----------------------------------------------------------------

    void OnVideo(nint data, uint w, uint h, nuint pitch)
    {
        if (data == 0 || w == 0 || h == 0 || w > 2048 || h > 2048) return; // image répétée
        int width = (int)w, height = (int)h, n = width * height;
        if (_frame.Length < n) _frame = new int[n];
        fixed (int* dst0 = _frame)
        {
            for (int y = 0; y < height; y++)
            {
                byte* src = (byte*)data + (nuint)y * pitch; int* dst = dst0 + y * width;
                switch (_pixelFormat)
                {
                    case 1: for (int x = 0; x < width; x++) dst[x] = ((int*)src)[x] | unchecked((int)0xFF000000); break;
                    case 2:
                        for (int x = 0; x < width; x++)
                        {
                            int c = ((ushort*)src)[x]; int r = c >> 11, g = (c >> 5) & 63, b = c & 31;
                            dst[x] = unchecked((int)0xFF000000) | ((r << 3 | r >> 2) << 16) | ((g << 2 | g >> 4) << 8) | (b << 3 | b >> 2);
                        }
                        break;
                    default:
                        for (int x = 0; x < width; x++)
                        {
                            int c = ((ushort*)src)[x]; int r = (c >> 10) & 31, g = (c >> 5) & 31, b = c & 31;
                            dst[x] = unchecked((int)0xFF000000) | ((r << 3 | r >> 2) << 16) | ((g << 3 | g >> 2) << 8) | (b << 3 | b >> 2);
                        }
                        break;
                }
            }
        }
        Width = width; Height = height; Drew = true;
    }

    void OnAudio(short l, short r) { Ensure(2); _audio[AudioCount++] = l; _audio[AudioCount++] = r; }
    nuint OnAudioBatch(nint data, nuint frames)
    {
        int n = (int)frames * 2; Ensure(n);
        Marshal.Copy(data, _audio, AudioCount, n); AudioCount += n; return frames;
    }
    void Ensure(int more) { if (AudioCount + more > _audio.Length) Array.Resize(ref _audio, Math.Max(_audio.Length * 2, AudioCount + more)); }

    short OnInput(uint port, uint device, uint index, uint id)
    {
        if (port != 0) return 0;
        switch (device & 0xFF)
        {
            case 1: // joypad
                return id == 256 ? (short)_input.Buttons : id < 16 && ((int)_input.Buttons >> (int)id & 1) != 0 ? (short)1 : (short)0;
            case 6: // pointeur : écran tactile dans la moitié basse d'une image 256x384
                if (index != 0) return 0;
                return id switch
                {
                    0 => (short)Math.Clamp((_input.TouchX + 0.5) / 256 * 65534 - 32767, -32767, 32767),
                    1 => (short)Math.Clamp((_input.TouchY + 192.5) / 384 * 65534 - 32767, -32767, 32767),
                    2 => _input.Touching ? (short)1 : (short)0,
                    3 => _input.Touching ? (short)1 : (short)0,
                    _ => 0,
                };
            default: return 0;
        }
    }

    byte OnEnvironment(uint cmd, nint data)
    {
        const byte yes = 1, no = 0;
        switch (cmd & 0xFFFF)
        {
            case 3: *(byte*)data = 1; return yes;
            case 6: Log?.Invoke($"[{Info.Id}] {Marshal.PtrToStringUTF8(*(nint*)data)}"); return yes;
            case 8 or 11 or 18 or 35 or 42 or 44 or 55: return cmd == 44 || cmd < 0x10000 || (cmd & 0xFFFF) == 42 ? yes : no;
            case 9 or 30: *(nint*)data = _systemDir; return yes;
            case 31: *(nint*)data = _saveDir; return yes;
            case 10: _pixelFormat = *(int*)data; return _pixelFormat is >= 0 and <= 2 ? yes : no;
            case 15:
                {
                    var v = (nint*)data; var key = Marshal.PtrToStringUTF8(v[0]);
                    if (key == null || !_options.TryGetValue(key, out var val)) { v[1] = 0; return no; }
                    var id = key + "\0" + val;
                    if (!_optionPtrs.TryGetValue(id, out var p)) _optionPtrs[id] = p = Utf8(val);
                    v[1] = p; return yes;
                }
            case 16: // options au format historique : "Description; défaut|choix|choix"
                for (var v = (nint*)data; v[0] != 0; v += 2)
                {
                    var key = Marshal.PtrToStringUTF8(v[0])!; var desc = Marshal.PtrToStringUTF8(v[1]) ?? "";
                    var i = desc.IndexOf(';'); if (i < 0) continue;
                    var choices = desc[(i + 1)..].Trim().Split('|');
                    _optionChoices[key] = choices;
                    if (!_options.TryGetValue(key, out var cur)) _options[key] = choices[0];
                    else if (!choices.Contains(cur)) { Log?.Invoke($"[{Info.Id}] option {key}={cur} inconnue, choix : {string.Join("|", choices)}"); _options[key] = choices[0]; }
                }
                return yes;
            case 17: *(byte*)data = _optionsDirty ? (byte)1 : (byte)0; _optionsDirty = false; return yes;
            case 23: *(nint*)data = Keep(new RumbleCb((_, _, s) => { Rumble?.Invoke(s); return 1; })); return yes;
            case 27: *(nint*)data = Keep(new LogCb(OnLog)); return yes;
            case 32: ApplyAv(*(AvInfo*)data); return yes;
            case 36:
                {
                    var descs = *(MemDesc**)data; var count = *(uint*)(data + 8);
                    _maps.Clear();
                    for (int i = 0; i < count; i++)
                    {
                        var d = descs[i];
                        if (d.Ptr == 0 || d.Len == 0 || d.Space != 0 && Marshal.PtrToStringUTF8(d.Space) is { Length: > 0 }) continue;
                        _maps.Add(new((uint)d.Start, (uint)d.Len, d.Ptr + (nint)d.Offset, (d.Flags & 1) != 0 || d.Start is >= 0x08000000 and < 0x0E000000 && System == GameSystem.GameBoyAdvance));
                    }
                    return yes;
                }
            case 37: return yes;
            case 38: if (Username == null) { *(nint*)data = 0; return no; } *(nint*)data = Utf8(Username); return yes;
            case 39: *(uint*)data = 0; return yes;
            case 47: *(int*)data = 3; return yes;
            case 49: *(byte*)data = 0; return yes;
            case 51: return yes;
            case 52: *(uint*)data = 0; return yes;
            case 59: *(uint*)data = 0; return yes;
            case 61: *(uint*)data = 1; return yes;
            case 74: *(byte*)data = 1; return yes;
            case 78:
                {
                    var p = (nint*)data; if (data == 0) return yes;
                    (_netStart, _netReceive, _netStop, _netPoll, _netConnected, _netDisconnected) = (p[0], p[1], p[2], p[3], p[4], p[5]);
                    return yes;
                }
            default: return no;
        }
    }

    void OnLog(int level, nint fmt, nint a, nint b, nint c)
    {
        if (level < 1 || Log == null) return;
        var f = Marshal.PtrToStringUTF8(fmt)?.TrimEnd();
        if (!string.IsNullOrEmpty(f)) Log($"[{Info.Id}] {f}");
    }

    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        NetStop();
        if (_loaded) ((delegate* unmanaged[Cdecl]<void>)Sym("retro_unload_game"))();
        _loaded = false; _maps.Clear();
        ((delegate* unmanaged[Cdecl]<void>)Sym("retro_deinit"))();
        NativeLibrary.Free(_lib);
        if (_romCopy != 0) Marshal.FreeHGlobal(_romCopy);
        if (_tempRom != null) try { File.Delete(_tempRom); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var p in _allocs) Marshal.FreeCoTaskMem(p);
        _keep.Clear();
    }
}
