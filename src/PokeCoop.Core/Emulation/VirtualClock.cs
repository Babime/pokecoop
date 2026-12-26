using System.Runtime.InteropServices;
using System.Text;
namespace PokeCoop.Core.Emulation;

/// <summary>
/// Heure commune pour la partie partagée. Les jeux DS et les cartouches à horloge lisent l'heure du PC : deux joueurs n'ont
/// jamais la même à l'image près, ni forcément le même fuseau. On remplace, dans le moteur chargé et lui seul, les fonctions
/// d'heure par une horloge qui avance avec les images.
/// </summary>
sealed unsafe class VirtualClock
{
    [DllImport("kernel32.dll")] static extern bool VirtualProtect(nint a, nuint size, uint prot, out uint old);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate long TimeFn(long* t);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void OutFn(void* p);
    readonly List<Delegate> _keep = []; readonly Func<double> _seconds;
    /// <param name="seconds">Heure locale commune, en secondes depuis 1970.</param>
    public VirtualClock(nint module, Func<double> seconds)
    {
        _seconds = seconds;
        var crt = NativeLibrary.Load("msvcrt.dll");
        Dictionary<string, nint> hooks = new()
        {
            ["_time64"] = Fn(new TimeFn(t => { var v = (long)_seconds(); if (t != null) *t = v; return v; })),
            ["GetSystemTime"] = Fn(new OutFn(p => { var d = Now(); var s = (ushort*)p; s[0] = (ushort)d.Year; s[1] = (ushort)d.Month; s[2] = (ushort)d.DayOfWeek; s[3] = (ushort)d.Day; s[4] = (ushort)d.Hour; s[5] = (ushort)d.Minute; s[6] = (ushort)d.Second; s[7] = (ushort)d.Millisecond; })),
            ["GetSystemTimeAsFileTime"] = Fn(new OutFn(p => *(long*)p = Now().ToFileTimeUtc())),
            // L'heure fournie est déjà locale : ne pas appliquer le fuseau de chaque PC.
            ["_localtime64"] = NativeLibrary.GetExport(crt, "_gmtime64"), ["_mktime64"] = NativeLibrary.GetExport(crt, "_mkgmtime64"),
        };
        Patch((byte*)module, hooks);
    }
    DateTime Now() => DateTime.UnixEpoch.AddMilliseconds(Math.Floor(_seconds() * 1000));
    nint Fn(Delegate d) { _keep.Add(d); return Marshal.GetFunctionPointerForDelegate(d); }

    /// <summary>Remplace des entrées de la table d'importation d'une DLL 64 bits déjà chargée.</summary>
    static void Patch(byte* m, Dictionary<string, nint> hooks)
    {
        byte* pe = m + *(int*)(m + 0x3C); if (*(uint*)pe != 0x4550 || *(ushort*)(pe + 24) != 0x20B) return;
        uint rva = *(uint*)(pe + 24 + 112 + 8); if (rva == 0) return;
        for (uint* d = (uint*)(m + rva); d[3] != 0; d += 5)
        {
            if (d[0] == 0) continue;
            for (ulong* name = (ulong*)(m + d[0]), slot = (ulong*)(m + d[4]); *name != 0; name++, slot++)
            {
                if ((*name >> 63) != 0) continue; byte* s = m + *name + 2; int n = 0; while (s[n] != 0) n++;
                if (!hooks.TryGetValue(Encoding.ASCII.GetString(s, n), out var to) || !VirtualProtect((nint)slot, 8, 4, out var old)) continue;
                *slot = (ulong)to; VirtualProtect((nint)slot, 8, old, out _);
            }
        }
    }
}
