using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Core.Net;

/// <summary>
/// Les déplacements : après un rassemblement accepté par tous, chacun est amené à l'endroit exact de celui qui l'a proposé ;
/// « Unstuck » ramène au dernier Centre Pokémon. Rien ne bouge tant que le jeu n'est pas libre, et une copie de secours précède chaque départ.
/// </summary>
public sealed class TravelControl : IDisposable
{
    /// <summary>Attente la plus longue pour donner sa position, puis pour partir.</summary>
    public const int WaitMs = 5 * 60_000;
    /// <summary>Images d'attente pour Unstuck : au-delà, le jeu est occupé pour de bon et on le dit.</summary>
    public const int BusyFrames = 240;
    /// <summary>Images sans bouger avant de donner sa position.</summary>
    public const int StillFrames = 10;
    const int MaxSpot = 256;
    enum Why : byte { Unknown, Unsupported, Place, Late }
    /// <param name="Do">spot : voici où je suis ; none : je ne peux pas le dire ; there : je suis arrivé ; stay : je n'ai pas pu venir.</param>
    sealed record Message(string Do, int Id, string? Game = null, byte[]? Spot = null, Why Why = Why.Unknown);
    sealed record Trip(byte[]? Spot, int From, int Id, long Until) { public bool Saved, Started, Warned; public int Waited; }

    readonly RoomClient? _room; readonly TeamControl? _team; readonly ITravelGame? _game; readonly Func<int, string?> _gameOf; readonly Action _backup; readonly Func<long> _now; readonly object _gate = new();
    (int Id, int[] To, long Until)? _give; byte[]? _still; int _stillFor;     // celui qui a proposé : sa position reste à donner
    (int Id, int From, long Until)? _hope;                                    // les autres : position attendue
    Trip? _next, _trip; bool _home; (int Id, HashSet<int> Who)? _coming;

    public event Action<ChallengeNotice>? Notice;
    /// <summary>Le jeu lancé sait se déplacer.</summary>
    public bool Supported => _game != null;
    public string? GameId => _game?.Id;
    /// <summary>Un départ est prévu ou en cours.</summary>
    public bool Busy { get { lock (_gate) return _trip != null || _next != null || _home; } }

    /// <param name="gameOf">Le jeu annoncé par un joueur du salon s'il sait se déplacer, ou null.</param>
    /// <param name="backup">Copie de secours de la partie, sur le fil d'émulation.</param>
    public TravelControl(RoomClient? room, TeamControl? team, ITravelGame? game, Func<int, string?> gameOf, Action backup) : this(room, team, game, gameOf, backup, () => Environment.TickCount64) { }
    internal TravelControl(RoomClient? room, TeamControl? team, ITravelGame? game, Func<int, string?> gameOf, Action backup, Func<long> now)
    {
        (_room, _team, _game, _gameOf, _backup, _now) = (room, team, game, gameOf, backup, now);
        if (room != null) room.Received += OnReceived; if (team != null) team.Gathered += OnGathered;
    }

    void Say(string text, NoticeLevel level = NoticeLevel.Info) => Notice?.Invoke(new(level, text));
    string Name(int id) => _room?.Members.FirstOrDefault(m => m.Id == id)?.Name ?? "Un joueur";
    void Send(Message m, int to) { if (_room!.Members.Any(x => x.Id == to)) _room.SendJson(Channel.Travel, m, to); }

    // ---- Demandes de ce joueur ----------------------------------------------------------------
    /// <summary>Ramène au dernier Centre Pokémon. Le refus éventuel arrive par <see cref="Notice"/>.</summary>
    public void Unstuck() { if (_game == null) Say("Unstuck n'existe pas pour ce jeu."); else lock (_gate) _home = true; }

    // ---- Salon --------------------------------------------------------------------------------
    /// <summary>Tout le monde est prêt.</summary>
    void OnGathered(Ballot b)
    {
        int me = _room!.Me; string? say = null;
        lock (_gate)
        {
            _give = null; _hope = null; _coming = null;
            if (b.From != me) { if (_game != null) _hope = (b.Id, b.From, _now() + WaitMs + 15_000); return; }
            int[] others = [.. b.Voters.Where(i => i != me)], able = [.. others.Where(i => _game != null && _gameOf(i) == _game.Id)];
            if (_game == null) { foreach (var i in others) Send(new("none", b.Id, Why: Why.Unsupported), i); return; }
            if (able.Length > 0) { _give = (b.Id, others, _now() + WaitMs); _still = null; _stillFor = 0; say = "Reste où tu es : les autres arrivent sur ta case."; }
            else if (others.Length > 0) say = "Le jeu ou le moteur des autres ne permet pas de les déplacer : ils te rejoignent à pied.";
        }
        if (say != null) Say(say);
    }

    void OnReceived(int from, Channel ch, byte[] d)
    {
        if (ch != Channel.Travel || from == _room!.Me || Wire.Unpack<Message>(d) is not { } m) return; string? say = null; var level = NoticeLevel.Info;
        lock (_gate) switch (m.Do)
        {
            case "spot" when _game == null: Send(new("stay", m.Id, Why: Why.Unsupported), from); return;
            // Une position ne compte que si elle vient de celui dont j'ai accepté le rassemblement, une seule fois.
            case "spot" or "none":
                if (_hope is not { } h || h.Id != m.Id || h.From != from) return; _hope = null;
                if (m.Do == "none") say = $"{Name(from)} ne peut pas donner sa position{(m.Why == Why.Place ? " à cet endroit" : m.Why == Why.Late ? " : son jeu est resté occupé trop longtemps" : "")}. Personne n'est déplacé.";
                else if (m.Game == _game!.Id && m.Spot is { Length: > 0 and <= MaxSpot } spot && _game.Valid(spot)) { _next = new(spot, from, m.Id, _now() + WaitMs); return; }
                else { Send(new("stay", m.Id, Why: Why.Place), from); say = $"La position de {Name(from)} n'est pas utilisable dans ton jeu : tu restes où tu es."; level = NoticeLevel.Warning; }
                break;
            case "there" or "stay":
                if (_coming is not { } c || c.Id != m.Id || !c.Who.Remove(from)) return;
                say = m.Do == "there" ? $"{Name(from)} est arrivé." : $"{Name(from)} n'a pas pu te rejoindre{m.Why switch { Why.Unsupported => " : son jeu ou son moteur ne le permet pas", Why.Place => " : l'endroit n'est pas utilisable dans son jeu", Why.Late => " : son jeu est resté occupé trop longtemps", _ => "" }}."; break;
            default: return;
        }
        Say(say!, level);
    }

    // ---- Avant chaque image, sur le fil d'émulation -------------------------------------------
    public void BeforeFrame(IGameMemory m, bool inBattle)
    {
        if (_game == null) return; List<ChallengeNotice>? notes = null; bool save = false;
        void Note(string text, NoticeLevel level = NoticeLevel.Info) => (notes ??= []).Add(new(level, text));
        lock (_gate)
        {
            var now = _now();
            if (_give is { } g) Give(m, g, now, Note);
            if (_hope is { } h && now > h.Until) { _hope = null; Note($"{Name(h.From)} n'a pas donné sa position : tu restes où tu es."); }
            var phase = _game.Phase(m);
            if (_home) { _home = false; AskHome(m, inBattle, Note); }
            if (_next != null && !(_trip is { Started: true } && phase == TravelPhase.Moving)) { if (phase != TravelPhase.None) { _game.Clear(m); phase = TravelPhase.None; } _trip = _next; _next = null; }
            if (_trip is not { } t) { if (phase is TravelPhase.Asked or TravelPhase.Arrived) _game.Clear(m); }      // reste d'un état enregistré
            else save = Follow(m, t, phase, now, Note);
        }
        // Le départ n'est demandé qu'une fois la copie de secours faite.
        if (save) { _backup(); lock (_gate) if (_trip is { } t) Start(m, t, Note); }
        notes?.ForEach(n => Notice?.Invoke(n));
    }

    void Give(IGameMemory m, (int Id, int[] To, long Until) g, long now, Action<string, NoticeLevel> note)
    {
        var spot = _game!.Here(m, out var problem); Why? no = problem != null ? Why.Place : now > g.Until ? Why.Late : null;
        if (no is { } why)
        {
            _give = null; foreach (var i in g.To) Send(new("none", g.Id, Why: why), i);
            note(problem ?? "Ton jeu est resté occupé trop longtemps : personne n'est déplacé.", NoticeLevel.Warning); return;
        }
        if (spot == null || _still == null || !spot.AsSpan().SequenceEqual(_still)) { _still = spot; _stillFor = 0; return; }
        if (++_stillFor < StillFrames) return;
        _give = null; _coming = (g.Id, [.. g.To]); foreach (var i in g.To) Send(new("spot", g.Id, _game.Id, spot), i);
    }

    void AskHome(IGameMemory m, bool inBattle, Action<string, NoticeLevel> note)
    {
        if (_trip != null || _next != null) note("Un déplacement est déjà prévu : attends qu'il se termine.", NoticeLevel.Info);
        else if (inBattle) note("Unstuck ne marche pas pendant un combat.", NoticeLevel.Warning);
        else if (_game!.Ready(m) && _game.Stuck(m) is { } why) note(why, NoticeLevel.Warning);
        else if (_game.Ready(m) && !_game.HasHome(m)) note("Le jeu ne connaît pas encore ton dernier Centre Pokémon.", NoticeLevel.Warning);
        else _trip = new(null, -1, 0, long.MaxValue);
    }

    /// <summary>Vrai : tout est prêt, il ne manque que la copie de secours.</summary>
    bool Follow(IGameMemory m, Trip t, TravelPhase phase, long now, Action<string, NoticeLevel> note)
    {
        if (t.Started && phase == TravelPhase.Moving) return false;
        if (t.Started && phase == TravelPhase.Arrived)
        {
            _trip = null; _game!.Clear(m); if (t.Spot != null) Send(new("there", t.Id), t.From);
            note(t.Spot == null ? "Te voilà au dernier Centre Pokémon." : $"Te voilà auprès de {Name(t.From)}.", NoticeLevel.Good); return false;
        }
        t.Waited++;
        if (t.Spot == null ? t.Waited > BusyFrames : now > t.Until)
        {
            _trip = null; _game!.Clear(m); if (t.Spot != null) Send(new("stay", t.Id, Why: Why.Late), t.From);
            note(t.Spot == null ? "Le jeu est occupé : termine le dialogue, le menu ou la scène en cours, puis réessaie." : "Ton jeu est resté occupé trop longtemps : tu restes où tu es.", NoticeLevel.Warning); return false;
        }
        if (phase == TravelPhase.Asked) return false;
        t.Started = false;                                                             // pas encore demandé, ou effacé par un état rechargé
        bool ready = _game!.Ready(m); var stuck = ready ? _game.Stuck(m) : null;
        if (ready && stuck == null) return !t.Saved || Start(m, t, note);
        if (!t.Warned && (stuck != null || t.Spot != null && t.Waited > 60)) { t.Warned = true; note(stuck != null ? stuck + " Le départ attend que tu en sortes." : "Le départ attend que tu sois libre : termine le combat, le dialogue ou le menu en cours.", NoticeLevel.Info); }
        return false;
    }
    bool Start(IGameMemory m, Trip t, Action<string, NoticeLevel> note)
    {
        t.Saved = true; if (_game!.Go(m, t.Spot)) { t.Started = true; return false; }
        _trip = null; if (t.Spot != null) Send(new("stay", t.Id, Why: Why.Unsupported), t.From);
        note("Ce jeu a été trop modifié pour y déplacer le joueur sans risque.", NoticeLevel.Warning); return false;
    }

    public void Dispose() { if (_room != null) _room.Received -= OnReceived; if (_team != null) _team.Gathered -= OnGathered; }
}
