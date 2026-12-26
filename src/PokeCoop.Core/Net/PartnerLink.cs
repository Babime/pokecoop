using System.Buffers.Binary;
using System.Collections.Concurrent;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Core.Net;

public enum PartnerReach : byte { Screen, Zone, Anywhere }
/// <summary>Réglages du duo, les mêmes chez les deux.</summary>
public sealed record PartnerRules(PartnerReach Reach = PartnerReach.Screen, bool Trainers = true, bool Leaders = true, bool Ask = false);
public enum PartnerQuestion : byte { None, Partner, Battle }

/// <summary>
/// Le duo : deux joueurs du salon qui se battent ensemble contre les dresseurs. Transporte les messages du jeu de l'un à l'autre,
/// vérifie tout ce qui arrive, et rend la main au jeu dès que la liaison n'est plus sûre.
/// </summary>
public sealed class PartnerLink : IDisposable
{
    public const int QuestionMs = 30_000, FightMs = 20_000, SilenceMs = 6000; const int Queue = 512;
    sealed record Message(string Do, PartnerRules? Rules = null, int Rev = 0);
    readonly RoomClient _room; readonly IDuoGame _game; readonly Func<int, string?> _gameOf; readonly Func<long> _now; readonly object _gate = new();
    int _partner = -1, _to = -1, _from = -1, _rev; long _toUntil, _fromUntil, _heard, _beat; PartnerRules _rules = new();
    readonly ConcurrentQueue<byte[]> _in = new(); byte[]? _held; long _heldUntil; bool? _heldAnswer; bool _broken, _cut, _began; uint _sent, _expect; DuoPhase _phase;

    /// <summary>Question, partenaire ou réglages : l'affichage est à refaire.</summary>
    public event Action? Changed;
    /// <summary>Premier combat à deux de la séance, avant qu'il commence. Fil d'émulation.</summary>
    public event Action? FirstFight;

    public string GameId => _game.Id;
    public int Partner { get { lock (_gate) return _partner; } }
    public int Invited { get { lock (_gate) return _to; } }
    public PartnerRules Rules { get { lock (_gate) return _rules; } }
    public DuoPhase Phase => _phase;
    /// <summary>Un combat à deux se prépare, se joue ou se termine : vitesse normale, pas d'états rapides.</summary>
    public bool Busy => _phase != DuoPhase.Free;
    public (PartnerQuestion Kind, int From) Question { get { lock (_gate) return _held != null && _heldAnswer == null ? (PartnerQuestion.Battle, _partner) : _from >= 0 ? (PartnerQuestion.Partner, _from) : (PartnerQuestion.None, -1); } }

    public PartnerLink(RoomClient room, IDuoGame game, Func<int, string?> gameOf) : this(room, game, gameOf, () => Environment.TickCount64) { }
    /// <param name="gameOf">Le jeu à deux annoncé par un joueur du salon, ou null.</param>
    internal PartnerLink(RoomClient room, IDuoGame game, Func<int, string?> gameOf, Func<long> now)
    { _room = room; _game = game; _gameOf = gameOf; _now = now; room.Received += OnReceived; room.Left += OnLeft; room.ConnectionChanged += OnConnection; }

    public bool Suits(int id) => id != _room.Me && _gameOf(id) == _game.Id;

    // ---- Demandes de ce joueur ----------------------------------------------------------------
    public void Invite(int id)
    {
        lock (_gate)
        {
            if (_partner >= 0 || !Suits(id)) return;
            if (_from == id) { Link(id); Tell(id, "yes"); }
            else { if (_to >= 0 && _to != id) Tell(_to, "end"); _to = id; _toUntil = _now() + QuestionMs; Tell(id, "ask"); }
        }
        Changed?.Invoke();
    }
    public void Answer(bool yes)
    {
        lock (_gate)
        {
            if (_held != null) { if (_heldAnswer != null) return; _heldAnswer = yes; }
            else if (_from >= 0) { int id = _from; _from = -1; if (yes && _partner < 0) Link(id); Tell(id, yes ? "yes" : "no"); }
            else return;
        }
        Changed?.Invoke();
    }
    /// <summary>Met fin au duo, ou retire sa demande.</summary>
    public void Split()
    {
        lock (_gate) { if (_partner >= 0) { Tell(_partner, "end"); Unlink(); } else if (_to >= 0) { Tell(_to, "end"); _to = -1; } else return; }
        Changed?.Invoke();
    }
    public void SetRules(PartnerRules r) { lock (_gate) { if (r == _rules) return; _rules = r; _rev++; if (_partner >= 0) Beat(); } Changed?.Invoke(); }

    void Link(int id) { _partner = id; _to = _from = -1; _rev = 0; _heard = _now(); _beat = 0; }
    void Unlink() { _partner = -1; _rev = 0; _held = null; _in.Clear(); if (_phase != DuoPhase.Free) _broken = true; }
    void Tell(int id, string what) => _room.SendJson(Channel.Partner, new Message(what), id);
    void Beat() { _beat = _now(); _room.SendJson(Channel.Partner, new Message("beat", _rules, _rev), _partner); }

    // ---- Réseau -------------------------------------------------------------------------------
    void OnReceived(int from, Channel ch, byte[] d)
    {
        if (ch == Channel.Duo) { lock (_gate) { if (from != _partner || d.Length is < 12 or > 4096 || _in.Count >= Queue) return; _heard = _now(); _in.Enqueue(d); } return; }
        if (ch != Channel.Partner || from == _room.Me || Wire.Unpack<Message>(d) is not { } m) return;
        bool changed = true;
        lock (_gate) switch (m.Do)
        {
            case "ask":
                if (from == _partner) { Tell(from, "yes"); break; }                       // son programme a redémarré : le duo tient toujours
                if (_partner >= 0 || _from >= 0 && _from != from || !Suits(from)) { Tell(from, "no"); break; }
                if (_to == from) { Link(from); Tell(from, "yes"); } else { _from = from; _fromUntil = _now() + QuestionMs; }
                break;
            case "yes": if (_to == from) Link(from); else if (_partner != from) Tell(from, "end"); break;
            case "no": if (_to == from) _to = -1; break;
            case "end": if (_partner == from) Unlink(); if (_from == from) _from = -1; break;
            case "beat":
                if (_partner != from) { Tell(from, "end"); return; }
                _heard = _now(); changed = false;
                if (m.Rules is { } r && Enum.IsDefined(r.Reach) && m.Rev is >= 0 and < 1_000_000 && (m.Rev > _rev || m.Rev == _rev && from < _room.Me)) { _rev = m.Rev; if (r != _rules) { _rules = r; changed = true; } }
                break;
            case "cut": if (_partner == from) _cut = true; return;
            default: return;
        }
        if (changed) Changed?.Invoke();
    }
    void OnLeft(Member m)
    {
        lock (_gate) { if (_partner == m.Id) Unlink(); else if (_to == m.Id) _to = -1; else if (_from == m.Id) _from = -1; else return; }
        Changed?.Invoke();
    }
    // Des messages ont pu se perdre : un combat commencé ne reprend pas, le duo oui.
    void OnConnection(bool up) { lock (_gate) { if (!up) _cut = true; else if (_partner >= 0) { _heard = _now(); Beat(); } } }

    // ---- À chaque image, sur le fil d'émulation --------------------------------------------
    /// <param name="near">L'ami est à portée selon les réglages.</param>
    public void OnFrame(IGameMemory m, Func<int, PartnerReach, bool> near)
    {
        var now = _now(); bool here = _game.Present(m), changed = false, first = false; var phase = here ? _game.Phase(m) : DuoPhase.Free;
        lock (_gate)
        {
            if (phase != _phase)
            {
                if (_phase == DuoPhase.Free) { first = !_began; _began = true; } else if (phase == DuoPhase.Free) { _broken = _cut = false; }
                _phase = phase;
            }
            if (_to >= 0 && now > _toUntil) { Tell(_to, "end"); _to = -1; changed = true; }
            if (_from >= 0 && now > _fromUntil) { Tell(_from, "no"); _from = -1; changed = true; }
            bool fresh = _partner >= 0 && now - _heard < SilenceMs && _room.Connected;
            if (_partner >= 0 && _room.Connected && now - _beat > (Busy ? 500 : 1500)) Beat();
            if (Busy && (_cut || !fresh)) { if (!_broken) Break(!_cut); } else if (!Busy) _cut = false;
            if (here) changed |= Pump(m, now); else Decline(m);
            bool alive = fresh && !_broken;
            if (here) _game.Allow(m, _rules.Trainers, _rules.Leaders, alive && near(_partner, _rules.Reach), (byte)(alive ? 60 : 0), (ushort)(_rules.Ask ? FightMs * 60 / 1000 + 120 : 180));
            if (here) foreach (var b in _game.Take(m))
            {
                if (!alive) continue; if (_game.Check(m, b) == DuoCheck.Ask) { _sent = 0; _expect = 0; } Post(b);
            }
        }
        if (first) FirstFight?.Invoke(); if (changed) Changed?.Invoke();
    }
    /// <summary>Le programme n'est pas encore là : personne ne doit attendre.</summary>
    void Decline(IGameMemory m) { while (_in.TryDequeue(out var d)) if (_game.Check(m, d[4..]) == DuoCheck.Ask) Post(_game.Refusal(d[4..])); _held = null; }
    /// <summary>Pose le programme du jeu dès qu'il y a un partenaire. Vrai : le moteur doit relire son état.</summary>
    public bool Place(IGameMemory m) => Partner >= 0 && _game.Place(m);
    void Post(byte[] b) { var d = new byte[4 + b.Length]; BinaryPrimitives.WriteUInt32LittleEndian(d, _sent++); b.CopyTo(d, 4); _room.Send(Channel.Duo, d, _partner); }
    /// <summary>La liaison n'est plus sûre : chaque jeu finit seul son combat.</summary>
    void Break(bool tell) { _in.Clear(); _held = null; if (!Busy || _broken) return; _broken = true; if (tell && _partner >= 0) Tell(_partner, "cut"); }

    /// <summary>Remet au jeu ce qui est arrivé, dans l'ordre et après contrôle.</summary>
    bool Pump(IGameMemory m, long now)
    {
        bool changed = false;
        while (_in.TryPeek(out var d))
        {
            uint n = BinaryPrimitives.ReadUInt32LittleEndian(d); var b = d[4..]; var what = _game.Check(m, b);
            if (what == DuoCheck.Ask)
            {
                _in.TryDequeue(out _); if (n != 0) continue; _expect = 1; if (!Busy) _sent = 0;                  // deux demandes au même instant : la mienne compte déjà
                if (_partner < 0) continue; if (Busy || !_game.Ready(m) || _broken) { Post(_game.Refusal(b)); continue; }
                _held = b; _heldUntil = now + FightMs; _heldAnswer = _rules.Ask ? null : true; changed = _rules.Ask; continue;
            }
            if (what == DuoCheck.Bad || _broken || n != _expect) { if (what == DuoCheck.Bad || n != _expect && Busy) { Break(true); break; } _in.TryDequeue(out _); continue; }
            if (what == DuoCheck.Good && !_game.Give(m, b)) break;                          // plus de place : à la prochaine image
            if (what == DuoCheck.Cancel) { if (_held != null) { _held = null; changed = true; } else if (!_game.Give(m, b)) break; }
            _in.TryDequeue(out _); _expect++;
        }
        if (_held is not { } ask) return changed;
        if (_heldAnswer == true) { if (_game.Give(m, ask)) { _held = null; changed = true; } }
        else if (_heldAnswer == false || now > _heldUntil) { Post(_game.Refusal(ask)); _held = null; changed = true; }
        return changed;
    }

    public void Dispose()
    {
        lock (_gate) { if (_partner >= 0) Tell(_partner, "end"); else if (_to >= 0) Tell(_to, "end"); _partner = _to = _from = -1; }
        _room.Received -= OnReceived; _room.Left -= OnLeft; _room.ConnectionChanged -= OnConnection;
    }
}
