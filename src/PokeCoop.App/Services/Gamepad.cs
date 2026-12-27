using System.Runtime.InteropServices;
using PokeCoop.Core.Emulation;
namespace PokeCoop.App.Services;

/// <summary>Manettes : XInput (Xbox et compatibles), sinon l'API joystick de Windows (PlayStation, Switch, génériques).</summary>
public static class Gamepad
{
    [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet; public ushort Buttons; public byte Lt, Rt; public short Lx, Ly, Rx, Ry; }
    [StructLayout(LayoutKind.Sequential)] struct XRumble { public ushort Low, High; }
    [DllImport("xinput1_4.dll")] static extern int XInputGetState(int i, out XState s);
    [DllImport("xinput1_4.dll")] static extern int XInputSetState(int i, ref XRumble r);
    [StructLayout(LayoutKind.Sequential)] struct JoyInfo { public int Size, Flags, X, Y, Z, R, U, V, Buttons, Number, Pov, R1, R2; }
    [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JoyInfo i);
    static int _x = -1, _j = -1; static long _scan;
    static int _disconnectCount;
    /// <summary>Les essais automatiques ne lisent pas la manette du joueur, qui s'en sert peut-être ailleurs.</summary>
    public static bool Ignored;
    /// <summary>Les essais automatiques jouent ici la manette, à la place de la vraie.</summary>
    public static PadButtons? Simulated;
    /// <summary>Manette Xbox ou compatible : ses boutons ont un nom connu.</summary>
    public static bool Xbox => _x >= 0;
    public static bool Connected => Simulated != null || _x >= 0 || _j >= 0;
    public static int DisconnectCount => Volatile.Read(ref _disconnectCount);
    /// <summary>Boutons physiques, nommés selon leur place : A = bas ou droite selon la manette, comme sur une console.</summary>
    public static PadButtons Raw()
    {
        if (Simulated is { } fake) return fake;
        if (Ignored) return 0;
        var now = Environment.TickCount64;
        if (!Connected && now > _scan) { _scan = now + 2000; Scan(); }
        if (_x >= 0)
        {
            if (XInputGetState(_x, out var s) != 0) { _x = -1; Interlocked.Increment(ref _disconnectCount); return 0; }
            PadButtons b = 0; void M(int bit, PadButtons p) { if ((s.Buttons & bit) != 0) b |= p; }
            M(1, PadButtons.Up); M(2, PadButtons.Down); M(4, PadButtons.Left); M(8, PadButtons.Right); M(16, PadButtons.Start); M(32, PadButtons.Select);
            M(64, PadButtons.L3); M(128, PadButtons.R3); M(256, PadButtons.L); M(512, PadButtons.R);
            M(0x1000, PadButtons.B); M(0x2000, PadButtons.A); M(0x4000, PadButtons.Y); M(0x8000, PadButtons.X); // disposition Nintendo : A à droite
            if (s.Lt > 80) b |= PadButtons.L2; if (s.Rt > 80) b |= PadButtons.R2;
            return b | Stick(s.Lx / 32768.0, -s.Ly / 32768.0);
        }
        if (_j >= 0)
        {
            var i = new JoyInfo { Size = Marshal.SizeOf<JoyInfo>(), Flags = 0xFF }; if (joyGetPosEx(_j, ref i) != 0) { _j = -1; Interlocked.Increment(ref _disconnectCount); return 0; }
            PadButtons b = 0; PadButtons[] map = [PadButtons.Y, PadButtons.B, PadButtons.A, PadButtons.X, PadButtons.L, PadButtons.R, PadButtons.L2, PadButtons.R2, PadButtons.Select, PadButtons.Start, PadButtons.L3, PadButtons.R3];
            for (int k = 0; k < map.Length; k++) if ((i.Buttons >> k & 1) != 0) b |= map[k];
            if (i.Pov is >= 0 and < 36000) { if (i.Pov is > 29000 or < 7000) b |= PadButtons.Up; if (i.Pov is > 11000 and < 25000) b |= PadButtons.Down; if (i.Pov is > 2000 and < 16000) b |= PadButtons.Right; if (i.Pov is > 20000 and < 34000) b |= PadButtons.Left; }
            return b | Stick(i.X / 32768.0 - 1, i.Y / 32768.0 - 1);
        }
        return 0;
    }
    static PadButtons Stick(double x, double y)
    {
        PadButtons b = 0; const double d = 0.45;
        if (x < -d) b |= PadButtons.Left; if (x > d) b |= PadButtons.Right; if (y < -d) b |= PadButtons.Up; if (y > d) b |= PadButtons.Down; return b;
    }
    static void Scan()
    {
        try { for (int i = 0; i < 4; i++) if (XInputGetState(i, out _) == 0) { _x = i; return; } } catch (DllNotFoundException) { }
        for (int i = 0; i < 4; i++) { var j = new JoyInfo { Size = Marshal.SizeOf<JoyInfo>(), Flags = 0xFF }; if (joyGetPosEx(i, ref j) == 0) { _j = i; return; } }
    }
    /// <summary>remap : fonction du jeu → bouton physique.</summary>
    public static PadButtons Read(IReadOnlyDictionary<PadButtons, PadButtons> remap) => Remap(Raw(), remap);
    public static PadButtons Remap(PadButtons raw, IReadOnlyDictionary<PadButtons, PadButtons> remap)
    {
        if (remap.Count == 0 || raw == 0) return raw;
        PadButtons b = 0; for (int i = 0; i < 16; i++) { var f = (PadButtons)(1 << i); if ((raw & (remap.TryGetValue(f, out var p) ? p : f)) != 0) b |= f; }
        return b;
    }
    public static void Rumble(int strength) { if (_x < 0) return; var r = new XRumble { Low = (ushort)strength, High = (ushort)(strength / 2) }; XInputSetState(_x, ref r); }
}
