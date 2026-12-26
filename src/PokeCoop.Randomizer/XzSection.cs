namespace PokeCoop.Randomizer;

/// <summary>
/// Compression secondaire LZMA de xdelta3 : un flux XZ (un seul filtre LZMA2) par type de section,
/// poursuivi d'une fenêtre à l'autre et vidé (« sync flush ») à la fin de chacune. Le flux n'est jamais terminé.
/// </summary>
internal sealed class XzSection
{
    private const string Corrupt = "Le fichier de patch est abîmé ou incomplet.";

    private byte[] _out = new byte[1 << 16];
    private int _length, _dictStart;
    private bool _started, _needDictReset = true, _needProperties = true;

    // État LZMA, conservé entre les morceaux.
    private int _lc, _lp, _pb, _state;
    private uint _rep0, _rep1, _rep2, _rep3;
    private ushort[] _isMatch = [], _isRep = [], _isRepG0 = [], _isRepG1 = [], _isRepG2 = [], _isRep0Long = [],
        _posSlot = [], _specPos = [], _align = [], _lenCoder = [], _repLenCoder = [], _literal = [];

    private byte[] _input = [];
    private int _at, _end;
    private uint _range, _code;

    public byte[] Decode(ReadOnlySpan<byte> input, int outputSize)
    {
        _input = input.ToArray();
        _at = 0;
        _end = _input.Length;
        if (!_started)
        {
            SkipHeaders();
            _started = true;
        }
        if (outputSize > RomPatcher.MaxSize - _length) throw Bad();
        var from = _length;
        var target = _length + outputSize;
        if (target > _out.Length) Array.Resize(ref _out, (int)Math.Max(target, Math.Min(_out.Length * 2L, RomPatcher.MaxSize)));
        while (_length < target) Chunk(target);
        return _out.AsSpan(from, outputSize).ToArray();
    }

    private static RomPatchException Bad() => new(Corrupt);

    private byte Next() => _at < _end ? _input[_at++] : throw Bad();

    private void SkipHeaders()
    {
        ReadOnlySpan<byte> magic = [0xFD, (byte)'7', (byte)'z', (byte)'X', (byte)'Z', 0];
        if (_input.Length < 24 || !_input.AsSpan(0, 6).SequenceEqual(magic)) throw Bad();
        var headerSize = (_input[12] + 1) * 4;
        var flags = _input[13];
        var p = 14;
        if (flags != 0 && (flags & 0x3F) != 0) throw new RomPatchException("Ce patch xdelta utilise un filtre XZ non géré.");
        if ((flags & 0x40) != 0) while ((_input[p++] & 0x80) != 0) { }
        if ((flags & 0x80) != 0) while ((_input[p++] & 0x80) != 0) { }
        if (_input[p] != 0x21) throw new RomPatchException("Ce patch xdelta utilise un filtre XZ non géré.");
        _at = 12 + headerSize;
        if (_at > _end) throw Bad();
    }

    private void Chunk(int target)
    {
        int control = Next();
        if (control == 0) throw Bad();
        if (control == 1 || control >= 0xE0)
        {
            _dictStart = _length;
            _needDictReset = false;
            _needProperties = true;
        }
        else if (_needDictReset) throw Bad();

        if (control < 0x80)
        {
            if (control > 2) throw Bad();
            var size = (Next() << 8 | Next()) + 1;
            if (size > target - _length || size > _end - _at) throw Bad();
            _input.AsSpan(_at, size).CopyTo(_out.AsSpan(_length));
            _at += size;
            _length += size;
            return;
        }

        var unpacked = ((control & 0x1F) << 16 | Next() << 8 | Next()) + 1;
        var packed = (Next() << 8 | Next()) + 1;
        var mode = (control >> 5) & 3;
        if (mode >= 2)
        {
            int properties = Next();
            if (properties >= 9 * 5 * 5) throw Bad();
            _lc = properties % 9;
            _lp = properties / 9 % 5;
            _pb = properties / 45;
            if (_lc + _lp > 4) throw Bad();
            _needProperties = false;
        }
        else if (_needProperties) throw Bad();
        if (mode >= 1) ResetState();
        if (unpacked > target - _length || packed > _end - _at || packed < 5) throw Bad();

        var chunkEnd = _at + packed;
        var total = _end;
        _end = chunkEnd;
        if (Next() != 0) throw Bad();
        _range = 0xFFFFFFFF;
        _code = 0;
        for (var i = 0; i < 4; i++) _code = _code << 8 | Next();
        Lzma(_length + unpacked);
        Normalize();
        if (_at != chunkEnd) throw Bad();
        _end = total;
    }

    private void ResetState()
    {
        _state = 0;
        _rep0 = _rep1 = _rep2 = _rep3 = 0;
        static ushort[] P(int n)
        {
            var a = new ushort[n];
            Array.Fill(a, (ushort)1024);
            return a;
        }
        _isMatch = P(12 << 4);
        _isRep = P(12);
        _isRepG0 = P(12);
        _isRepG1 = P(12);
        _isRepG2 = P(12);
        _isRep0Long = P(12 << 4);
        _posSlot = P(4 * 64);
        _specPos = P(115);
        _align = P(16);
        _lenCoder = P(2 + 16 * 8 * 2 + 256);
        _repLenCoder = P(2 + 16 * 8 * 2 + 256);
        _literal = P(0x300 << (_lc + _lp));
    }

    private void Normalize()
    {
        if (_range >= 1u << 24) return;
        _range <<= 8;
        _code = _code << 8 | Next();
    }

    private int Bit(ref ushort probability)
    {
        Normalize();
        var bound = (_range >> 11) * probability;
        if (_code < bound)
        {
            _range = bound;
            probability += (ushort)((2048 - probability) >> 5);
            return 0;
        }
        _range -= bound;
        _code -= bound;
        probability -= (ushort)(probability >> 5);
        return 1;
    }

    private int Tree(ushort[] p, int offset, int bits)
    {
        var m = 1;
        for (var i = 0; i < bits; i++) m = (m << 1) + Bit(ref p[offset + m]);
        return m - (1 << bits);
    }

    private int ReverseTree(ushort[] p, int offset, int bits)
    {
        int m = 1, symbol = 0;
        for (var i = 0; i < bits; i++)
        {
            var b = Bit(ref p[offset + m]);
            m = (m << 1) + b;
            symbol |= b << i;
        }
        return symbol;
    }

    // Disposition : [0] choix, [1] choix 2, 16×8 courtes, 16×8 moyennes, 256 longues.
    private int Length(ushort[] p, int posState)
    {
        if (Bit(ref p[0]) == 0) return Tree(p, 2 + posState * 8, 3);
        if (Bit(ref p[1]) == 0) return 8 + Tree(p, 2 + 128 + posState * 8, 3);
        return 16 + Tree(p, 2 + 256, 8);
    }

    private void Lzma(int limit)
    {
        while (_length < limit)
        {
            var position = _length - _dictStart;
            var posState = position & ((1 << _pb) - 1);
            if (Bit(ref _isMatch[(_state << 4) + posState]) == 0)
            {
                var previous = position > 0 ? _out[_length - 1] : 0;
                var table = 0x300 * (((position & ((1 << _lp) - 1)) << _lc) + (previous >> (8 - _lc)));
                var symbol = 1;
                if (_state >= 7)
                {
                    if (_rep0 >= (uint)position) throw Bad();
                    int matched = _out[_length - (int)_rep0 - 1];
                    while (symbol < 0x100)
                    {
                        var matchBit = (matched >> 7) & 1;
                        matched <<= 1;
                        var b = Bit(ref _literal[table + ((1 + matchBit) << 8) + symbol]);
                        symbol = (symbol << 1) | b;
                        if (matchBit != b) break;
                    }
                }
                while (symbol < 0x100) symbol = (symbol << 1) | Bit(ref _literal[table + symbol]);
                _out[_length++] = (byte)symbol;
                _state = _state < 4 ? 0 : _state < 10 ? _state - 3 : _state - 6;
                continue;
            }

            int length;
            if (Bit(ref _isRep[_state]) != 0)
            {
                if (position == 0) throw Bad();
                if (Bit(ref _isRepG0[_state]) == 0)
                {
                    if (Bit(ref _isRep0Long[(_state << 4) + posState]) == 0)
                    {
                        if (_rep0 >= (uint)position) throw Bad();
                        _state = _state < 7 ? 9 : 11;
                        _out[_length] = _out[_length - (int)_rep0 - 1];
                        _length++;
                        continue;
                    }
                }
                else
                {
                    uint distance;
                    if (Bit(ref _isRepG1[_state]) == 0) distance = _rep1;
                    else
                    {
                        if (Bit(ref _isRepG2[_state]) == 0) distance = _rep2;
                        else
                        {
                            distance = _rep3;
                            _rep3 = _rep2;
                        }
                        _rep2 = _rep1;
                    }
                    _rep1 = _rep0;
                    _rep0 = distance;
                }
                length = Length(_repLenCoder, posState);
                _state = _state < 7 ? 8 : 11;
            }
            else
            {
                (_rep3, _rep2, _rep1) = (_rep2, _rep1, _rep0);
                length = Length(_lenCoder, posState);
                _state = _state < 7 ? 7 : 10;
                var slot = Tree(_posSlot, Math.Min(length, 3) * 64, 6);
                if (slot < 4) _rep0 = (uint)slot;
                else
                {
                    var directBits = (slot >> 1) - 1;
                    _rep0 = (uint)(2 | (slot & 1)) << directBits;
                    if (slot < 14) _rep0 += (uint)ReverseTree(_specPos, (int)_rep0 - slot, directBits);
                    else
                    {
                        uint direct = 0;
                        for (var i = 0; i < directBits - 4; i++)
                        {
                            Normalize();
                            _range >>= 1;
                            var b = _code >= _range ? 1u : 0u;
                            if (b != 0) _code -= _range;
                            direct = direct << 1 | b;
                        }
                        _rep0 += direct << 4;
                        _rep0 += (uint)ReverseTree(_align, 0, 4);
                    }
                }
            }

            length += 2;
            if (_rep0 >= (uint)position || length > limit - _length) throw Bad();
            for (var from = _length - (int)_rep0 - 1; length > 0; length--) _out[_length++] = _out[from++];
        }
    }
}
