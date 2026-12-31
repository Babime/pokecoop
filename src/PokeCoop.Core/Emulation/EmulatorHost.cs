using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using PokeCoop.Core.Storage;
namespace PokeCoop.Core.Emulation;

public interface IAudioSink
{
    void Start(int sampleRate);
    void Push(ReadOnlySpan<short> stereo, double speed);
    void Stop();
}

public sealed record EmulatorOptions(
    CoreInfo Core, string CorePath, string RomPath, GameSystem System, SaveStore Saves, string WorkDir,
    bool Resume = true, IReadOnlyDictionary<string, string>? CoreOptions = null, IReadOnlyList<string>? Cheats = null,
    Func<byte[], byte[]?>? Prepare = null, Func<LibretroCore, bool>? Resumable = null,
    Action<LibretroCore>? BeforeFrame = null, bool StartPaused = false);

/// <summary>Prend la main sur l'avancée des images (partie partagée). Renvoie faux si l'image doit attendre les autres joueurs.</summary>
public interface IFrameDriver { bool TryGetInput(LibretroCore core, InputState local, out InputState merged); void AfterFrame(LibretroCore core); double? ForcedSpeed { get; } bool AllowsStateLoad { get; } }

/// <summary>Fait tourner un jeu sur son propre fil : cadence, son, sauvegardes, reprise automatique.</summary>
public sealed class EmulatorHost : IDisposable
{
    readonly EmulatorOptions _o; readonly IAudioSink? _audio; readonly Thread _thread;
    readonly ConcurrentQueue<Action<LibretroCore>> _actions = new();
    readonly object _frameLock = new(); int[] _shown = new int[256 * 384]; int _w, _h; long _version;
    bool _shownAllowsOverlay;
    internal bool FrameAllowsOverlay { get; set; }
    /// <summary>Un autre joueur est à l'écran : il tremblerait si le jeu était dessiné moins souvent que d'ordinaire.</summary>
    internal bool KeepsImages { get; set; }
    volatile bool _stop, _paused; volatile Exception? _failure;
    readonly ManualResetEventSlim _ready = new();
    readonly string _coreSaveDir; LibretroCore? _core;

    public EmulatorOptions Options => _o;
    public Func<InputState> Input { get; set; } = () => default;
    /// <summary>Vitesse demandée : 0,5 à 5 ; 0 = sans limite.</summary>
    public double Speed { get; set; } = 1;
    /// <summary>Plafond fixé par le salon pour que tout le monde avance pareil ; 0 = aucun.</summary>
    public double SpeedLimit { get; set; }
    /// <summary>Combat à deux en cours : vitesse normale et pas d'états rapides.</summary>
    public bool Held { get => _held; set { if (value && !_held) KeepBefore(); _held = value; } }
    bool _held; string BeforePath => _o.Saves.ResumePath(_o.Core.Id) + ".avant";
    /// <summary>Garde la reprise d'avant le combat à deux : une partie partagée ne sait pas continuer un tel combat.</summary>
    void KeepBefore() { _writing.Wait(); try { if (File.Exists(_o.Saves.ResumePath(_o.Core.Id))) File.Copy(_o.Saves.ResumePath(_o.Core.Id), BeforePath, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LibretroCore.Log?.Invoke("[état] " + e.Message); } }
    public bool Muted { get; set; }
    /// <summary>Garder la musique à sa vitesse normale quand le jeu est accéléré, si le jeu et le moteur le permettent.</summary>
    public bool SteadyMusic { get; set; } = true;
    public IFrameDriver? Driver { get; set; }
    public double MeasuredFps { get; private set; }
    public double FrameMs { get; private set; }
    /// <summary>Vitesse demandée et vitesse tenue, mesurées chaque seconde.</summary>
    public SpeedReading Reading { get; private set; } = SpeedReading.Normal;
    public bool HasLink { get; private set; }
    /// <summary>Le jeu tourne sur une copie transformée de la ROM (combat à deux).</summary>
    public bool Prepared { get; private set; }
    public string CoreVersion { get; private set; } = "";
    public bool Paused { get => _paused; set => _paused = value; }
    /// <summary>Après chaque image, sur le fil d'émulation. Le tampon peut être retouché avant affichage.</summary>
    public event Action<LibretroCore, int[]>? FrameDone;
    public Func<LibretroCore, byte[]?>? SaveStateOverride { get; set; }
    public event Action<string>? Crashed;
    public event Action? Saved;

    public EmulatorHost(EmulatorOptions o, IAudioSink? audio)
    {
        _o = o; _audio = audio; _paused = o.StartPaused; _coreSaveDir = Path.Combine(o.WorkDir, "moteur");
        _thread = new Thread(Main) { IsBackground = true, Name = "Émulation", Priority = ThreadPriority.AboveNormal };
        _thread.Start(); _ready.Wait();
        if (_failure != null) { _thread.Join(); throw _failure; }
    }

    public void Post(Action<LibretroCore> a) => _actions.Enqueue(a);
    public Task<T> Do<T>(Func<LibretroCore, T> f)
    {
        var t = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_stop) { t.SetCanceled(); return t.Task; }
        _actions.Enqueue(c => { try { t.SetResult(f(c)); } catch (Exception e) { t.SetException(e); } }); return t.Task;
    }

    /// <summary>Copie la dernière image si elle a changé depuis <paramref name="version"/>.</summary>
    public bool TryCopyFrame(ref long version, ref int[] buffer, out int w, out int h) =>
        TryCopyFrame(ref version, ref buffer, out w, out h, out _);

    public bool TryCopyFrame(ref long version, ref int[] buffer, out int w, out int h, out bool allowsOverlay)
    {
        lock (_frameLock)
        {
            allowsOverlay = _shownAllowsOverlay;
            w = _w; h = _h; if (version == _version || _w == 0) return false;
            if (buffer.Length < _w * _h) buffer = new int[_w * _h];
            Array.Copy(_shown, buffer, _w * _h); version = _version; return true;
        }
    }

    // DeSmuME lit et écrit lui-même un .dsv à côté : on lui donne la partie au départ et on la reprend à chaque écriture.
    bool OwnFile => _o.Core.Id == "desmume";
    string OwnBase => Path.Combine(_coreSaveDir, Path.GetFileNameWithoutExtension(_o.RomPath));

    void Main()
    {
        LibretroCore? core = null;
        try
        {
            Directory.CreateDirectory(_coreSaveDir);
            var sav = _o.Saves.Load();
            if (OwnFile) { File.Delete(OwnBase + ".dsv"); File.Delete(OwnBase + ".sav"); if (sav != null) File.WriteAllBytes(OwnBase + ".sav", sav); }
            core = new LibretroCore(_o.Core, _o.CorePath, Path.Combine(_o.WorkDir, "systeme"), _coreSaveDir, _o.CoreOptions);
            core.Load(_o.RomPath, _o.System, _o.Prepare); Prepared = core.Prepared;
            if (!OwnFile && sav != null) core.SetSaveRam(sav);
            if (_o.Cheats is { Count: > 0 }) core.SetCheats(_o.Cheats);
            _core = core; HasLink = core.HasNetpacket; CoreVersion = $"{core.LibraryName} {core.LibraryVersion}";
            if (_o.Resume && Fresh(_o.Saves.ResumePath(_o.Core.Id)) && ReadState(_o.Saves.ResumePath(_o.Core.Id)) is { } st)
            {
                core.Run(default); core.LoadState(st);
                if (_o.Resumable is { } ok && !ok(core) && !(Fresh(BeforePath) && ReadState(BeforePath) is { } old && core.LoadState(old) && ok(core))) { core.Reset(); if (!OwnFile && sav != null) core.SetSaveRam(sav); }
            }
            _audio?.Start((int)Math.Round(core.SampleRate));
            _ready.Set();
            Loop(core);
            Persist(core, true); _writing.Wait(); SaveResume(core);
        }
        catch (Exception e) { _failure = e; LibretroCore.Log?.Invoke("[émulation] " + e); if (_ready.IsSet) Crashed?.Invoke(e.Message); }
        finally
        {
            _stop = true; _audio?.Stop(); try { core?.Dispose(); } catch { } _ready.Set();
            while (_actions.TryDequeue(out _)) { }
        }
    }

    /// <summary>Une reprise plus ancienne que la sauvegarde (partie avancée avec un autre moteur, import…) effacerait des progrès : on l'ignore.</summary>
    bool Fresh(string p) => File.Exists(p) && (!File.Exists(_o.Saves.SavPath) || File.GetLastWriteTimeUtc(p) >= File.GetLastWriteTimeUtc(_o.Saves.SavPath));

    void Loop(LibretroCore core)
    {
        using var timer = new PreciseTimer(); var clock = Stopwatch.StartNew(); using var music = new SteadyMusic(core); var pace = new Pace(); TimeStretch? stretch = null;
        int[] composed = [];
        double next = 0; long frames = 0, fpsAt = 0; double busy = 0, asked = 1, aimed = 1; int sinceSave = 0, sinceResume = 0, drawn = 0, skipped = 0; var budget = new DrawBudget();
        void Measure(double now) { frames = 0; busy = 0; fpsAt = (long)(now * 1000); }
        while (!_stop)
        {
            while (_actions.TryDequeue(out var a)) a(core);
            var driver = Driver; if (driver != null) music.Release();   // la mémoire d'une partie partagée doit rester la même chez tous
            if (_paused && driver == null) { timer.Wait(0.008); next = clock.Elapsed.TotalSeconds; pace.Restart(); Measure(next); Reading = SpeedReading.Normal; continue; }
            var input = Input();
            if (driver != null && !driver.TryGetInput(core, input, out input)) { timer.Wait(0.001); if (clock.Elapsed.TotalSeconds > next + 0.1) next = clock.Elapsed.TotalSeconds; continue; }
            var t0 = clock.Elapsed.TotalSeconds;
            _o.BeforeFrame?.Invoke(core);
            var wanted = driver?.ForcedSpeed ?? (Held ? 1 : Speed); var speed = driver == null ? SpeedReading.Under(wanted, SpeedLimit) : wanted;
            double heard = pace.Next(t0, speed, core.Fps); bool steady = false;
            if (SteadyMusic && driver == null && _audio != null) steady = music.Apply(heard); else music.Release();
            core.Run(input); driver?.AfterFrame(core);
            // Une mesure à cheval sur deux vitesses ne voudrait rien dire.
            if (wanted != asked || speed != aimed) { asked = wanted; aimed = speed; Measure(t0); Reading = new(wanted, speed, 0, 0); }
            if (!(steady && music.NeedsStretch)) stretch = null;
            if (!Muted && _audio != null && core.Audio.Length > 0)
            {
                if (!steady) _audio.Push(core.Audio, speed <= 0 ? 8 : speed);
                else if (!music.NeedsStretch) _audio.Push(core.Audio, heard);
                else if ((stretch ??= new((int)Math.Round(core.SampleRate))).Process(core.Audio, heard) is { Length: > 0 } ready) _audio.Push(ready, 1);
            }
            int[] frame = core.Frame;
            if (FrameDone is { } frameDone)
            {
                // Un moteur peut annoncer une image dupliquée. Garder son tampon sans surimpression.
                int length = core.Width * core.Height;
                if (composed.Length < length) composed = new int[length];
                frame.AsSpan(0, length).CopyTo(composed);
                frameDone(core, composed);
                frame = composed;
            }
            // En accéléré, inutile de recopier beaucoup plus de 60 images par seconde pour l'affichage.
            if (skipped > 0) { if (core.Drew && ++drawn % DrawBudget.ShowEvery(speed, skipped) == 0) Publish(core, frame); }
            else if (speed is > 0 and <= 1.01 || core.FrameCount % Math.Max(1, (int)(speed <= 0 ? 8 : speed)) == 0) Publish(core, frame);
            // Dessiner coûte cher sur DS. Une image sur deux suffit : les jeux n'en montrent une nouvelle que toutes les deux images.
            // Si le PC ne tient pas la vitesse, on en dessine encore moins, sauf quand un autre joueur est à l'écran (la carte aurait un temps
            // de retard et il tremblerait) et en partie partagée (tous les moteurs doivent faire le même travail).
            if (_o.Core.SkipOption is { } option)
            {
                int skip = wanted is > 0 and < 2 ? 0 : driver != null || KeepsImages ? DrawBudget.Usual : budget.Skip;
                if (skip != skipped) { skipped = skip; drawn = 0; core.SetOption(option, skip.ToString()); }
            }
            if (++sinceSave >= 60) { sinceSave = 0; Persist(core, false); }
            if (++sinceResume >= 1800) { sinceResume = 0; if (driver == null) SaveResumeAside(core); }
            var t1 = clock.Elapsed.TotalSeconds; busy += t1 - t0; frames++;
            if (t1 * 1000 - fpsAt >= 1000) { MeasuredFps = frames * 1000.0 / (t1 * 1000 - fpsAt); FrameMs = busy * 1000 / frames; Reading = SpeedReading.Of(wanted, speed, MeasuredFps / core.Fps, 1000 / (FrameMs * core.Fps)); if (driver == null && !KeepsImages) budget.Next(wanted, Reading); Measure(t1); }
            if (speed <= 0) { next = t1; continue; }
            next += 1 / (core.Fps * speed);
            if (t1 > next + 0.1) next = t1;                 // trop de retard : on repart de maintenant
            else if (next - t1 > 0.0005) timer.Wait(next - t1);
        }
    }

    void Publish(LibretroCore core, int[] frame)
    {
        lock (_frameLock)
        {
            int n = core.Width * core.Height; if (_shown.Length < n) _shown = new int[n];
            Array.Copy(frame, _shown, n); _w = core.Width; _h = core.Height; _shownAllowsOverlay = FrameAllowsOverlay; _version++;
        }
    }

    byte[]? _lastSave; DateTime _ownStamp; int _changed;
    void Persist(LibretroCore core, bool force)
    {
        try
        {
            if (OwnFile)
            {
                var f = new FileInfo(OwnBase + ".dsv"); if (!f.Exists || f.LastWriteTimeUtc == _ownStamp && !force) return;
                var stamp = f.LastWriteTimeUtc; byte[] d;
                using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { d = new byte[s.Length]; s.ReadExactly(d); }
                if (!force && stamp != _ownPending) { _ownPending = stamp; return; }   // attendre que le moteur ait fini d'écrire
                _ownStamp = stamp; if (SaveStore.IsDsv(d)) d = d[..^SaveStore.DsvFooter];
                if (Blank(d) && _o.Saves.Load() == null) return;
                _o.Saves.Save(d); Saved?.Invoke(); return;
            }
            var cur = core.GetSaveRam(); if (cur == null) return;
            _lastSave ??= cur;
            if (!cur.AsSpan().SequenceEqual(_lastSave)) { _lastSave = cur; _changed = 1; if (!force) return; }
            if (_changed == 0) return;
            _changed = 0; if (Blank(cur) && _o.Saves.Load() == null) return;
            _o.Saves.Save(cur); Saved?.Invoke();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LibretroCore.Log?.Invoke("[sauvegarde] " + e.Message); }
    }
    DateTime _ownPending;
    static bool Blank(byte[] d) => !d.AsSpan().ContainsAnyExcept((byte)0xFF) || !d.AsSpan().ContainsAnyExcept((byte)0);

    /// <summary>Copie de secours de la partie telle qu'elle est maintenant. À appeler sur le fil d'émulation.</summary>
    public void Backup() { if (_core is { } c) Persist(c, true); try { _o.Saves.Backup(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LibretroCore.Log?.Invoke("[sauvegarde] " + e.Message); } }

    byte[]? CaptureState(LibretroCore core) => SaveStateOverride is { } f ? f(core) : core.SaveState();
    void SaveResume(LibretroCore core) { if (CaptureState(core) is { } s) WriteState(_o.Saves.ResumePath(_o.Core.Id), s); }
    Task _writing = Task.CompletedTask;
    /// <summary>Pendant le jeu, seule la copie de l'état arrête l'émulation ; la compression et le disque prennent bien plus de temps et se font à côté.</summary>
    void SaveResumeAside(LibretroCore core)
    {
        if (!_writing.IsCompleted || CaptureState(core) is not { } s) return;
        var path = _o.Saves.ResumePath(_o.Core.Id); var taken = DateTime.UtcNow;
        // Datée de la copie, pas de la fin de l'écriture : une sauvegarde faite entre-temps doit rester la plus récente (voir Fresh).
        _writing = Task.Run(() => { WriteState(path, s); try { File.SetLastWriteTimeUtc(path, taken); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LibretroCore.Log?.Invoke("[état] " + e.Message); } });
    }
    public static void WriteState(string path, byte[] s)
    {
        try { using var ms = new MemoryStream(); using (var d = new DeflateStream(ms, CompressionLevel.Fastest, true)) d.Write(s); AtomicFile.Write(path, ms.ToArray()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LibretroCore.Log?.Invoke("[état] " + e.Message); }
    }
    public static byte[]? ReadState(string path)
    {
        try { if (!File.Exists(path)) return null; using var d = new DeflateStream(File.OpenRead(path), CompressionMode.Decompress); using var ms = new MemoryStream(); d.CopyTo(ms); return ms.ToArray(); }
        catch (Exception e) when (e is IOException or InvalidDataException) { return null; }
    }
    public Task<bool> SaveSlot(int slot) => Do(c => { if (Held || CaptureState(c) is not { } s) return false; WriteState(_o.Saves.StatePath(_o.Core.Id, slot), s); return true; });
    public Task<bool> LoadSlot(int slot) => Do(c => !Held && Driver is not { AllowsStateLoad: false } && ReadState(_o.Saves.StatePath(_o.Core.Id, slot)) is { } s && c.LoadState(s));

    public void Dispose()
    {
        _stop = true; if (Thread.CurrentThread != _thread) _thread.Join(5000);
    }
}

/// <param name="Wanted">Vitesse demandée ; 0 = sans limite.</param>
/// <param name="Aimed">Vitesse visée, plafond du salon compris.</param>
/// <param name="Real">Vitesse tenue pendant la dernière seconde ; 0 : pas encore mesurée.</param>
/// <param name="Capacity">Vitesse que ce PC pourrait tenir s'il n'attendait jamais ; 0 : pas encore mesurée.</param>
public sealed record SpeedReading(double Wanted, double Aimed, double Real, double Capacity)
{
    public static readonly SpeedReading Normal = new(1, 1, 0, 0);
    public bool Fast => Wanted is <= 0 or > 1;
    /// <summary>Le PC ne suit pas.</summary>
    public bool Late => Real > 0 && Aimed > 0 && Real < Aimed * 0.95;
    /// <param name="able">Vitesse possible d'après le temps de calcul. Un PC en retard perd aussi du temps ailleurs : seule la vitesse tenue compte alors.</param>
    internal static SpeedReading Of(double wanted, double aimed, double real, double able) { var r = new SpeedReading(wanted, aimed, real, able); return r.Late ? r with { Capacity = Math.Min(able, real) } : r; }
    internal static double Under(double speed, double limit) => limit <= 0 ? speed : speed <= 0 ? limit : Math.Min(speed, limit);
}

/// <summary>Vitesse réellement tenue : celle demandée, ou celle mesurée si le PC ne suit pas ou si la vitesse est sans limite.</summary>
sealed class Pace
{
    const double Window = 0.25; double _asked = double.NaN, _speed = 1, _since = double.NaN; int _frames;
    /// <summary>Oublie la mesure en cours, après une pause.</summary>
    public void Restart() => _since = double.NaN;
    /// <param name="now">Heure du début de l'image, en secondes.</param>
    public double Next(double now, double asked, double fps)
    {
        if (asked == 1) { _asked = 1; return _speed = 1; }
        if (asked != _asked) { _asked = asked; _speed = asked > 0 ? asked : 8; _since = double.NaN; }
        if (double.IsNaN(_since)) { _since = now; _frames = 0; return _speed; }
        _frames++; double t = now - _since; if (t < Window) return _speed;
        double real = Math.Clamp(_frames / t / fps, 0.25, 16); _since = now; _frames = 0;
        double to = asked > 0 && real > asked * 0.95 ? asked : real; if (to == asked || Math.Abs(to / _speed - 1) > 0.02) _speed = to;
        return _speed;
    }
}

/// <summary>Attente précise à moins d'une milliseconde, sans faire tourner le processeur à vide.</summary>
sealed class PreciseTimer : IDisposable
{
    [DllImport("kernel32.dll")] static extern nint CreateWaitableTimerExW(nint a, nint n, uint flags, uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(nint h, ref long due, int period, nint cb, nint arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(nint h, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    readonly nint _h = OperatingSystem.IsWindows() ? CreateWaitableTimerExW(0, 0, 2, 0x1F0003) : 0;
    public void Wait(double seconds)
    {
        if (_h == 0) { Thread.Sleep(Math.Max(1, (int)(seconds * 1000))); return; }
        long due = -(long)(seconds * 1e7); if (due == 0) return;
        SetWaitableTimer(_h, ref due, 0, 0, 0, false); WaitForSingleObject(_h, 1000);
    }
    public void Dispose() { if (_h != 0) CloseHandle(_h); }
}
