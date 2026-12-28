namespace PokeCoop.Core.Emulation;

/// <summary>
/// Change la durée d'un son sans changer sa hauteur (méthode WSOLA) : le son est découpé en morceaux de quelques centièmes de seconde,
/// raccordés en fondu là où les ondes se ressemblent le plus.
/// </summary>
sealed class TimeStretch
{
    readonly int _overlap, _hop, _seek; readonly float[] _fade;
    short[] _in = new short[16384], _out = new short[16384]; int _held, _made; double _pos; readonly short[] _tail; bool _started;
    public TimeStretch(int rate) { _overlap = Math.Max(16, rate / 100); _hop = Math.Max(64, rate * 7 / 100); _seek = Math.Max(16, rate * 3 / 200); _tail = new short[_overlap * 2]; _fade = new float[_overlap]; for (int i = 0; i < _overlap; i++) _fade[i] = (float)i / _overlap; }
    public void Reset() { _held = 0; _pos = 0; _started = false; }

    /// <param name="ratio">Durée d'entrée consommée par seconde produite : 3 = trois fois plus court.</param>
    /// <returns>Le son prêt, stéréo entrelacé ; valable jusqu'au prochain appel.</returns>
    public ReadOnlySpan<short> Process(ReadOnlySpan<short> stereo, double ratio)
    {
        if (_in.Length < _held * 2 + stereo.Length) Array.Resize(ref _in, (_held * 2 + stereo.Length) * 2);
        stereo.CopyTo(_in.AsSpan(_held * 2)); _held += stereo.Length / 2; _made = 0;
        while ((int)_pos + _seek + _hop + _overlap <= _held)
        {
            int at = _started ? Best((int)_pos) : (int)_pos;
            if (_out.Length < (_made + _hop) * 2) Array.Resize(ref _out, (_made + _hop) * 4);
            var from = _in.AsSpan(at * 2, (_hop + _overlap) * 2); var to = _out.AsSpan(_made * 2, _hop * 2); from[..(_hop * 2)].CopyTo(to);
            if (_started) for (int i = 0; i < _overlap * 2; i++) to[i] = (short)(_tail[i] + (from[i] - _tail[i]) * _fade[i >> 1]);
            from[(_hop * 2)..].CopyTo(_tail); _started = true; _made += _hop; _pos += ratio * _hop;
            int used = Math.Min((int)_pos, _held); _in.AsSpan(used * 2, (_held - used) * 2).CopyTo(_in); _held -= used; _pos -= used;
        }
        return _out.AsSpan(0, _made * 2);
    }

    int Best(int from)
    {
        int best = from; double top = double.NegativeInfinity;
        void Try(int at, int step) { double s = Likeness(at, step); if (s > top) { top = s; best = at; } }
        for (int at = from; at <= from + _seek; at += 4) Try(at, 4);
        int near = best; top = double.NegativeInfinity;
        for (int at = Math.Max(from, near - 4); at <= Math.Min(from + _seek, near + 4); at++) Try(at, 1);
        return best;
    }
    double Likeness(int at, int step)
    {
        double same = 0, power = 1;
        for (int i = 0; i < _overlap; i += step) { double a = _tail[i * 2] + _tail[i * 2 + 1], b = _in[(at + i) * 2] + _in[(at + i) * 2 + 1]; same += a * b; power += b * b; }
        return same / Math.Sqrt(power);
    }
}
