using System.IO.Compression;
using PokeCoop.Core.Emulation;
namespace PokeCoop.Core.Net;

/// <summary>
/// Partie partagée : tout le monde fait tourner exactement le même jeu, image par image, avec les touches de tous.
/// Seules les touches circulent (quelques octets), l'image reste nette. L'hôte envoie l'état de départ et resynchronise si besoin.
/// Fonctionne avec n'importe quelle ROM, à condition que chacun ait la même.
/// </summary>
public sealed class SharedGame : IFrameDriver, IDisposable
{
    sealed record StateHeader(int Epoch, int Delay, int[] Players, string CoreVersion, string RomSha1, double Clock);
    sealed record Check(int Epoch, int Frame, uint Crc, int Rtt);
    readonly Dictionary<int, int> _rtt = [];
    /// <summary>Délai des touches, en images : le trajet le plus long entre deux joueurs, plus une petite marge.</summary>
    int IdealDelay() => Math.Clamp((int)Math.Ceiling((_room.LatencyMs + (_rtt.Count > 0 ? _rtt.Values.Max() : 40)) / 2.0 / 16.7) + 2, 2, 20);
    void AdaptDelay() { if (_current != null && _frame > 600 && Math.Abs(IdealDelay() - _current.Delay) >= 3) _resync = true; }
    public int Delay => _current?.Delay ?? 0;
    const int CheckEvery = 300;
    readonly RoomClient _room; readonly EmulatorHost _host; readonly string _romSha1;
    readonly object _gate = new();
    readonly Dictionary<int, SortedDictionary<int, (InputState In, sbyte Hand, byte Speed)>> _in = [];
    readonly Dictionary<int, uint> _hashes = []; readonly Dictionary<(int, int), uint> _early = [];
    StateHeader? _current; (StateHeader H, byte[] State, byte[] Sram)? _pending;
    const int InputSize = 15, MaxGroup = 64;
    readonly byte[] _group = new byte[InputSize * MaxGroup]; int _grouped; long _nextSend;
    /// <summary>Avance des touches envoyées. Quand le relais demande de les grouper, elle couvre aussi l'attente, et grandit avec la vitesse pour ne pas freiner l'accéléré.</summary>
    int Ahead(int delay) => _room.PaceMs == 0 ? delay : Math.Clamp((int)Math.Ceiling((delay + _room.PaceMs / 16.7) * Math.Max(1, _speed)), delay, 120);
    void SendGroup()
    {
        var now = Environment.TickCount64; if (_grouped == 0 || now < _nextSend && _grouped < MaxGroup) return;
        _nextSend = Math.Max(_nextSend + _room.PaceMs, now + _room.PaceMs / 2);   // en moyenne, jamais plus d'un envoi par intervalle
        _room.Send(Channel.SharedInput, _group.AsSpan(0, _grouped * InputSize)); _grouped = 0;
    }
    int _frame, _sent, _epoch; bool _resync = true; long _waitingSince, _lastStart; volatile string? _status = "En attente de l'hôte…"; double _speed = 1;

    /// <summary>-1 = tout le monde joue ensemble ; sinon, seul ce joueur a la manette. Choisi par l'hôte.</summary>
    public int Hand { get; private set; } = -1;
    public int RequestedHand { get; set; } = -1;
    public double RequestedSpeed { get; set; } = 1;
    public string? Status => _status;
    public int Resyncs { get; private set; }
    public double? ForcedSpeed => _speed;
    public bool AllowsStateLoad => false;
    public bool Running => _current != null;
    public event Action? Changed;

    public SharedGame(RoomClient room, EmulatorHost host, string romSha1)
    {
        _room = room; _host = host; _romSha1 = romSha1;
        room.Received += OnReceived; room.Joined += OnMembers; room.Left += OnMembers; room.ConnectionChanged += OnConn;
        host.Driver = this;
    }
    void OnMembers(Member _) { lock (_gate) _resync = true; }
    void OnConn(bool up) { lock (_gate) _resync = true; }
    /// <summary>Hôte : recharge un point de sauvegarde pour tout le monde.</summary>
    public void Restart() { lock (_gate) _resync = true; }

    void OnReceived(int from, Channel ch, byte[] d)
    {
        // Une ou plusieurs images par message ; un ancien programme en envoie toujours une seule.
        if (ch == Channel.SharedInput && d.Length > InputSize) { if (d.Length % InputSize == 0 && d.Length <= InputSize * MaxGroup) for (int i = 0; i < d.Length; i += InputSize) OnReceived(from, ch, d[i..(i + InputSize)]); }
        else if (ch == Channel.SharedInput && d.Length >= 13)
        {
            int epoch = BitConverter.ToInt32(d), frame = BitConverter.ToInt32(d, 4);
            lock (_gate)
            {
                int cur = _current?.Epoch ?? -1; if (epoch < cur || frame is < 0 or > 100_000_000) return;
                sbyte hand = d.Length > 13 ? (sbyte)d[13] : (sbyte)-1; byte speed = d.Length > 14 ? Math.Clamp(d[14], (byte)1, (byte)80) : (byte)10; var inp = InputState.Read(d.AsSpan(8));
                if (epoch == cur) { if (frame >= _frame && frame < _frame + 7200) Put(from, frame, inp, hand, speed); }
                else if (_future.Count < 4000) _future.Add((epoch, from, frame, inp, hand, speed));
            }
        }
        else if (ch == Channel.SharedState && from == _room.Host && d.Length > 8)
        {
            try
            {
                int hl = BitConverter.ToInt32(d); if (hl is <= 0 or > 65536 || hl > d.Length - 4) return;
                var h = Wire.Unpack<StateHeader>(d.AsSpan(4, hl)); if (h == null || h.Players.Length is 0 or > Wire.MaxPlayers) return;
                using var z = new BrotliStream(new MemoryStream(d, 4 + hl, d.Length - 4 - hl), CompressionMode.Decompress); using var r = new BinaryReader(z);
                int n = r.ReadInt32(); if (n is < 0 or > 64 << 20) return; var st = r.ReadBytes(n); int m = r.ReadInt32(); if (m is < 0 or > 16 << 20) return; var sr = r.ReadBytes(m);
                if (h.RomSha1 != _romSha1) { _status = "Ta ROM n'est pas la même que celle de l'hôte."; Changed?.Invoke(); return; }
                if (h.CoreVersion != _host.CoreVersion) { _status = $"Moteur différent de l'hôte ({h.CoreVersion}). Mettez PokeCoop à jour tous les deux."; Changed?.Invoke(); return; }
                lock (_gate) _pending = (h, st, sr);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException) { }
        }
        else if (ch == Channel.SharedState && d.Length <= 8 && d.Length >= 1 && _room.IsHost) lock (_gate) _resync = true;
        else if (ch == Channel.SharedCheck && _room.IsHost && Wire.Unpack<Check>(d) is { } c)
            lock (_gate)
            {
                _rtt[from] = Math.Clamp(c.Rtt, 0, 1000); AdaptDelay();
                if (_current == null || c.Epoch != _current.Epoch) return;
                if (_hashes.TryGetValue(c.Frame, out var mine)) { if (mine != c.Crc) { _resync = true; Resyncs++; } }
                else _early[(from, c.Frame)] = c.Crc;
            }
    }
    readonly List<(int Epoch, int From, int Frame, InputState In, sbyte Hand, byte Speed)> _future = [];

    void Put(int who, int frame, InputState s, sbyte hand, byte speed) { if (_in.TryGetValue(who, out var q)) q[frame] = (s, hand, speed); }

    public bool TryGetInput(LibretroCore core, InputState local, out InputState merged)
    {
        merged = default;
        lock (_gate)
        {
            if (_room.IsHost && _resync && _room.Connected && Environment.TickCount64 - _lastStart > 400) StartEpoch(core);
            if (_pending is { } p) { _pending = null; Apply(core, p.H, p.State, p.Sram); }
            if (_current is not { } cur) return false;
            // Envoyer mes touches pour l'image (courante + délai), une seule fois par image.
            for (int last = _frame + Ahead(cur.Delay); _sent <= last;)
            {
                var d = _group.AsSpan(_grouped * InputSize, InputSize);
                byte sp = (byte)Math.Clamp(RequestedSpeed * 10, 1, 80); sbyte hand = (sbyte)RequestedHand;
                Put(_room.Me, _sent, local, hand, sp);
                BitConverter.TryWriteBytes(d, cur.Epoch); BitConverter.TryWriteBytes(d[4..], _sent); local.Write(d[8..]); d[13] = (byte)hand; d[14] = sp;
                _sent++; _grouped++;
                if (_room.PaceMs == 0 || _grouped == MaxGroup) SendGroup();
            }
            SendGroup();
            foreach (var id in cur.Players)
                if (!_in[id].ContainsKey(_frame))
                {
                    var now = Environment.TickCount64; if (_waitingSince == 0) _waitingSince = now;
                    if (now - _waitingSince > 700) SetStatus($"En attente de {_room.Members.FirstOrDefault(m => m.Id == id)?.Name ?? "un joueur"}…");
                    return false;
                }
            _waitingSince = 0; if (_status != null) SetStatus(null);
            var hostIn = _in[_leader][_frame]; if (Hand != hostIn.Hand) { Hand = hostIn.Hand; Changed?.Invoke(); }
            _speed = hostIn.Speed / 10.0;
            foreach (var id in cur.Players)
            {
                var v = _in[id][_frame].In; _in[id].Remove(_frame);
                if (Hand < 0 || Hand == id || !cur.Players.Contains(Hand)) merged = merged.Merge(v);
            }
            return true;
        }
    }
    int _leader;
    void SetStatus(string? s) { _status = s; Changed?.Invoke(); }

    void StartEpoch(LibretroCore core)
    {
        if (core.FrameCount == 0) core.Run(default);
        var st = core.SaveState(); if (st == null) { SetStatus("Ce moteur ne permet pas la partie partagée."); return; }
        _resync = false; _lastStart = Environment.TickCount64;
        var delay = IdealDelay();
        var h = new StateHeader(Math.Max(_epoch, _current?.Epoch ?? 0) + 1, delay, _room.Members.Select(m => m.Id).ToArray(), _host.CoreVersion, _romSha1, Math.Floor(core.Clock));
        var sram = core.GetSaveRam() ?? [];
        var head = Wire.Pack(h); using var ms = new MemoryStream(); ms.Write(BitConverter.GetBytes(head.Length)); ms.Write(head);
        using (var z = new BrotliStream(ms, CompressionLevel.Fastest, true)) using (var w = new BinaryWriter(z)) { w.Write(st.Length); w.Write(st); w.Write(sram.Length); w.Write(sram); }
        if (ms.Length > Wire.MaxMessage) { SetStatus("L'état de ce jeu est trop gros pour être partagé."); return; }
        _room.Send(Channel.SharedState, ms.ToArray());
        Apply(core, h, st, sram); // l'hôte recharge aussi : tous partent du même point
    }

    void Apply(LibretroCore core, StateHeader h, byte[] st, byte[] sram)
    {
        if (core.FrameCount == 0) core.Run(default);
        if (sram.Length > 0) core.SetSaveRam(sram);
        core.Clock = h.Clock;
        if (!core.LoadState(st)) { SetStatus("L'état reçu n'a pas pu être chargé."); return; }
        _epoch = h.Epoch; _current = h; _frame = 0; _sent = h.Delay; _grouped = 0; _leader = _room.Host; if (!h.Players.Contains(_leader)) _leader = h.Players[0];
        _in.Clear(); _hashes.Clear(); _early.Clear(); _waitingSince = 0;
        foreach (var id in h.Players) { _in[id] = []; for (int f = 0; f < h.Delay; f++) _in[id][f] = (default, (sbyte)Hand, (byte)Math.Clamp(_speed * 10, 1, 80)); }
        foreach (var f in _future) if (f.Epoch == h.Epoch) Put(f.From, f.Frame, f.In, f.Hand, f.Speed);
        _future.RemoveAll(f => f.Epoch <= h.Epoch);
        if (!h.Players.Contains(_room.Me)) { _current = null; SetStatus("Connexion à la partie…"); return; }
        SetStatus(null);
    }

    public void AfterFrame(LibretroCore core)
    {
        lock (_gate)
        {
            if (_current == null) return;
            if (++_frame % CheckEvery != 0) return;
            uint crc = 0; foreach (var r in core.Regions) if (core.Bytes(r.Start, r.Length) is { } b) crc = crc * 31 + Crc32.Of(b);
            if (!_room.IsHost) { _room.SendJson(Channel.SharedCheck, new Check(_current.Epoch, _frame, crc, _room.LatencyMs), _room.Host); return; }
            _hashes[_frame] = crc;
            foreach (var (k, v) in _early.Where(e => e.Key.Item2 == _frame).ToList()) { _early.Remove(k); if (v != crc) { _resync = true; Resyncs++; } }
            foreach (var old in _hashes.Keys.Where(k => k < _frame - CheckEvery * 4).ToList()) _hashes.Remove(old);
        }
    }

    public void Dispose()
    {
        _room.Received -= OnReceived; _room.Joined -= OnMembers; _room.Left -= OnMembers; _room.ConnectionChanged -= OnConn;
        if (_host.Driver == this) _host.Driver = null;
    }
}
