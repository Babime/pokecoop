using System.Collections.Concurrent;
using PokeCoop.Core.Emulation;
namespace PokeCoop.Core.Net;

/// <summary>Relie les ports link de plusieurs consoles à travers le salon. Les échanges et combats passent par les écrans du jeu lui-même.</summary>
public sealed class LinkCable : IDisposable
{
    public sealed record Message(string Action, int Leader = -1, int[]? Group = null, int Serial = 0);
    readonly RoomClient _room; readonly EmulatorHost _host;
    readonly ConcurrentQueue<(byte Serial, int From, byte[] Data)> _in = new();
    int[] _group = []; byte _serial; long _sent, _received;

    public IReadOnlyList<int> Group => _group;
    public bool Active => _group.Length > 1;
    public bool Supported => _host.HasLink;
    /// <summary>Un échange ou un combat est en cours : la vitesse doit rester normale.</summary>
    public bool Busy => _busy > 0;
    public long PacketsSent => _sent; public long PacketsReceived => _received;
    public event Action? Changed;
    /// <summary>(expéditeur) demande à brancher le câble avec nous.</summary>
    public event Action<int>? Invited;
    public event Action<string>? Notice;

    public LinkCable(RoomClient room, EmulatorHost host)
    {
        _room = room; _host = host;
        room.Received += OnReceived; room.Left += OnLeft; host.FrameDone += OnFrame;
    }

    public int MaxPlayers => _host.Options.Core.Id switch { "gpsp" => 4, "melondsds" => 8, _ => 2 };

    public void Invite(int member) => _room.SendJson(Channel.Request, new Message("invite"), member);
    public void Accept(int from) => _room.SendJson(Channel.Request, new Message("accept"), from);
    public void Decline(int from) => _room.SendJson(Channel.Request, new Message("decline"), from);
    /// <summary>Branche un groupe précis ; le premier est le chef du câble.</summary>
    public void Connect(int[] group)
    {
        if (group.Length < 2) return;
        // Quelqu'un arrive ou s'en va alors que le câble sert déjà : ceux qui restent gardent leur place, sans couper un échange en cours.
        var cur = _group; bool keep = cur.Length > 1 && cur[0] == _room.Me && cur[..Math.Min(cur.Length, cur.Count(group.Contains))] is { Length: > 1 } first && first.All(group.Contains);
        if (keep) group = [.. cur.Where(group.Contains), .. group.Except(cur)];
        var m = new Message("start", _room.Me, group, keep ? _serial : NewSerial());
        if (cur.Length > 1 && cur[0] == _room.Me) foreach (var id in cur.Except(group)) _room.SendJson(Channel.Request, new Message("stop"), id); // retiré du groupe : son câble ne mène plus nulle part
        foreach (var id in group) if (id != _room.Me) _room.SendJson(Channel.Request, m, id);
        Start(group, (byte)m.Serial);
    }
    byte NewSerial() { byte s; do s = (byte)Random.Shared.Next(1, 255); while (s == _serial); return s; }
    public void Disconnect() { foreach (var id in _group) if (id != _room.Me) _room.SendJson(Channel.Request, new Message("stop"), id); Stop(); }

    void OnReceived(int from, Channel ch, byte[] d)
    {
        if (ch == Channel.Link && d.Length > 1) { if (Supported && _in.Count < 5000) { _in.Enqueue((d[0], from, d[1..])); _received++; } return; } // rangé même si le branchement n'est pas encore fait
        if (ch != Channel.Request || Wire.Unpack<Message>(d) is not { } m) return;
        switch (m.Action)
        {
            case "invite": Invited?.Invoke(from); break;
            case "decline": Notice?.Invoke($"{Name(from)} n'est pas disponible pour le câble."); break;
            case "accept":
                var g = Active && _group[0] == _room.Me ? _group.Append(from).Distinct().ToArray() : [_room.Me, from];
                if (g.Length > MaxPlayers) g = [_room.Me, from]; Connect(g); break;
            case "start" when m.Group is { Length: > 1 and <= Wire.MaxPlayers } gr && gr[0] == from && gr.Contains(_room.Me) && gr.Distinct().Count() == gr.Length: Start(gr, (byte)m.Serial); break;
            case "stop" when Active && _group.Contains(from): Notice?.Invoke($"{Name(from)} a débranché le câble."); Stop(); break;
        }
    }
    string Name(int id) => _room.Members.FirstOrDefault(m => m.Id == id)?.Name ?? "Un joueur";
    void OnLeft(Member m)
    {
        var cur = _group; int i = Array.IndexOf(cur, m.Id); if (i < 0) return;
        if (i > 0 && i == cur.Length - 1 && cur.Length > 2) // le dernier de la file s'en va : les autres gardent leur place et leur partie
        {
            _host.Post(core => { if (_group.Length != cur.Length || _group[^1] != m.Id) return; _group = [.. _group.SkipLast(1)]; if (_group[0] == _room.Me) core.NetPeerDisconnected((ushort)i); Changed?.Invoke(); });
            Notice?.Invoke($"{m.Name} a quitté le câble."); return;
        }
        Notice?.Invoke($"{m.Name} est parti : câble débranché."); Stop();
    }

    void Start(int[] group, byte serial)
    {
        if (!Supported) { Notice?.Invoke("Ce moteur n'a pas de câble link."); return; }
        _host.Post(core =>
        {
            if (Active && serial == _serial) // même branchement, seule la fin de la file change
            {
                var old = _group; int same = 0; while (same < Math.Min(old.Length, group.Length) && old[same] == group[same]) same++;
                if (same > 1)
                {
                    _group = group;
                    if (group[0] == _room.Me) { for (int i = old.Length - 1; i >= same; i--) core.NetPeerDisconnected((ushort)i); for (int i = same; i < group.Length; i++) core.NetPeerConnected((ushort)i); }
                    if (same != old.Length || same != group.Length) Changed?.Invoke(); return;
                }
            }
            core.NetStop(); _busy = 0;
            _group = group; _serial = serial; ushort me = (ushort)Array.IndexOf(group, _room.Me);
            core.NetStart(me, (target, data, _) =>
            {
                if (IsGameData(data)) _busy = BusyFrames;
                var d = new byte[data.Length + 1]; d[0] = _serial; data.CopyTo(d, 1); _sent++;
                if (target == Wire.Everyone) { foreach (var id in _group) if (id != _room.Me) _room.Send(Channel.Link, d, id); }
                else if (target < _group.Length) _room.Send(Channel.Link, d, _group[target]);
            }, () => Pump(core));
            if (me == 0) for (ushort i = 1; i < group.Length; i++) core.NetPeerConnected(i);
            Changed?.Invoke();
        });
    }
    void Stop() => _host.Post(core => { core.NetStop(); _group = []; while (_in.TryDequeue(out _)) { } Changed?.Invoke(); });

    // ---- Rythme : les deux jeux doivent avancer à la même vitesse tant qu'ils se parlent ----------------------------

    const int BusyFrames = 120; int _busy; bool _told;
    /// <summary>Vraies données du jeu, par opposition aux paquets d'entretien que gpSP envoie en permanence.</summary>
    static bool IsGameData(ReadOnlySpan<byte> d) => d.Length >= 12 && (d[0], d[1], d[2], d[3]) switch
    {
        ((byte)'M', (byte)'P', (byte)'K', (byte)'1') => (d[4] & 0x80) != 0,         // câble Pokémon : trame de 8 mots
        ((byte)'R', (byte)'F', (byte)'U', (byte)'1') => d[7] is 5 or 6,             // adaptateur sans fil : données de l'hôte ou du client
        _ => false,
    };
    void KeepPace()
    {
        if (_busy <= 0) { _told = false; return; }
        _busy--; if (_host.Speed == 1) return;
        _host.Speed = 1; if (!_told) { _told = true; Notice?.Invoke("Vitesse normale pendant la liaison : les deux jeux doivent rester synchronisés."); }
    }

    void Pump(LibretroCore core) { while (_in.TryDequeue(out var p)) { int i = Array.IndexOf(_group, p.From); if (p.Serial != _serial || i < 0) continue; if (IsGameData(p.Data)) _busy = BusyFrames; core.NetReceive((ushort)i, p.Data); } }
    void OnFrame(LibretroCore core, int[] _) { if (Active) { Pump(core); KeepPace(); } }

    public void Dispose()
    {
        _room.Received -= OnReceived; _room.Left -= OnLeft; _host.FrameDone -= OnFrame; if (Active) Disconnect();
    }
}
