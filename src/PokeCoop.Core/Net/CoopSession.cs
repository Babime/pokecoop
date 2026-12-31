using System.Collections.Concurrent;
using System.IO.Compression;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Core.Net;

public sealed record ChatLine(DateTime Time, int From, string Name, string Text, bool System = false);

/// <summary>Ce qu'un joueur montre de sa partie, une dizaine de fois par seconde.</summary>
public sealed record Presence(string Game, string CoreId, bool HasLink, bool InBattle, bool InOverworld, MapPosition? Pos, string Trainer, int Badges, int PlayMinutes,
    uint Avatar, int Look, bool CanWatch, bool CanTrack, bool Ready,
    /// <summary>Combat de dresseur à deux possible avec qui annonce la même chose ; null : jeu ou version qui ne sait pas faire.</summary>
    string? Duo = null,
    /// <summary>Jeu dans lequel ce joueur peut être déplacé, ou donner sa position ; null : pas ici.</summary>
    string? Travel = null,
    /// <summary>En accéléré : vitesse tenue par ce PC et vitesse qu'il pourrait tenir. 0 : vitesse normale, ou pas encore mesurée.</summary>
    double Speed = 0, double Capacity = 0);

public sealed class Peer(Member member)
{
    public Member Member { get; set; } = member;
    public Presence? Presence { get; set; }
    public IReadOnlyList<PartyMon> Party { get; set; } = [];
    public int Emote { get; set; } = -1; public long EmoteUntil { get; set; }
    /// <summary>Position écran calculée à la dernière image, si visible.</summary>
    public (float X, float Y, int W, int H)? Screen { get; set; }
    internal readonly Dictionary<uint, SpriteImage> Avatars = [];
    internal readonly List<(long T, MapPosition P)> Path = [];
}

public sealed record SharingOptions(bool Party = true, bool Watch = true, bool Track = true, int Look = 0);

/// <summary>Tout ce qui se passe entre les joueurs d'un salon pendant qu'on joue.</summary>
public sealed class CoopSession : IDisposable
{
    readonly EmulatorHost _host; readonly IGameTracker? _tracker; readonly ConcurrentDictionary<int, Peer> _peers = new();
    readonly HashSet<uint> _avatarsSent = []; readonly ConcurrentDictionary<int, byte> _viewers = new(); readonly FrameEncoder _encoder = new(); bool _forceKey;
    readonly FrameDecoder _decoder = new(); Presence? _lastPresence; long _lastPresenceAt, _lastPartyAt, _lastStreamAt, _lastObserve, _lastEntriesAt; string _lastParty = "";
    uint _avatarHash; SpriteImage? _avatar; long _frame; volatile bool _resendAll = true;
    int _clearOverlayFrames;

    public RoomClient? Room { get; }
    public LinkCable? Link { get; }
    public SharedGame? Shared { get; }
    public IChallengeEngine? Challenge { get; }
    public TeamControl? Team { get; }
    public PartnerLink? Duo { get; }
    public TravelControl Travel { get; }
    public TrackerSnapshot? Snapshot { get; private set; }
    public SharingOptions Sharing { get; set; } = new();
    public IEnumerable<Peer> Peers => _peers.Values.OrderBy(p => p.Member.Id);
    public int Watching { get; private set; } = -1;
    public FrameDecoder WatchFrame => _decoder;
    public string GameTitle { get; init; } = "";
    public static readonly string[] Emotes = ["✓", "✗", "!", "!!", "?", "☺", "♥", "★", "…", "GG"];
    /// <summary>Personnages de secours quand l'image du jeu n'est pas lisible : [apparence][direction*2 + pas].</summary>
    public static Func<int, SpriteImage[]>? FallbackAvatars { get; set; }

    public event Action<ChatLine>? Chat;
    public event Action<ChallengeNotice>? Notice;
    public event Action? Changed, WatchUpdated, ChallengeChanged;

    public CoopSession(EmulatorHost host, RoomClient? room, IGameTracker? tracker, IChallengeEngine? challenge, string romSha1, IDuoGame? duo = null, ITravelGame? travel = null)
    {
        _host = host; Room = room; _tracker = tracker; Challenge = challenge;
        if (room != null)
        {
            foreach (var m in room.Members) if (m.Id != room.Me) _peers[m.Id] = new Peer(m);
            Team = new TeamControl(room); Team.Notice += n => Notice?.Invoke(n);
            room.Received += OnReceived; room.Joined += OnJoined; room.Left += OnLeft; room.ConnectionChanged += OnConnection; room.Notice += OnRelay;
            if (room.Info.Mode == RoomMode.SharedGame) Shared = new SharedGame(room, host, romSha1);
            else { Link = new LinkCable(room, host); Link.Notice += t => Notice?.Invoke(new(NoticeLevel.Info, t)); }
            if (duo != null && Shared == null) { Duo = new PartnerLink(room, duo, id => _peers.TryGetValue(id, out var p) ? p.Presence?.Duo : null); Duo.FirstFight += host.Backup; }
        }
        // Partie partagée : une seule console pour tous, il n'y a personne à déplacer.
        Travel = new TravelControl(room, Team, Shared == null ? travel : null, id => _peers.TryGetValue(id, out var p) ? p.Presence?.Travel : null, host.Backup); Travel.Notice += n => Notice?.Invoke(n);
        host.FrameDone += OnFrame; room?.Begin();
    }

    void OnRelay(string text) { System(text); Notice?.Invoke(new(NoticeLevel.Warning, text)); }
    void OnConnection(bool up)
    {
        System(up ? "Connexion rétablie." : "Connexion perdue, nouvelle tentative…"); _resendAll |= up;
        if (up) { foreach (var m in Room!.Members) if (m.Id != Room.Me) _peers.TryAdd(m.Id, new Peer(m)); foreach (var k in _peers.Keys) if (Room.Members.All(m => m.Id != k)) _peers.TryRemove(k, out _); }
    }
    void OnJoined(Member m) { _peers[m.Id] = new Peer(m); _resendAll = true; System($"{m.Name} rejoint le salon."); Changed?.Invoke(); }
    void OnLeft(Member m)
    {
        if (!_peers.TryRemove(m.Id, out _)) return; _viewers.TryRemove(m.Id, out _); if (Watching == m.Id) { Watching = -1; WatchUpdated?.Invoke(); }
        System($"{m.Name} a quitté le salon."); Changed?.Invoke();
    }
    void System(string t) => Chat?.Invoke(new(DateTime.Now, -1, "", t, true));

    void OnReceived(int from, Channel ch, byte[] d)
    {
        if (!_peers.TryGetValue(from, out var p)) return;
        switch (ch)
        {
            case Channel.Chat:
                var text = global::System.Text.Encoding.UTF8.GetString(d.AsSpan(0, Math.Min(d.Length, 1200))); text = new string(text.Where(c => !char.IsControl(c)).Take(300).ToArray());
                if (text.Length > 0) Chat?.Invoke(new(DateTime.Now, from, p.Member.Name, text)); break;
            case Channel.Presence:
                if (Wire.Unpack<Presence>(d) is not { } pr) return;
                if (p.Presence == null) _resendAll = true;   // nouvel arrivant prêt : lui renvoyer mon personnage et mon équipe
                bool first = p.Presence == null || p.Presence.HasLink != pr.HasLink || p.Presence.InBattle != pr.InBattle || p.Presence.Pos?.ZoneName != pr.Pos?.ZoneName || p.Presence.Badges != pr.Badges;
                bool newBadges = p.Presence?.Badges != pr.Badges || p.Presence?.Trainer != pr.Trainer;
                if (p.Presence is { Trainer.Length: > 0 } was && was.Trainer == pr.Trainer && pr.Badges == was.Badges + 1) Notice?.Invoke(new(NoticeLevel.Good, $"{p.Member.Name} a gagné {(pr.Badges == 1 ? "son premier badge" : $"son badge n° {pr.Badges}")} !"));
                p.Presence = pr;
                if (newBadges && Challenge is { Running: true } challenge && pr is { Trainer.Length: > 0, Badges: >= 0 and <= 16 })
                    _host.Post(_ => challenge.Meet(p.Member.PlayerId, p.Member.Name, pr.Badges));
                if (pr.Pos != null && float.IsFinite(pr.Pos.X) && float.IsFinite(pr.Pos.Y)) lock (p.Path) { p.Path.Add((Environment.TickCount64, pr.Pos)); if (p.Path.Count > 12) p.Path.RemoveAt(0); }
                if (first) Changed?.Invoke(); break;
            case Channel.Avatar: ReceiveAvatar(p, d); break;
            case Channel.Party: if (Wire.Unpack<PartyMon[]>(d) is { Length: <= 6 } party) { p.Party = party; Changed?.Invoke(); } break;
            case Channel.Emote: if (d.Length > 0 && d[0] < Emotes.Length) { p.Emote = d[0]; p.EmoteUntil = Environment.TickCount64 + 3500; } break;
            case Channel.Challenge:
                if (Challenge == null || Wire.Unpack<EncounterEntry[]>(d) is not { Length: <= 500 } entries) return;
                // Chacun ne parle que pour lui, sauf correction manuelle signée.
                var ok = entries.Where(e => e.PlayerId == p.Member.PlayerId || e.EditedBy != null).ToArray();
                _host.Post(_ => { var n = new List<ChallengeNotice>(); Challenge.Merge(ok, n); n.ForEach(x => Notice?.Invoke(x)); ChallengeChanged?.Invoke(); }); break;
            case Channel.StreamControl when d.Length == 1: if (d[0] == 1 && Sharing.Watch) { _viewers[from] = 1; _forceKey = true; } else _viewers.TryRemove(from, out _); break;
            case Channel.Stream when from == Watching: if (_decoder.Decode(d)) WatchUpdated?.Invoke(); break;
        }
    }

    // ---- Actions du joueur ----------------------------------------------------------------
    public void Say(string text)
    {
        text = text.Trim(); if (text.Length == 0 || Room == null) return; if (text.Length > 300) text = text[..300];
        Room.Send(Channel.Chat, global::System.Text.Encoding.UTF8.GetBytes(text));
        Chat?.Invoke(new(DateTime.Now, Room.Me, Room.Members.FirstOrDefault(m => m.Id == Room.Me)?.Name ?? "Moi", text));
    }
    public int MyEmote { get; private set; } = -1; public long MyEmoteUntil { get; private set; }
    public void Emote(int i) { if (i < 0 || i >= Emotes.Length) return; Room?.Send(Channel.Emote, [(byte)i]); MyEmote = i; MyEmoteUntil = Environment.TickCount64 + 3500; }
    public void Watch(int id)
    {
        if (Room == null) return; if (Watching >= 0) Room.Send(Channel.StreamControl, [0], Watching);
        Watching = id; if (id >= 0) Room.Send(Channel.StreamControl, [1], id); WatchUpdated?.Invoke();
    }
    public void EditChallenge(EncounterEntry e, string by) => _host.Post(_ => { var c = new List<EncounterEntry>(); Challenge?.Edit(e, by, c); if (c.Count > 0) Room?.SendJson(Channel.Challenge, c); ChallengeChanged?.Invoke(); });
    /// <summary>(peer, dx, dy en tuiles) pour la flèche de suivi, si on est dans la même région.</summary>
    public (float Dx, float Dy)? DirectionTo(Peer p) => Snapshot?.Position is { } me && p.Presence is { CanTrack: true, Pos: { } o } && me.World == o.World && me.MapId == o.MapId && me.MapGroup == o.MapGroup ? (o.X - me.X, o.Y - me.Y) : null;

    // ---- À chaque image, sur le fil d'émulation --------------------------------------------
    public void BeforeFrame(LibretroCore core) => Travel.BeforeFrame(core, Snapshot?.Battle is { Result: BattleResult.None });
    void OnFrame(LibretroCore core, int[] pixels)
    {
        _frame++; var now = Environment.TickCount64;
        TrackerSnapshot? s = null;
        try { s = _tracker?.Update(_frame); } catch (Exception e) { LibretroCore.Log?.Invoke("[suivi] " + e.Message); }
        if (s != null) Snapshot = s;
        // Le framebuffer peut avoir une image de retard sur l'état natif.
        _clearOverlayFrames = s is { FieldOverlayClear: true } ? Math.Min(3, _clearOverlayFrames + 1) : 0;
        _host.FrameAllowsOverlay = _clearOverlayFrames >= 3;
        if (Challenge is { Running: true } && s != null && now - _lastObserve >= 100) { _lastObserve = now; Observe(s, now); }
        if (Room == null) return; KeepSpeed(s);
        if (_resendAll) { _resendAll = false; _avatarsSent.Clear(); _lastPresence = null; _lastParty = ""; _lastEntriesAt = 0; }
        if (Shared == null)
        {
            if (_frame % 4 == 0 && s is { InOverworld: true }) CaptureAvatar();
            DrawPeers(core, pixels, s, now);
            if (Duo != null && _frame % 30 == 0 && Duo.Place(core) && core.SaveState() is { } st) core.LoadState(st);   // le moteur oublie le code qu'il avait traduit
            if (Duo != null) { Duo.OnFrame(core, (id, reach) => Near(id, reach, s)); _host.Held = Duo.Busy; }
        }
        SendPresence(core, s, now);
        if (Sharing.Party && now - _lastPartyAt > 1500 && s != null)
        {
            _lastPartyAt = now; var js = global::System.Text.Encoding.UTF8.GetString(Wire.Pack(s.Party));
            if (js != _lastParty) { _lastParty = js; Room.SendJson(Channel.Party, s.Party); }
        }
        if (core.Drew && !_viewers.IsEmpty && now - _lastStreamAt >= 48)
        {
            _lastStreamAt = now; var f = _encoder.Encode(pixels.AsSpan(0, core.Width * core.Height), core.Width, core.Height, _forceKey); _forceKey = false;
            if (f != null) foreach (var v in _viewers.Keys) Room.Send(Channel.Stream, f, v);
        }
    }

    bool Near(int id, PartnerReach reach, TrackerSnapshot? s) => _peers.TryGetValue(id, out var p) && reach switch
    {
        PartnerReach.Screen => p.Screen != null,
        PartnerReach.Zone => s?.Position is { } me && p.Presence is { InOverworld: true, Pos: { } o } && me.World == o.World && (me.ZoneId == o.ZoneId || me.MapGroup == o.MapGroup && me.MapId == o.MapId),
        _ => p.Presence is { InOverworld: true },
    };

    /// <summary>La vitesse décidée par le salon s'applique à tous ; un échange ou un combat entre joueurs se joue toujours à vitesse normale.</summary>
    void KeepSpeed(TrackerSnapshot? s)
    {
        if (Team is not { Rule: not SpeedRule.Free } t) { _host.SpeedLimit = 0; return; }
        _host.SpeedLimit = t.Limit.Speed;
        if (Shared != null) { if (Room!.IsHost) Shared.RequestedSpeed = t.Speed; return; }
        var v = Link is { Busy: true } || s?.Battle is { Kind: BattleKind.Link, Result: BattleResult.None } ? 1 : t.Speed; if (_host.Speed != v) _host.Speed = v;
    }

    /// <summary>À appeler chaque seconde : l'hôte cale le salon sur le PC le plus lent, si la règle le demande.</summary>
    public void Balance()
    {
        if (Room is { IsHost: true } r && Shared == null) Team?.Balance([(r.Me, Measured(_host.Reading.Capacity)), .. _peers.Values.Select(p => (p.Member.Id, p.Presence?.Capacity ?? 0))]);
    }
    /// <summary>Ce qui se dit aux autres : rien à vitesse normale, et au dixième pour ne pas renvoyer la fiche sans arrêt.</summary>
    double Measured(double speed) => _host.Reading.Fast ? Math.Round(speed, 1) : 0;

    void Observe(TrackerSnapshot s, long now)
    {
        foreach (var p in _peers.Values) Challenge!.Meet(p.Member.PlayerId, p.Member.Name, p.Presence is { Trainer.Length: > 0 } pr ? pr.Badges : -1);
        var changed = new List<EncounterEntry>(); var notices = new List<ChallengeNotice>();
        Challenge!.Observe(s, changed, notices);
        foreach (var k in Challenge.PendingFaints(s)) if (_tracker!.TryFaint(k)) notices.Add(new(NoticeLevel.Danger, "Un Pokémon perdu ne se relève pas : ses PV retombent à zéro. Range-le au PC."));
        if (changed.Count > 0) { Room?.SendJson(Channel.Challenge, changed); ChallengeChanged?.Invoke(); }
        else if (now - _lastEntriesAt > 20000 && Room != null && Challenge.Entries.Count > 0) { _lastEntriesAt = now; Room.SendJson(Channel.Challenge, Challenge.Entries); }
        notices.ForEach(n => Notice?.Invoke(n));
    }

    void SendPresence(LibretroCore core, TrackerSnapshot? s, long now)
    {
        if (now - _lastPresenceAt < 66) return;
        var p = new Presence(GameTitle, _host.Options.Core.Id, core.HasNetpacket, s?.Battle is { Kind: not BattleKind.None }, s?.InOverworld ?? false, Shared == null && (Sharing.Track || s?.InOverworld == true) ? s?.Position : null,
            s?.TrainerName ?? "", s?.Badges ?? 0, s?.PlayMinutes ?? 0, _avatarHash, Sharing.Look, Sharing.Watch && Shared == null, Sharing.Track && Shared == null, true, Duo?.GameId, Travel.GameId, Measured(_host.Reading.Real), Measured(_host.Reading.Capacity));
        if (p == _lastPresence && now - _lastPresenceAt < 1000) return;
        _lastPresence = p; _lastPresenceAt = now; Room!.SendJson(Channel.Presence, p);
    }

    void CaptureAvatar()
    {
        SpriteImage? a; try { a = _tracker!.CaptureAvatar(); } catch { return; }
        if (a == null || a.Width > 64 || a.Height > 64) return;
        uint h = Crc32.Of(global::System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.Pixels.AsSpan())); if (h == 0) h = 1; if (h == _avatarHash) return;
        _avatarHash = h; _avatar = a; if (!_avatarsSent.Add(h)) return;
        using var ms = new MemoryStream(); ms.Write(BitConverter.GetBytes(h)); ms.WriteByte((byte)a.Width); ms.WriteByte((byte)a.Height);
        using (var z = new DeflateStream(ms, CompressionLevel.Fastest, true)) z.Write(global::System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.Pixels.AsSpan()));
        Room!.Send(Channel.Avatar, ms.ToArray());
    }
    static void ReceiveAvatar(Peer p, byte[] d)
    {
        if (d.Length < 7) return; int w = d[4], h = d[5]; if (w is 0 or > 64 || h is 0 or > 64) return; var px = new int[w * h];
        try { using var z = new DeflateStream(new MemoryStream(d, 6, d.Length - 6), CompressionMode.Decompress); z.ReadExactly(global::System.Runtime.InteropServices.MemoryMarshal.AsBytes(px.AsSpan())); } catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return; }
        lock (p.Avatars) { if (p.Avatars.Count > 128) p.Avatars.Clear(); p.Avatars[BitConverter.ToUInt32(d)] = new(w, h, px); }
    }

    /// <summary>Position lissée : on affiche avec 130 ms de retard pour glisser entre deux messages au lieu de sauter.</summary>
    internal static MapPosition? Smooth(Peer p, long now)
    {
        lock (p.Path)
        {
            if (p.Path.Count == 0) return null; long t = now - 130;
            for (int i = p.Path.Count - 1; i > 0; i--)
            {
                var (t0, a) = p.Path[i - 1]; var (t1, b) = p.Path[i];
                if (t >= t1) return b;
                if (t < t0) continue;
                if (a.World != b.World || a.MapGroup != b.MapGroup || a.MapId != b.MapId || Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) > 3 || t1 == t0) return b;
                float k = (float)(t - t0) / (t1 - t0); return b with { X = a.X + (b.X - a.X) * k, Y = a.Y + (b.Y - a.Y) * k };
            }
            return p.Path[0].P;
        }
    }

    void DrawPeers(LibretroCore core, int[] pixels, TrackerSnapshot? s, long now)
    {
        List<(float Y, float X, SpriteImage Img, Peer P)>? draw = null;
        foreach (var p in _peers.Values)
        {
            p.Screen = null; if (s is not { InOverworld: true, Position: { } me } || p.Presence is not { InOverworld: true } pr || Smooth(p, now) is not { } pos || pos.World != me.World) continue;
            SpriteImage? img; lock (p.Avatars) p.Avatars.TryGetValue(pr.Avatar, out img);
            if (img == null)
            {
                var set = FallbackAvatars?.Invoke(pr.Look); if (set == null) continue;
                img = set[(int)pos.Facing * 2 % set.Length + (pos.Moving && now / 160 % 2 == 0 ? 1 : 0)];
            }
            float x, y; try { if (!_tracker!.TryProject(pos, img.Width, img.Height, out x, out y)) continue; } catch { continue; }
            if (x < -img.Width || y < -img.Height || x > 256 || y > 192) continue;
            int skip = Array.FindIndex(img.Pixels, c => (uint)c >> 24 > 127) / img.Width; p.Screen = (x, y + Math.Max(0, skip), img.Width, img.Height - Math.Max(0, skip));
            if (_host.FrameAllowsOverlay) (draw ??= []).Add((y + img.Height, x, img, p));
        }
        _host.KeepsImages = draw != null; if (draw == null) return;
        int limitH = core.System == GameSystem.NintendoDS ? Math.Min(192, core.Height) : core.Height;
        foreach (var (bottom, x, img, _) in draw.OrderBy(d => d.Y))
        {
            int x0 = (int)MathF.Round(x), y0 = (int)MathF.Round(bottom - img.Height);
            for (int j = 0; j < img.Height; j++)
            {
                int y = y0 + j; if ((uint)y >= (uint)limitH) continue;
                for (int i = 0; i < img.Width; i++) { int xx = x0 + i; if ((uint)xx >= (uint)core.Width) continue; int c = img.Pixels[j * img.Width + i]; if ((uint)c >> 24 > 127) pixels[y * core.Width + xx] = c; }
            }
        }
    }

    public void Dispose()
    {
        _host.FrameDone -= OnFrame; _host.Held = false; _host.KeepsImages = false; Travel.Dispose(); Duo?.Dispose(); Team?.Dispose(); Link?.Dispose(); Shared?.Dispose();
        if (Room != null) { Room.Received -= OnReceived; Room.Joined -= OnJoined; Room.Left -= OnLeft; Room.ConnectionChanged -= OnConnection; Room.Notice -= OnRelay; }
    }
}
