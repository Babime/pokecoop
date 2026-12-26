using System.Runtime.InteropServices;
using PokeCoop.Core.Emulation;
namespace PokeCoop.App.Services;

/// <summary>Sortie son Windows (waveOut) : environ 60 ms d'avance, avec léger ajustement de hauteur pour ne jamais craquer.</summary>
public sealed class AudioOut : IAudioSink, IDisposable
{
    [DllImport("winmm.dll")] static extern int waveOutOpen(out nint h, int dev, ref Format f, nint cb, nint inst, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(nint h, nint hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(nint h, nint hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(nint h, nint hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(nint h);
    [DllImport("winmm.dll")] static extern int waveOutClose(nint h);
    [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Format { public ushort Tag, Ch; public uint Rate, Bps; public ushort Align, Bits, Size; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public nint Data; public uint Len, Recorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }
    const int Out = 48000, Block = 480, Blocks = 24, Target = 6; // blocs de 10 ms
    static readonly int HeaderSize = Marshal.SizeOf<Header>();
    readonly object _lock = new(); nint _h; readonly nint[] _hdr = new nint[Blocks]; readonly nint[] _buf = new nint[Blocks]; int _next, _fill; readonly short[] _cur = new short[Block * 2];
    double _pos, _in = 32768; short _pl, _pr;
    public double Volume { get; set; } = 0.7;

    public void Start(int rate)
    {
        lock (_lock)
        {
            Close(); _in = rate; var f = new Format { Tag = 1, Ch = 2, Rate = Out, Bits = 16, Align = 4, Bps = Out * 4 };
            if (waveOutOpen(out _h, -1, ref f, 0, 0, 0) != 0) { _h = 0; return; }
            for (int i = 0; i < Blocks; i++)
            {
                _buf[i] = Marshal.AllocHGlobal(Block * 4); _hdr[i] = Marshal.AllocHGlobal(HeaderSize);
                Marshal.StructureToPtr(new Header { Data = _buf[i], Len = Block * 4 }, _hdr[i], false); waveOutPrepareHeader(_h, _hdr[i], HeaderSize);
            }
            _next = _fill = 0; _pos = 0;
        }
    }
    bool Busy(int i) => (Marshal.ReadInt32(_hdr[i], (int)Marshal.OffsetOf<Header>("Flags")) & 0x10) != 0;
    int Queued() { int n = 0; for (int i = 0; i < Blocks; i++) if (Busy(i)) n++; return n; }

    public void Push(ReadOnlySpan<short> s, double speed)
    {
        lock (_lock)
        {
            if (_h == 0) return; int q = Queued();
            if (q == 0) for (int i = 0; i < Target / 2; i++) { Array.Clear(_cur); Submit(); }   // après une coupure, on reconstitue un peu d'avance
            // Ajuste d'au plus 1 % pour garder l'avance visée ; en accéléré, le son suit la vitesse.
            double step = _in * speed / Out * (1 + Math.Clamp((q - Target) * 0.0025, -0.01, 0.01)); int n = s.Length / 2; float v = (float)(Volume * Volume);
            while (_pos < n)
            {
                int i = (int)_pos; double k = _pos - i;
                short l0 = i == 0 ? _pl : s[(i - 1) * 2], r0 = i == 0 ? _pr : s[(i - 1) * 2 + 1];
                _cur[_fill * 2] = (short)((l0 + (s[i * 2] - l0) * k) * v); _cur[_fill * 2 + 1] = (short)((r0 + (s[i * 2 + 1] - r0) * k) * v);
                if (++_fill == Block) { _fill = 0; Submit(); }
                _pos += step;
            }
            _pos -= n; if (n > 0) { _pl = s[^2]; _pr = s[^1]; }
        }
    }
    void Submit()
    {
        if (Busy(_next)) return; // file pleine : on saute ce bloc
        Marshal.Copy(_cur, 0, _buf[_next], _cur.Length); waveOutWrite(_h, _hdr[_next], HeaderSize); _next = (_next + 1) % Blocks;
    }
    public void Stop() { lock (_lock) Close(); }
    void Close()
    {
        if (_h == 0) return; waveOutReset(_h);
        for (int i = 0; i < Blocks; i++) { waveOutUnprepareHeader(_h, _hdr[i], HeaderSize); Marshal.FreeHGlobal(_hdr[i]); Marshal.FreeHGlobal(_buf[i]); }
        waveOutClose(_h); _h = 0;
    }
    public void Dispose() => Stop();
}
