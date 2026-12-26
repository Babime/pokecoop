using System.Diagnostics;
using System.Runtime.InteropServices;
namespace PokeCoop.Core.Net;

/// <summary>Garantit que les programmes lancés par PokeCoop s'arrêtent avec lui, même après un plantage (Job Object Windows).</summary>
public static class ChildProcesses
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateJobObjectW(nint attr, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint job, int cls, ref Limits info, int len);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint job, nint process);
    [StructLayout(LayoutKind.Sequential)] struct Limits { public long A, B; public uint Flags; public nuint Min, Max; public uint Active; public nint Affinity; public uint Prio, Sched; public ulong I0, I1, I2, I3, I4, I5; public nuint M0, M1, M2, M3; }
    static nint _job;
    public static void Track(Process p)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (_job == 0) { _job = CreateJobObjectW(0, null); var l = new Limits { Flags = 0x2000 }; SetInformationJobObject(_job, 9, ref l, Marshal.SizeOf<Limits>()); }
        try { AssignProcessToJobObject(_job, p.Handle); } catch (InvalidOperationException) { }
    }
}
