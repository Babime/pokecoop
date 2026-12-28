using System.Runtime.InteropServices;
namespace PokeCoop.Core.Emulation;

/// <summary>
/// Garde la musique à sa vitesse et à sa hauteur normales quand le jeu est accéléré ou ralenti (principe de « Music at 1x » de LinkCable).
/// DS avec DeSmuME : le pilote son du jeu et la hauteur des voies ralentissent d'autant, puis la sortie est relue à la vitesse du jeu.
/// GBA : seul le tempo de la musique ralentit ; la hauteur est rendue ensuite par <see cref="TimeStretch"/>.
/// À appeler depuis le fil d'émulation.
/// </summary>
sealed class SteadyMusic : IDisposable
{
    readonly LibretroCore _core; readonly DsSoundClock? _ds; readonly M4aTempo? _gba;
    public SteadyMusic(LibretroCore core)
    {
        _core = core;
        if (core.System == GameSystem.NintendoDS && core.Info.Id == "desmume") _ds = new(core);
        else if (core.System == GameSystem.GameBoyAdvance) _gba = new();
        core.Saving += Release;   // un état enregistré avec la musique ralentie le resterait au prochain lancement
    }
    /// <summary>La hauteur reste à corriger : le son doit passer par l'étirement au lieu de suivre la vitesse.</summary>
    public bool NeedsStretch => _gba != null;
    /// <summary>À appeler avant chaque image. Faux si ce jeu ou ce moteur ne le permet pas : le son suit alors la vitesse.</summary>
    public bool Apply(double speed)
    {
        if (Math.Abs(speed - 1) < 0.01) { Release(); return false; }
        return _ds?.Apply(speed) ?? _gba?.Apply(_core, speed) ?? false;
    }
    public void Release() { _ds?.Release(); _gba?.Release(_core); }
    public void Dispose() { _core.Saving -= Release; Release(); }
}

/// <summary>
/// Horloge du son DS dans DeSmuME. Le pilote son de Nintendo (ARM7) avance à chaque réveil d'une alarme périodique ; la mémoire ARM7
/// n'est pas annoncée par le moteur, mais elle suit la mémoire principale dans la DLL : on y reconnaît l'alarme à sa forme.
/// La hauteur des voies sort d'une constante du moteur, réglée dans la DLL chargée et elle seule. Si l'une des deux manque, rien n'est modifié.
/// </summary>
sealed unsafe class DsSoundClock(LibretroCore core)
{
    [DllImport("kernel32.dll")] static extern bool VirtualProtect(nint a, nuint size, uint prot, out uint old);
    public const uint Period = 2728; const int AlarmWords = 11, RetryFrames = 30;
    /// <summary>Horloge ARM7 / (2 × 44100 Hz) : pas de lecture d'une voie, avant division par sa période.</summary>
    internal const double PitchBase = 33513982 / 88200.0;
    double* _pitch; bool _looked; uint* _alarm; uint _handler, _written; int _wait;

    public bool Apply(double speed)
    {
        if (!_looked) { _looked = true; _pitch = FindPitch(); if (_pitch == null) LibretroCore.Log?.Invoke("[son] moteur DS non reconnu : la musique suivra la vitesse du jeu."); }
        if (_pitch == null) return false;
        if (!Valid() && !Search()) { SetPitch(PitchBase); return false; }
        uint period = (uint)Math.Round(Period * speed);
        if (_alarm[7] != period) _alarm[7] = _written = period;
        SetPitch(PitchBase * Period / period); return true;
    }
    public void Release()
    {
        if (_pitch == null) return;
        if (Valid() && _alarm[7] != Period) _alarm[7] = _written = Period;
        SetPitch(PitchBase);
    }
    bool Valid() => _alarm != null && _alarm[0] == _handler && _alarm[8] == 0 && (_alarm[7] == Period || _alarm[7] == _written);
    bool Search()
    {
        _alarm = null; if (_wait > 0) { _wait--; return false; }
        var zone = core.Arm7Memory; int at = FindAlarm(zone); if (at < 0) { _wait = RetryFrames; return false; }
        _alarm = (uint*)Unsafe(zone) + at; _handler = _alarm[0]; _written = Period; return true;
    }
    static nint Unsafe(ReadOnlySpan<uint> s) { fixed (uint* p = s) return (nint)p; }   // mémoire fixe de la DLL, jamais déplacée

    /// <summary>Alarme du pilote son : programme en mémoire ARM7, période de 2728 battements sur 64 bits, heure de départ non nulle.</summary>
    internal static int FindAlarm(ReadOnlySpan<uint> m)
    {
        for (int i = 0; i + AlarmWords <= m.Length;)
        {
            int n = m[(i + 7)..^(AlarmWords - 8)].IndexOf(Period); if (n < 0) return -1;
            i += n; if (m[i + 8] == 0 && m[i + 9] != 0 && m[i] is >= 0x037F8000 and < 0x03810000) return i;
            i++;
        }
        return -1;
    }
    double* FindPitch()
    {
        double* found = null;
        foreach (var (start, length) in core.ConstantSections)
        {
            var s = new ReadOnlySpan<double>((void*)start, length / 8); int at = 0;
            while (s[at..].IndexOf(PitchBase) is >= 0 and var n) { if (found != null) return null; found = (double*)start + at + n; at += n + 1; }
        }
        return found;
    }
    void SetPitch(double v)
    {
        if (*_pitch == v || !VirtualProtect((nint)_pitch, 8, 4, out var old)) return;
        *_pitch = v; VirtualProtect((nint)_pitch, 8, old, out _);
    }
}

/// <summary>Tempo du lecteur de musique « m4a » (Sappy), commun aux jeux Pokémon GBA et à leurs hacks.</summary>
sealed class M4aTempo
{
    const uint InfoPointer = 0x03007FF0, Magic = 0x68736D53; const int TrackSize = 80, ChannelSize = 64, MaxChannels = 12;
    uint _player; double _rest; int _written = -1; readonly Kept[] _kept = new Kept[MaxChannels];
    record struct Kept(bool On, int Phase, byte Value, double Due);
    static bool Ram(uint p) => p >> 24 is 2 or 3;

    /// <summary>Lecteur de la musique : le premier ouvert par le jeu, donc le dernier de la liste. Les autres jouent les bruitages.</summary>
    static uint Music(IGameMemory m, uint info)
    {
        if (!Ram(info) || m.U32(info) != Magic) return 0;
        uint last = 0; int n = 0;
        for (uint p = m.U32(info + 36); Ram(p) && n < 16; p = m.U32(p + 60), n++) { if (m.U32(p + 52) != Magic) return 0; last = p; }
        return last;
    }
    static int Normal(IGameMemory m, uint p) => m.U16(p + 28) * m.U16(p + 30) >> 8;

    public bool Apply(IGameMemory m, double speed)
    {
        uint info = m.U32(InfoPointer), p = Music(m, info); if (p == 0) return _player != 0;   // lecteur occupé : on garde le réglage en cours
        if (p != _player) { _player = p; _rest = 0; Array.Clear(_kept); }
        // Le pas est un entier : l'arrondi est reporté sur les images suivantes, pour ne pas dériver.
        double want = Normal(m, p) / speed + _rest; int step = (int)Math.Floor(want); _rest = want - step; _written = step;
        m.W16(p + 32, (ushort)step);
        if (speed > 1) HoldEnvelopes(m, info, p, speed);
        return true;
    }
    public void Release(IGameMemory m)
    {
        if (_player != 0 && m.U32(_player + 52) - Magic <= 1 && m.U16(_player + 32) == _written) m.W16(_player + 32, (ushort)Normal(m, _player));
        _player = 0; _written = -1; _rest = 0; Array.Clear(_kept);
    }

    /// <summary>Les notes montent et s'éteignent d'un cran par image : on n'accepte qu'un cran sur « vitesse », sinon elles seraient hachées.</summary>
    void HoldEnvelopes(IGameMemory m, uint info, uint player, double speed)
    {
        uint first = m.U32(player + 44), end = first + m.U8(player + 8) * (uint)TrackSize; int count = Math.Min((int)m.U8(info + 6), MaxChannels);
        for (int i = 0; i < count; i++)
        {
            uint c = info + 80 + (uint)(i * ChannelSize), track = m.U32(c + 44); int flags = m.U8(c);
            if ((flags & 0xC7) == 0 || (flags & 0x80) != 0 || track < first || track >= end) { _kept[i] = default; continue; }
            // Écho, relâchement ou montée/descente : octet qui avance, et son sens.
            var (at, phase, sign) = (flags & 4) != 0 ? (13u, 4, -1) : (flags & 0x40) != 0 ? (9u, 0x40, -1) : (9u, flags & 3, (flags & 3) == 3 ? 1 : -1);
            byte now = m.U8(c + at); ref var k = ref _kept[i];
            if (!k.On || k.Phase != phase || Math.Sign(now - k.Value) == -sign) { k = new(true, phase, now, 0); continue; }
            if (now == k.Value) continue;
            k.Due += 1 / speed; if (k.Due >= 1) { k.Due--; k.Value = now; } else m.W8(c + at, k.Value);
        }
    }
}
