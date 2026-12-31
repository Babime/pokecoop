using PokeCoop.Core.Pokemon;
namespace PokeCoop.Core.Net;

public enum SpeedRule : byte
{
    /// <summary>Chacun règle sa vitesse (en partie partagée, c'est l'hôte).</summary>
    Free,
    /// <summary>Toujours à vitesse normale.</summary>
    Off,
    /// <summary>Accélérer demande l'accord de tous ; revenir à la normale, jamais.</summary>
    Vote,
    /// <summary>N'importe qui change la vitesse de tout le monde.</summary>
    Direct,
}
public enum BallotKind : byte { Speed, Rally }

/// <summary>Une question posée à tout le salon. Les votants sont fixés à l'ouverture : un joueur arrivé après ne bloque rien.</summary>
public sealed record Ballot(int Id, BallotKind Kind, int From, double Speed, string Place, int[] Voters, int[] Yes, int[] No);

/// <summary>
/// Ce que le salon décide ensemble : la vitesse commune et les rassemblements. L'hôte tranche et envoie à chaque fois l'état complet ;
/// un arrivant ou un nouvel hôte repart donc toujours du bon état.
/// </summary>
public sealed class TeamControl : IDisposable
{
    public const int VoteMs = 20_000, RallyMs = 5 * 60_000; public const double MinSpeed = 0.5;
    sealed record Message(string Do, double Speed = 1, int Id = 0, bool Yes = false, string? Place = null, Ballot? Ballot = null, string? Text = null, NoticeLevel Level = NoticeLevel.Info,
        /// <summary>Rassemblement que tout le monde vient d'accepter.</summary>
        Ballot? Go = null, double Limit = 0, int Slowest = 0);
    readonly RoomClient _room; readonly Func<long> _now; readonly object _gate = new();
    Ballot? _ballot; long _until; int _lastId, _agreed; double _speed = 1; readonly SpeedBalance _balance = new();

    public event Action? Changed;
    public event Action<ChallengeNotice>? Notice;
    /// <summary>Tout le monde est prêt, moi compris : le rassemblement a lieu.</summary>
    public event Action<Ballot>? Gathered;
    public double Speed { get { lock (_gate) return Rule is SpeedRule.Free or SpeedRule.Off ? 1 : Math.Min(_speed, Top); } }
    public Ballot? Current { get { lock (_gate) return _ballot; } }
    public SpeedRule Rule => _room.Info.Speed;
    public int Top => Math.Clamp(_room.Info.TopSpeed, 2, 5);
    /// <summary>Tout le monde au rythme du PC le plus lent.</summary>
    public bool Same => _room.Info.SameSpeed && Rule is SpeedRule.Vote or SpeedRule.Direct;
    /// <summary>Plafond décidé par l'hôte pour rester ensemble, et le joueur qui l'impose. 0 : tout le monde tient la vitesse demandée.</summary>
    public (double Speed, int Player) Limit { get { lock (_gate) return Same ? (_balance.Limit, _balance.Slowest) : (0, 0); } }
    /// <summary>Une question attend ma réponse. Pour un rassemblement, « pas encore » peut devenir « prêt ».</summary>
    public bool Asked => Current is { } b && b.Voters.Contains(_room.Me) && !b.Yes.Contains(_room.Me) && !b.No.Contains(_room.Me);

    public TeamControl(RoomClient room) : this(room, () => Environment.TickCount64) { }
    internal TeamControl(RoomClient room, Func<long> now) { _room = room; _now = now; room.Received += OnReceived; room.Joined += OnJoined; room.Left += OnLeft; }

    // ---- Demandes de ce joueur ----------------------------------------------------------------
    public void AskSpeed(double speed) => Ask(new("speed", speed));
    public void AskRally(string place) => Ask(new("rally", Place: place));
    public void Answer(bool yes) { if (Current is not { } b) return; lock (_gate) _agreed = yes ? b.Id : 0; Ask(new("answer", Id: b.Id, Yes: yes)); }
    /// <summary>Retire sa propre question.</summary>
    public void Cancel() { if (Current is { } b && (b.From == _room.Me || _room.IsHost)) Ask(new("cancel", Id: b.Id)); }
    /// <summary>Hôte : change la règle pour tout le salon, même en cours de partie.</summary>
    public void SetRule(SpeedRule rule, int top, bool same = false)
    {
        if (!_room.IsHost) return; _room.UpdateInfo(_room.Info with { Speed = rule, TopSpeed = top, SameSpeed = same });
        lock (_gate) { _balance.Reset(); if (rule is SpeedRule.Off or SpeedRule.Free) _speed = 1; if (_ballot is { Kind: BallotKind.Speed }) _ballot = null; }
        Publish(rule switch { SpeedRule.Off => "L'accéléré est coupé : retour à la vitesse normale.", SpeedRule.Vote => $"L'accéléré se vote à présent, jusqu'à ×{top}.", SpeedRule.Direct => $"Tout le monde peut changer la vitesse, jusqu'à ×{top}.", _ => "Chacun règle sa vitesse." } + (Same ? " Tout le monde avance au rythme du PC le plus lent." : ""));
    }
    /// <summary>Hôte : fixe la part d'XP des équipiers en réserve pour tout le salon, ou la rend à chacun (-1).</summary>
    public void SetMultiXp(int share)
    {
        if (!_room.IsHost) return; _room.UpdateInfo(_room.Info with { MultiXp = share });
        Publish(share switch { < 0 => "Chacun règle son MultiXP.", 0 => "Le MultiXP est désactivé pour tout le salon.", _ => $"Le MultiXP passe à {share} % pour tout le salon." });
    }
    /// <summary>Hôte : catégories modernes ou règle d'origine, pour tout le salon. Deux règles différentes fausseraient les combats entre joueurs.</summary>
    public void SetMoveSplit(bool on)
    {
        if (!_room.IsHost) return; _room.UpdateInfo(_room.Info with { MoveSplit = on });
        Publish(on ? "Catégories modernes pour tout le salon : chaque attaque est physique ou spéciale." : "Retour aux catégories d'origine : le type de l'attaque décide.");
    }
    /// <summary>Hôte, chaque seconde : cale le salon sur le PC le plus lent.</summary>
    /// <param name="capacities">Vitesse que chaque joueur peut tenir ; 0 : inconnue, il ne compte pas.</param>
    public void Balance(IEnumerable<(int Player, double Speed)> capacities)
    {
        if (!_room.IsHost || !Same) return;
        lock (_gate) if (!_balance.Next(Math.Min(_speed, Top), capacities)) return;
        Publish();
    }
    void Ask(Message m) { if (_room.IsHost) Decide(_room.Me, m); else _room.SendJson(Channel.Team, m, _room.Host); }

    // ---- Réseau -------------------------------------------------------------------------------
    void OnReceived(int from, Channel ch, byte[] d)
    {
        if (ch != Channel.Team || Wire.Unpack<Message>(d) is not { } m) return;
        if (m.Do != "state") { if (_room.IsHost) Decide(from, m); return; }
        if (from != _room.Host || !double.IsFinite(m.Speed) || !double.IsFinite(m.Limit) || m.Ballot is { } b && (b.Voters == null || b.Yes == null || b.No == null || b.Voters.Length > Wire.MaxPlayers)) return;
        // Personne n'est déplacé sans avoir dit oui lui-même.
        bool go = m.Go is { Kind: BallotKind.Rally, Yes: not null, No: not null, Voters: { Length: <= Wire.MaxPlayers } v } && v.Contains(_room.Me) && _room.Members.Any(x => x.Id == m.Go.From);
        lock (_gate)
        {
            if (go) { go = m.Go!.From == _room.Me ? _ballot?.Id == m.Go.Id && _ballot.From == _room.Me : _agreed == m.Go.Id; _agreed = 0; }
            _speed = Math.Clamp(m.Speed, MinSpeed, 5); _balance.Set(m.Limit, m.Slowest); if (m.Ballot != null && m.Ballot.Id != _ballot?.Id) _until = _now() + (m.Ballot.Kind == BallotKind.Rally ? RallyMs : VoteMs);
            _ballot = m.Ballot == null ? null : m.Ballot with { Place = Wire.CleanName(m.Ballot.Place, 40, "") }; _lastId = Math.Max(_lastId, m.Ballot?.Id ?? 0);
        }
        if (m.Text is { Length: > 0 and < 300 } t) Notice?.Invoke(new(m.Level, t)); Changed?.Invoke(); if (go) Gathered?.Invoke(m.Go!);
    }
    void OnJoined(Member m)
    {
        if (!_room.IsHost) return; lock (_gate) _room.SendJson(Channel.Team, State(null, NoticeLevel.Info), m.Id);
        var seats = Seats.Add(Seats.Clean(_room.Info.Seats), _room.Members.Select(x => x.PlayerId)); if (!seats.SequenceEqual(_room.Info.Seats ?? [])) _room.UpdateInfo(_room.Info with { Seats = seats });
    }
    void OnLeft(Member m)
    {
        if (!_room.IsHost) return; // y compris si l'hôte vient de partir : le suivant reprend la question en cours
        string? text = null;
        lock (_gate)
        {
            if (_ballot is not { } b || !b.Voters.Contains(m.Id)) return;
            if (b.Kind == BallotKind.Speed) { _ballot = null; text = $"{m.Name} est parti : la vitesse ne change pas."; }
            else if (b.From == m.Id) { _ballot = null; text = $"{m.Name} est parti : rassemblement annulé."; }
            else _ballot = b with { Voters = [.. b.Voters.Where(i => i != m.Id)], Yes = [.. b.Yes.Where(i => i != m.Id)], No = [.. b.No.Where(i => i != m.Id)] };
        }
        if (text != null || !Close()) Publish(text);
    }

    // ---- Côté hôte ----------------------------------------------------------------------------
    string Name(int id) => _room.Members.FirstOrDefault(m => m.Id == id)?.Name ?? "Un joueur";
    Message State(string? text, NoticeLevel level, Ballot? go = null) => new("state", _speed, Ballot: _ballot, Text: text, Level: level, Go: go, Limit: _balance.Limit, Slowest: _balance.Slowest);
    void Publish(string? text = null, NoticeLevel level = NoticeLevel.Info, Ballot? go = null)
    {
        lock (_gate) _room.SendJson(Channel.Team, State(text, level, go)); if (text != null) Notice?.Invoke(new(level, text)); Changed?.Invoke();
        if (go != null && go.Voters.Contains(_room.Me)) Gathered?.Invoke(go);
    }
    void Tell(int who, string text) { if (who == _room.Me) Notice?.Invoke(new(NoticeLevel.Info, text)); else lock (_gate) _room.SendJson(Channel.Team, State(text, NoticeLevel.Info), who); }

    void Decide(int from, Message m)
    {
        if (_room.Members.All(x => x.Id != from)) return; string? text = null;
        switch (m.Do)
        {
            case "speed":
                if (!double.IsFinite(m.Speed) || Rule == SpeedRule.Free) return; if (Rule == SpeedRule.Off) { Tell(from, "L'accéléré est coupé dans ce salon."); return; }
                var v = Math.Round(Math.Clamp(m.Speed, MinSpeed, Top), 2);
                lock (_gate)
                {
                    if (v == Math.Min(_speed, Top) && !(v == 1 && _ballot is { Kind: BallotKind.Speed })) return;
                    // Ralentir ou revenir à la normale ne demande l'avis de personne.
                    if (v <= 1 || Rule == SpeedRule.Direct || _room.Members.Count == 1) { _speed = v; if (_ballot is { Kind: BallotKind.Speed }) _ballot = null; text = $"{Name(from)} passe la vitesse à ×{v:0.##}."; }
                    else if (_ballot == null) Open(new(0, BallotKind.Speed, from, v, "", [], [from], []), VoteMs);
                    else if (_ballot.Kind == BallotKind.Speed && _ballot.Speed == v) return;
                    else { Tell(from, "Une question est déjà posée au salon : réponds d'abord."); return; }
                }
                Publish(text); return;
            case "rally":
                lock (_gate) { if (_ballot != null) { Tell(from, "Une question est déjà posée au salon : réponds d'abord."); return; } Open(new(0, BallotKind.Rally, from, 1, Wire.CleanName(m.Place, 40, ""), [], [from], []), RallyMs); }
                if (!Close()) Publish(); return;
            case "answer":
                lock (_gate)
                {
                    if (_ballot is not { } b || b.Id != m.Id || !b.Voters.Contains(from) || (m.Yes ? b.Yes : b.No).Contains(from)) return;
                    _ballot = b with { Yes = m.Yes ? [.. b.Yes, from] : [.. b.Yes.Where(i => i != from)], No = m.Yes ? [.. b.No.Where(i => i != from)] : [.. b.No, from] };
                    if (!m.Yes && b.Kind == BallotKind.Speed) { _ballot = null; text = $"{Name(from)} a dit non : la vitesse ne change pas."; }
                }
                if (text != null || !Close()) Publish(text); return;
            case "cancel":
                lock (_gate) { if (_ballot is not { } b || b.Id != m.Id || b.From != from && from != _room.Host) return; _ballot = null; text = b.Kind == BallotKind.Rally ? "Rassemblement annulé." : "Demande de vitesse annulée."; }
                Publish(text); return;
        }
    }
    void Open(Ballot b, int ms) { _ballot = b with { Id = ++_lastId, Voters = [.. _room.Members.Select(m => m.Id)] }; _until = _now() + ms; }

    /// <summary>Tout le monde a dit oui : la question se referme et prend effet.</summary>
    bool Close()
    {
        string text; Ballot b; lock (_gate)
        {
            if (_ballot is not { } now || !now.Voters.All(now.Yes.Contains)) return false; b = now; _ballot = null;
            if (b.Kind == BallotKind.Speed) { _speed = Math.Min(b.Speed, Top); text = $"Tout le monde est d'accord : vitesse ×{_speed:0.##}."; } else text = "Tout le monde est prêt : c'est parti !";
        }
        Publish(text, NoticeLevel.Good, b.Kind == BallotKind.Rally ? b : null); return true;
    }

    /// <summary>À appeler chaque seconde : une question sans réponse finit par se refermer.</summary>
    public void Tick()
    {
        if (!_room.IsHost) return; string text; lock (_gate) { if (_ballot is not { } b || _now() < _until) return; _ballot = null; text = b.Kind == BallotKind.Speed ? "Tout le monde n'a pas répondu : la vitesse ne change pas." : "Rassemblement annulé : tout le monde n'était pas prêt."; }
        Publish(text);
    }
    public void Dispose() { _room.Received -= OnReceived; _room.Joined -= OnJoined; _room.Left -= OnLeft; }
}
