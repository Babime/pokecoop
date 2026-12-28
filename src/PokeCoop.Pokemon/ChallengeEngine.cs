using System.Text.Json;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Pokemon;

/// <summary>
/// Règles Nuzlocke et Soul Link. Chaque joueur ne calcule que ses entrées ; les conséquences chez lui de ce qui arrive aux autres
/// (mort, rencontre ratée) sont appliquées au prochain Observe, pour être diffusées comme n'importe quelle modification.
/// </summary>
public sealed class ChallengeEngine : IChallengeEngine
{
    const int DeathFrames = 3, MissFrames = 90, MoveFrames = 20;
    /// <summary>Un ami absent depuis plus longtemps ne retient plus la limite de niveau ni les duels.</summary>
    const long AwayMs = 14L * 24 * 3600 * 1000;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    readonly Func<long> _now;
    readonly Dictionary<(string Player, string Slot), EncounterEntry> _entries = [];
    readonly Dictionary<uint, string> _known = [];       // Pokémon déjà vus en équipe → emplacement ("" = hors défi)
    readonly Dictionary<int, string> _zones = [];        // lieu → emplacement qui l'a consommé
    readonly HashSet<string> _said = [];                 // annonces à ne pas répéter
    readonly Dictionary<uint, int> _zeroHp = [];
    readonly Dictionary<string, Friend> _friends = [];
    readonly Dictionary<string, int> _moved = [];        // emplacement → observations depuis un passage équipe / PC
    readonly Dictionary<(string Slot, string Player), bool> _apart = [];   // paires séparées déjà signalées
    string _game = ""; int _badges = -1, _wiped, _livesSaid = -1;
    bool _baseline, _ballsSeen; string? _fight; uint _fightKey, _ignored; int _since;

    public ChallengeEngine() : this(() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) { }
    internal ChallengeEngine(Func<long> now) => _now = now;

    public ChallengeRules Rules { get; private set; } = new();
    public bool SharedLevelCap { get; init; } = true;
    public string LocalPlayerId { get; private set; } = "";
    public bool Running { get; private set; }
    public IReadOnlyCollection<EncounterEntry> Entries => _entries.Values.OrderBy(e => e.SlotKey, StringComparer.Ordinal).ThenBy(e => e.PlayerId, StringComparer.Ordinal).ToArray();

    bool Soul => Rules.Mode == ChallengeMode.SoulLink;
    IEnumerable<EncounterEntry> Mine => _entries.Values.Where(e => e.PlayerId == LocalPlayerId);
    sealed record Friend(string Name, int Badges, long Seen);
    static bool Zone(string slot) => slot != EncounterEntry.Run && !slot.StartsWith(EncounterEntry.Extra, StringComparison.Ordinal);
    IEnumerable<EncounterEntry> Partners(string slot) => Soul && Zone(slot) && (slot != "starter" || Rules.StartersLinked) ? _entries.Values.Where(e => e.SlotKey == slot && e.PlayerId != LocalPlayerId) : [];

    public void Start(string localPlayerId, ChallengeRules rules)
    {
        ArgumentException.ThrowIfNullOrEmpty(localPlayerId);
        Clear(); LocalPlayerId = localPlayerId; Rules = rules; Running = rules.Mode != ChallengeMode.None;
    }
    public void Continue(string localPlayerId, ChallengeRules rules)
    {
        // Lier par zone ou par ordre change le sens des emplacements : l'ancien tableau n'aurait plus de sens.
        if (LocalPlayerId != localPlayerId || Rules.Mode != rules.Mode || Rules.LinkBy != rules.LinkBy || rules.Mode == ChallengeMode.None) { Start(localPlayerId, rules); return; }
        Rules = rules; Running = true;
    }
    void Clear() { _friends.Clear(); _moved.Clear(); _apart.Clear(); _game = ""; _badges = _livesSaid = -1; _wiped = 0; _entries.Clear(); _known.Clear(); _zones.Clear(); _said.Clear(); _zeroHp.Clear(); _baseline = _ballsSeen = false; _fight = null; _fightKey = _ignored = 0; _since = 0; }

    // ---- Partie locale ----------------------------------------------------------------------------------

    public void Observe(TrackerSnapshot s, List<EncounterEntry> changed, List<ChallengeNotice> notices)
    {
        if (!Running) return;
        if (s.SaveLoaded)
        {
            if (s.BallCount > 0) _ballsSeen = true;
            _game = s.GameName; _badges = s.Badges;
            if (!_baseline) Baseline(s, changed);
            Battle(s, changed, notices); Arrivals(s, changed, notices); Deaths(s, changed, notices); Team(s, changed); Standing(s, changed); Caps(s, notices); Duels(notices);
        }
        Links(changed, notices); Announce(notices);
    }
    /// <summary>Un combat perdu avant d'avoir des Poké Balls (le premier rival) ne compte pas : la course n'a pas commencé.</summary>
    bool Began(TrackerSnapshot s) => !Rules.StartAtFirstBalls || _ballsSeen || s.Badges > 0;

    /// <summary>Pokémon déjà là au lancement du défi : ils y entrent par leur lieu de rencontre.</summary>
    void Baseline(TrackerSnapshot s, List<EncounterEntry> changed)
    {
        if (s.Party.Count == 0 && s.Badges == 0 && s.BallCount == 0) { _baseline = true; return; }
        if (s.Party.Count == 0) return;
        _baseline = true; bool starter = s.Party.Count == 1 && s.BallCount == 0 && s.Badges == 0 && !HasMine("starter");
        foreach (var m in s.Party)
        {
            if (_known.ContainsKey(m.Key)) continue;
            if (Mine.FirstOrDefault(e => e.MonKey == m.Key && m.Key != 0) is { } have) { _known[m.Key] = have.SlotKey; continue; }
            var name = GameData.Location(s.Generation, m.MetZoneId);
            string slot = starter ? "starter" : _zones.ContainsKey(m.MetZoneId) ? "" : SlotFor(m.MetZoneId);
            _known[m.Key] = slot; if (slot == "") { if (m.Hp == 0) _zeroHp[m.Key] = DeathFrames; continue; }   // déjà K.O. avant le défi : pas une perte
            if (!starter) _zones[m.MetZoneId] = slot;
            Put(Entry(slot, starter ? "Starter" : name.Length > 0 ? name : "Lieu inconnu", m, m.Hp == 0 && !m.Egg ? EncounterOutcome.Dead : EncounterOutcome.Caught), changed);
        }
    }

    void Battle(TrackerSnapshot s, List<EncounterEntry> changed, List<ChallengeNotice> notices)
    {
        var b = s.Battle; bool fighting = b is { Kind: BattleKind.Wild, Result: BattleResult.None } && b.Foes.Count > 0;
        if (fighting && _fight == null && s.Position is { } p && !b!.Foes.Any(f => f.Key == _ignored)) Encounter(b, p, changed, notices);
        if (_fight != null)
        {
            var e = _entries[(LocalPlayerId, _fight)]; bool same = fighting && b!.Foes.Any(f => f.Key == _fightKey);
            if (e.Outcome != EncounterOutcome.Pending) _fight = null; // déjà réglé (capture vue en équipe ou correction manuelle)
            else if (b is { Result: BattleResult.Caught }) Caught(e, null, changed, notices);
            else if (b is { Result: not BattleResult.None } || !same && ++_since > MissFrames)
            {
                Put(e with { Outcome = EncounterOutcome.Missed, Cause = MissedBy(e.SlotKey) }, changed); _fight = null;
                notices.Add(new(NoticeLevel.Warning, $"{Names.Species(e.SpeciesName)} s'est échappé : plus de capture sur {Names.Place(e.SlotName)}."));
            }
            else if (same) _since = 0;
        }
        if (b == null) _ignored = 0;
    }

    void Encounter(BattleState b, MapPosition p, List<EncounterEntry> changed, List<ChallengeNotice> notices)
    {
        void Skip() => _ignored = b.Foes[0].Key;
        if (Rules.StartAtFirstBalls && !_ballsSeen) { Skip(); return; }
        var zone = p.ZoneName.Length > 0 ? p.ZoneName : "cette zone"; var place = Names.Place(zone); // le tableau, lui, garde le nom français
        var foe = b.Foes[0];
        if (Rules.ShinyClause && b.Foes.FirstOrDefault(f => f.Shiny) is { } sh) { notices.Add(new(NoticeLevel.Good, $"{Names.Species(sh.SpeciesName)} chromatique : capture libre !")); Skip(); return; }
        if (Rules.NoLegendaries && b.Foes.All(f => GameData.IsLegendary(Id(f)))) { notices.Add(new(NoticeLevel.Warning, $"{Names.Species(foe.SpeciesName)} est un légendaire : capture interdite, la zone reste libre.")); Skip(); return; }
        if (Rules.OnlyType is { Length: > 0 } only && b.Foes.All(f => f.Types.Length > 0 && !f.Types.Contains(only))) { notices.Add(new(NoticeLevel.Info, $"{Names.Species(foe.SpeciesName)} n'est pas de type {Names.Type(only)} : cherche-en un autre.")); Skip(); return; }
        if (_zones.TryGetValue(p.ZoneId, out _)) { if (_said.Add($"used:{p.ZoneId}")) notices.Add(new(NoticeLevel.Info, $"{place} : rencontre déjà utilisée.")); Skip(); return; }
        if (Rules.DupesClause)
        {
            var lines = Mine.Where(e => e.Outcome is not (EncounterOutcome.Missed or EncounterOutcome.Pending)).Select(Line).ToHashSet();
            foreach (var m in s_party(b)) if (!lines.Contains(Line(m))) { foe = m; goto fresh; }
            notices.Add(new(NoticeLevel.Info, $"{Names.Species(foe.SpeciesName)} est un doublon : cherche-en un autre.")); Skip(); return;
        }
    fresh:
        var slot = SlotFor(p.ZoneId); _zones[p.ZoneId] = slot; _fight = slot; _fightKey = foe.Key; _since = 0;
        Put(Entry(slot, zone, foe, EncounterOutcome.Pending), changed);
        notices.Add(MissedBy(slot) is { } first ? new(NoticeLevel.Warning, $"Rencontre sur {place} : {Names.Species(foe.SpeciesName)}. {Who(first)} a raté la sienne : tu peux le capturer, mais pas le jouer.")
            : new(NoticeLevel.Good, $"Première rencontre sur {place} : {Names.Species(foe.SpeciesName)} !"));
        static IEnumerable<PartyMon> s_party(BattleState b) => b.Foes;
    }

    void Arrivals(TrackerSnapshot s, List<EncounterEntry> changed, List<ChallengeNotice> notices)
    {
        foreach (var m in s.Party)
        {
            if (_known.TryGetValue(m.Key, out var at))
            {
                // Surnom et évolution : on garde le tableau à jour.
                if (at != "" && _entries.TryGetValue((LocalPlayerId, at), out var cur) && cur.MonKey == m.Key && !m.Egg)
                {
                    bool linked = Partners(at).Any(p => p.Outcome is EncounterOutcome.Caught or EncounterOutcome.Boxed or EncounterOutcome.Dead);
                    string nickname = linked ? cur.Nickname : m.Nickname;
                    if (cur.Species != Id(m) || cur.SpeciesName != m.SpeciesName || cur.Nickname != nickname)
                        Put(cur with { Species = Id(m), SpeciesName = m.SpeciesName, Nickname = nickname, Types = m.Types }, changed);
                }
                continue;
            }
            if (Mine.FirstOrDefault(e => e.MonKey == m.Key) is { } e)
            {
                _known[m.Key] = e.SlotKey; if (e.Outcome is EncounterOutcome.Pending or EncounterOutcome.Missed) Caught(e, m, changed, notices); continue;
            }
            _known[m.Key] = "";
            if (Rules.NoLegendaries && !m.Egg && GameData.IsLegendary(Id(m))) { notices.Add(new(NoticeLevel.Warning, $"{Names.Species(m.SpeciesName)} est un légendaire : les règles l'interdisent, laisse-le au PC.")); continue; }
            if (s.Party.Count == 1 && !HasMine("starter") && !Mine.Any()) { _known[m.Key] = "starter"; Put(Entry("starter", "Starter", m, EncounterOutcome.Caught), changed); notices.Add(new(NoticeLevel.Good, $"{Names.Species(m.SpeciesName)} est ton starter.")); continue; }
            // Cadeau, œuf ou échange : il compte pour le lieu où on le reçoit, si ce lieu est encore libre.
            if (s.Battle != null || s.Position is not { } p || _zones.ContainsKey(p.ZoneId)) continue;
            var slot = SlotFor(p.ZoneId); _zones[p.ZoneId] = slot; _known[m.Key] = slot;
            var place = p.ZoneName.Length > 0 ? p.ZoneName : "cette zone"; Put(Entry(slot, place, m, EncounterOutcome.Caught), changed);
            notices.Add(new(NoticeLevel.Good, $"{Names.Species(m.SpeciesName)} reçu : il compte pour {Names.Place(place)}."));
        }
    }

    void Caught(EncounterEntry e, PartyMon? m, List<EncounterEntry> changed, List<ChallengeNotice> notices)
    {
        Put(e with { Outcome = EncounterOutcome.Caught, Cause = null, Nickname = m?.Nickname ?? e.Nickname, Level = m?.Level ?? e.Level }, changed); if (_fight == e.SlotKey) _fight = null;
        notices.Add(new(NoticeLevel.Good, $"{Names.Species(e.SpeciesName)} capturé sur {Names.Place(e.SlotName)} !"));
    }

    void Deaths(TrackerSnapshot s, List<EncounterEntry> changed, List<ChallengeNotice> notices)
    {
        if (!Began(s)) return;
        foreach (var m in s.Party)
        {
            if (m.Egg || m.MaxHp <= 0 || m.Hp > 0) { _zeroHp.Remove(m.Key); continue; }
            int n = _zeroHp[m.Key] = _zeroHp.GetValueOrDefault(m.Key) + 1; if (n != DeathFrames) continue; // confirmé sur plusieurs images
            var e = Mine.FirstOrDefault(e => e.MonKey == m.Key);
            // Chromatique, échange, second Pokémon d'une zone : il n'a pas de ligne au tableau, mais sa perte compte.
            if (e == null) { if (m.Key == 0) continue; e = Entry(EncounterEntry.Extra + m.Key.ToString("X8"), "Hors zone", m, EncounterOutcome.Dead); _known[m.Key] = e.SlotKey; }
            else if (e.Outcome is not (EncounterOutcome.Caught or EncounterOutcome.Boxed)) continue;
            Put(e with { Outcome = EncounterOutcome.Dead, Cause = null, Level = m.Level }, changed); notices.Add(new(NoticeLevel.Danger, $"{Name(e)} est tombé."));
        }
    }

    /// <summary>Soul Link : note quelles moitiés sont dans l'équipe ou au PC, pour que les paires restent ensemble.</summary>
    void Team(TrackerSnapshot s, List<EncounterEntry> changed)
    {
        if (!Soul || s.Battle != null || !s.InOverworld || s.Party.Count == 0) return;
        foreach (var e in Mine.Where(e => e.MonKey != 0 && e.Outcome is EncounterOutcome.Caught or EncounterOutcome.Boxed).ToArray())
        {
            bool here = s.Party.Any(m => m.Key == e.MonKey); if (e.InTeam == here) { _moved.Remove(e.SlotKey); continue; }
            int n = _moved[e.SlotKey] = _moved.GetValueOrDefault(e.SlotKey) + 1; if (n < MoveFrames) continue;   // le temps de réorganiser le PC
            _moved.Remove(e.SlotKey); Put(e with { InTeam = here }, changed);
        }
    }

    /// <summary>Sans vies, un joueur est éliminé quand tous ses Pokémon sont tombés ; un Pokémon reçu d'un ami le ramène.</summary>
    void Standing(TrackerSnapshot s, List<EncounterEntry> changed)
    {
        if (Rules.Lives > 0 || !Began(s) || s.Party.Count == 0) return;
        bool dead(PartyMon m) => Mine.Any(e => e.MonKey == m.Key && e.Outcome == EncounterOutcome.Dead);
        bool wiped = Mine.Any(e => e.Outcome == EncounterOutcome.Dead && e.SlotKey != EncounterEntry.Run) && !Mine.Any(e => e.SlotKey != EncounterEntry.Run && e.Outcome is EncounterOutcome.Caught or EncounterOutcome.Boxed)
            && !s.Party.Any(m => !m.Egg && m.Hp > 0 && !dead(m));
        _wiped = wiped ? _wiped + 1 : 0; bool isOut = _entries.GetValueOrDefault((LocalPlayerId, EncounterEntry.Run))?.Outcome == EncounterOutcome.Dead;
        if (wiped ? !isOut && _wiped >= DeathFrames : isOut) Put(new(LocalPlayerId, EncounterEntry.Run, "Course", 0, 0, "", "", [], 0, wiped ? EncounterOutcome.Dead : EncounterOutcome.Caught, 0), changed);
    }

    // ---- Limite de niveau, duels, vies ------------------------------------------------------------------

    public void Meet(string playerId, string name, int badges)
    {
        if (string.IsNullOrEmpty(playerId) || playerId == LocalPlayerId) return;
        _friends[playerId] = new(name, badges >= 0 ? badges : _friends.GetValueOrDefault(playerId)?.Badges ?? -1, _now());
    }
    public string? NameOf(string playerId) => _friends.GetValueOrDefault(playerId)?.Name;
    string Who(string playerId) => NameOf(playerId) ?? "Un partenaire";
    IEnumerable<int> FriendBadges => _friends.Values.Where(f => f.Badges >= 0 && _now() - f.Seen < AwayMs).Select(f => f.Badges);

    /// <summary>La limite suit le joueur le moins avancé : personne ne prend d'avance sur le groupe.</summary>
    int Cap => LevelCapFor(_game, _badges);

    public int LevelCapFor(string game, int badges)
    {
        if (badges < 0 || Rules.LevelCaps is not { Length: > 0 } rule)
            return 0;
        if (SharedLevelCap)
        {
            long now = _now();
            foreach (var friend in _friends.Values)
                if (friend.Badges >= 0 && now - friend.Seen < AwayMs)
                    badges = Math.Min(badges, friend.Badges);
        }
        return LevelCaps.For(rule, game, badges);
    }

    void Caps(TrackerSnapshot s, List<ChallengeNotice> notices)
    {
        if (Rules.LevelCaps == LevelCaps.Auto && !LevelCaps.Knows(_game) && _said.Add("cap:?")) notices.Add(new(NoticeLevel.Warning, "Limite de niveau inconnue pour ce jeu : l'hôte peut écrire la liste des niveaux dans les règles."));
        int cap = Cap; if (cap == 0) return;
        foreach (var m in s.Party)
        {
            if (m.Egg || m.Level < cap || !_said.Add($"cap:{cap}:{m.Key}:{m.Level > cap}")) continue; var n = Names.Mon(m.Nickname, m.SpeciesName, m.NationalDex);
            notices.Add(m.Level > cap ? new(NoticeLevel.Warning, $"{n} dépasse la limite (niveau {cap}) : laisse-le au PC jusqu'au prochain badge.") : new(NoticeLevel.Info, $"{n} a atteint la limite : niveau {cap}."));
        }
    }
    void Duels(List<ChallengeNotice> notices)
    {
        if (!Rules.GymDuels || !FriendBadges.Any()) return; int n = FriendBadges.Append(_badges).Min();
        if (n > 0 && _said.Add($"duel:{n}")) notices.Add(new(NoticeLevel.Good, $"Badge {n} pour tout le monde : c'est l'heure du duel, avec vos équipes du moment !"));
    }

    /// <summary>Un lien brisé ne compte qu'une fois, chez celui par qui il s'est brisé.</summary>
    int Own(string player, EncounterOutcome o) => _entries.Values.Count(e => e.PlayerId == player && e.SlotKey != EncounterEntry.Run && e.Outcome == o && (!Soul || e.Cause == null));
    int Falls(string player) => Own(player, EncounterOutcome.Dead);
    IEnumerable<string> Players => _entries.Keys.Select(k => k.Player).Append(LocalPlayerId).Distinct();
    int LivesLeft(string player) => Rules.Lives <= 0 ? -1 : Math.Max(0, Rules.Lives - (Rules.LivesFor == LivesScope.WholeTeam ? Players.Sum(Falls) : Falls(player)));
    bool IsOut(string player) => Rules.Lives > 0 ? LivesLeft(player) == 0 : _entries.GetValueOrDefault((player, EncounterEntry.Run))?.Outcome == EncounterOutcome.Dead;
    public ChallengeStatus Status(string playerId) => new(Falls(playerId), LivesLeft(playerId), IsOut(playerId), Players.All(IsOut), Cap, Own(playerId, EncounterOutcome.Missed));

    void Announce(List<ChallengeNotice> notices)
    {
        int left = LivesLeft(LocalPlayerId); if (_livesSaid >= 0 && left < _livesSaid && left > 0) notices.Add(new(NoticeLevel.Warning, (Rules.LivesFor == LivesScope.WholeTeam ? "Vies de l'équipe : " : "Vies restantes : ") + left + ".")); _livesSaid = left;
        bool over = Players.All(IsOut);
        foreach (var p in Players.ToArray())
        {
            if (!IsOut(p)) { if (_said.Remove("out:" + p)) notices.Add(new(NoticeLevel.Good, p == LocalPlayerId ? "Te revoilà dans la course !" : $"{Who(p)} revient dans la course !")); }
            else if (_said.Add("out:" + p) && !over) notices.Add(new(NoticeLevel.Danger, p == LocalPlayerId ? Rules.Lives > 0 ? "Plus de vies : tu es éliminé, mais tes amis continuent." : "Tous tes Pokémon sont tombés. Un ami peut t'en donner un pour te ramener." : $"{Who(p)} est éliminé."));
        }
        if (!over) _said.Remove("over"); else if (_said.Add("over")) notices.Add(new(NoticeLevel.Danger, Rules.Lives > 0 ? "Plus de vies : la course est terminée." : "Tout le monde est tombé : la course est terminée."));
    }

    /// <summary>Applique à nos Pokémon ce qui est arrivé à leurs partenaires. Tous les joueurs sont liés entre eux.</summary>
    void Links(List<EncounterEntry> changed, List<ChallengeNotice> notices)
    {
        if (!Soul) return; Pairs(notices); Origins(changed);
        foreach (var e in Mine.Where(e => e.Outcome is EncounterOutcome.Caught or EncounterOutcome.Boxed).ToArray())
        {
            // Une correction faite à la main après coup l'emporte sur l'automatisme.
            var p = Partners(e.SlotKey).Where(x => e.EditedBy == null || x.UpdatedUtcMs > e.UpdatedUtcMs).ToArray();
            if (p.FirstOrDefault(x => x.Outcome == EncounterOutcome.Dead) is { } dead)
            { Put(e with { Outcome = EncounterOutcome.Dead, EditedBy = null, Cause = dead.Cause ?? dead.PlayerId }, changed); notices.Add(new(NoticeLevel.Danger, $"{Name(dead)} est tombé : {Name(e)}, son partenaire, tombe aussi.")); }
            else if (e.Outcome == EncounterOutcome.Caught && p.FirstOrDefault(x => x.Outcome == EncounterOutcome.Missed) is { } miss)
            { var by = miss.Cause ?? miss.PlayerId; Put(e with { Outcome = EncounterOutcome.Boxed, EditedBy = null, Cause = by }, changed); notices.Add(new(NoticeLevel.Warning, $"{Who(by)} a raté sa capture : {Name(e)} n'est pas jouable, laisse-le au PC.")); }
            else if (e.Outcome == EncounterOutcome.Caught && Rules.TypeClause != TypeClause.Off)
                foreach (var x in p.Where(x => x.Outcome == EncounterOutcome.Caught && Clash(e, x)))
                    if (_said.Add($"type:{e.SlotKey}:{e.Species}:{x.PlayerId}:{x.Species}")) notices.Add(new(NoticeLevel.Warning, $"{Name(e)} et {Name(x)} partagent un type : paire interdite."));
        }
    }
    /// <summary>Le joueur qui a raté en premier sur cette ligne, parmi les autres.</summary>
    string? MissedBy(string slot) => Partners(slot).Where(x => x.Outcome == EncounterOutcome.Missed && x.Cause == null).OrderBy(x => x.UpdatedUtcMs).ThenBy(x => x.PlayerId, StringComparer.Ordinal).FirstOrDefault()?.PlayerId;
    /// <summary>Deux pertes ou deux ratés sur la même ligne avant de s'être parlé, ou un tableau d'une ancienne version : le plus ancien garde le sien, l'autre le note comme venant de lui.</summary>
    void Origins(List<EncounterEntry> changed)
    {
        foreach (var e in Mine.Where(e => e.Cause == null && e.Outcome is EncounterOutcome.Dead or EncounterOutcome.Missed).ToArray())
            if (Partners(e.SlotKey).Where(x => x.Outcome == e.Outcome && x.Cause == null && (x.UpdatedUtcMs, x.PlayerId).CompareTo((e.UpdatedUtcMs, e.PlayerId)) < 0).MinBy(x => (x.UpdatedUtcMs, x.PlayerId)) is { } first)
                Put(e with { Cause = first.PlayerId }, changed);
    }
    /// <summary>Une moitié au PC, l'autre dans l'équipe : on le signale une fois à chacun, jusqu'à ce que la paire soit réunie.</summary>
    void Pairs(List<ChallengeNotice> notices)
    {
        foreach (var e in Mine.Where(e => e.Outcome == EncounterOutcome.Caught && e.InTeam != null).ToArray())
            foreach (var x in Partners(e.SlotKey))
            {
                var k = (e.SlotKey, x.PlayerId); if (x.Outcome != EncounterOutcome.Caught || x.InTeam is not { } there || there == e.InTeam) { _apart.Remove(k); continue; }
                if (_apart.TryGetValue(k, out var was) && was == there) continue; _apart[k] = there;
                notices.Add(new(NoticeLevel.Warning, there ? $"{Who(x.PlayerId)} a {Name(x)} dans son équipe : sors {Name(e)} du PC pour garder la paire." : $"{Name(x)}, chez {Who(x.PlayerId)}, est au PC : ranges-y aussi {Name(e)}."));
            }
    }
    bool Clash(EncounterEntry a, EncounterEntry b) => a.Types.Length > 0 && b.Types.Length > 0 && (Rules.TypeClause == TypeClause.NoSharedPrimary ? a.Types[0] == b.Types[0] : a.Types.Intersect(b.Types).Any());

    public IReadOnlyList<uint> PendingFaints(TrackerSnapshot s)
    {
        if (!Running || !Rules.EnforceDeaths || !s.SaveLoaded || s.Battle is { Result: BattleResult.None }) return [];
        var mine = Mine.Where(e => e.MonKey != 0).ToArray();
        return s.Party.Where(m => m.Hp > 0 && !m.Egg && mine.Any(e => e.MonKey == m.Key && (e.Outcome == EncounterOutcome.Dead || Partners(e.SlotKey).Any(x => x.Outcome == EncounterOutcome.Dead && (e.EditedBy == null || x.UpdatedUtcMs > e.UpdatedUtcMs))))).Select(m => m.Key).ToArray();
    }

    // ---- Autres joueurs -------------------------------------------------------------------------------------

    public void Merge(IEnumerable<EncounterEntry> remote, List<ChallengeNotice> notices)
    {
        foreach (var r in remote)
        {
            if (r == null || string.IsNullOrEmpty(r.PlayerId) || string.IsNullOrEmpty(r.SlotKey)) continue;
            var n = Clean(r); var k = (n.PlayerId, n.SlotKey); _entries.TryGetValue(k, out var old);
            if (old != null && !Wins(n, old)) continue;
            _entries[k] = n; if (n.PlayerId == LocalPlayerId) { AdoptOwn(n); continue; }
            if (!Running || !Soul || old?.Outcome == n.Outcome || !Zone(n.SlotKey)) continue;
            if (n.Outcome == EncounterOutcome.Caught) notices.Add(new(NoticeLevel.Info, $"{Who(n.PlayerId)} a capturé {Names.Species(n.SpeciesName)} ({Names.Place(n.SlotName)})."));
            else if (n.Outcome == EncounterOutcome.Missed && n.Cause == null && !HasMine(n.SlotKey)) notices.Add(new(NoticeLevel.Warning, $"{Who(n.PlayerId)} a raté sa capture ({Names.Place(n.SlotName)})."));
        }
    }
    void AdoptOwn(EncounterEntry e)
    {
        if (e.MonKey != 0) _known[e.MonKey] = e.SlotKey;
        if (e.SlotKey.StartsWith("route:", StringComparison.Ordinal) && int.TryParse(e.SlotKey.AsSpan(6), out int z)) _zones[z] = e.SlotKey;
        if (_fight == e.SlotKey && e.Outcome != EncounterOutcome.Pending) _fight = null;
    }
    static EncounterEntry Clean(EncounterEntry e) => e with { SlotName = e.SlotName ?? "", SpeciesName = e.SpeciesName ?? "", Nickname = e.Nickname ?? "", Types = e.Types ?? [] };

    /// <summary>La plus récente gagne ; à égalité, un ordre total sur le contenu : tous les joueurs arrivent au même tableau quel que soit l'ordre d'arrivée.</summary>
    static bool Wins(EncounterEntry a, EncounterEntry b) => a.UpdatedUtcMs != b.UpdatedUtcMs ? a.UpdatedUtcMs > b.UpdatedUtcMs : string.CompareOrdinal(JsonSerializer.Serialize(a, Json), JsonSerializer.Serialize(b, Json)) > 0;

    public void Edit(EncounterEntry entry, string editedBy, List<EncounterEntry> changed) { var n = Clean(entry); if (_entries.TryGetValue((n.PlayerId, n.SlotKey), out var was) && was.Outcome != n.Outcome) n = n with { Cause = null }; Put(n with { EditedBy = editedBy }, changed); if (entry.PlayerId == LocalPlayerId) AdoptOwn(entry); }

    /// <summary>Types dans l'ordre des jeux, pour choisir le thème d'un défi.</summary>
    public static IReadOnlyList<string> TypeNames { get; } = [.. Enumerable.Range(0, 18).Select(GameData.Type)];

    // ---- Outils ------------------------------------------------------------------------------------------------

    void Put(EncounterEntry e, List<EncounterEntry> changed)
    {
        long prev = _entries.TryGetValue((e.PlayerId, e.SlotKey), out var o) ? o.UpdatedUtcMs : 0;
        e = e with { UpdatedUtcMs = Math.Max(_now(), prev + 1) }; _entries[(e.PlayerId, e.SlotKey)] = e; // toujours après la version connue, même si une horloge avance
        changed.RemoveAll(c => c.PlayerId == e.PlayerId && c.SlotKey == e.SlotKey); changed.Add(e);
    }
    EncounterEntry Entry(string slot, string name, PartyMon m, EncounterOutcome o) => new(LocalPlayerId, slot, name, m.Key, Id(m), m.SpeciesName, m.Nickname, m.Types, m.Level, o, 0);
    bool HasMine(string slot) => _entries.ContainsKey((LocalPlayerId, slot));
    string SlotFor(int zone) => Rules.LinkBy == LinkBy.Route ? $"route:{zone}" : $"order:{1 + Mine.Count(e => e.SlotKey.StartsWith("order:", StringComparison.Ordinal))}";
    static ushort Id(PartyMon m) => m.NationalDex != 0 ? m.NationalDex : m.Species;
    static string Name(EncounterEntry e) => Names.Mon(e.Nickname, e.SpeciesName, e.Species);
    /// <summary>Lignée d'évolution ; une espèce inconnue (hack) n'est le doublon que d'elle-même.</summary>
    static string Line(PartyMon m) => m.NationalDex != 0 ? $"#{GameData.LineRoot(m.NationalDex)}" : m.SpeciesName;
    static string Line(EncounterEntry e) => GameData.Species(e.Species) == e.SpeciesName && e.SpeciesName.Length > 0 ? $"#{GameData.LineRoot(e.Species)}" : e.SpeciesName;

    sealed record State(int Version, string Player, ChallengeRules Rules, bool Running, EncounterEntry[] Entries, Dictionary<uint, string> Known, Dictionary<int, string> Zones, string[] Said, bool Baseline, bool Balls, string? Fight, uint FightKey, Dictionary<string, Friend>? Friends = null);
    public string Save() => JsonSerializer.Serialize(new State(1, LocalPlayerId, Rules, Running, [.. Entries], _known, _zones, [.. _said], _baseline, _ballsSeen, _fight, _fightKey, _friends), Json);
    public void Load(string json)
    {
        var s = JsonSerializer.Deserialize<State>(json, Json) ?? throw new JsonException("Sauvegarde de défi vide."); // un fichier abîmé lève une erreur sans toucher au défi en cours
        if (s.Player == null || s.Rules == null || s.Entries == null) throw new JsonException("Sauvegarde de défi incomplète.");
        Clear(); LocalPlayerId = s.Player; Rules = s.Rules; Running = s.Running; _baseline = s.Baseline; _ballsSeen = s.Balls;
        foreach (var e in s.Entries) _entries[(e.PlayerId, e.SlotKey)] = Clean(e);
        foreach (var (k, v) in s.Known ?? []) _known[k] = v; foreach (var (k, v) in s.Zones ?? []) _zones[k] = v; _said.UnionWith(s.Said ?? []); foreach (var (k, v) in s.Friends ?? []) if (v != null) _friends[k] = v;
        if (s.Fight != null && _entries.ContainsKey((LocalPlayerId, s.Fight))) { _fight = s.Fight; _fightKey = s.FightKey; }
    }
}
