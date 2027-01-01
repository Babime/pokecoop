using System.IO;
using System.Net;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Storage;
using PokeCoop.Pokemon;
using PokeCoop.Pokemon.Categories;
using PokeCoop.Pokemon.Duo;
using PokeCoop.Pokemon.Experience;
using PokeCoop.Pokemon.Gba;
using PokeCoop.Pokemon.Jeux;
using PokeCoop.Pokemon.Voyage;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Services;

public sealed record HostRequest(string Name, RoomMode Mode, RoomAccess Listing, HostAccess Access, RandomizerPlan Plan, ChallengeRules Challenge,
    /// <summary>Course nouvelle ou reprise ; null : rien à retrouver la prochaine fois.</summary>
    RunEntry? Run = null, SpeedRule Speed = SpeedRule.Free, int TopSpeed = 4, int MultiXp = PlaySession.OwnShare, bool SameSpeed = false, bool MoveSplit = false);

/// <summary>Une partie en cours, seule ou en salon : le jeu, le réseau et le suivi, avec une seule fermeture pour tout.</summary>
public sealed class PlaySession : IAsyncDisposable
{
    public GameEntry Game { get; }
    public EmulatorHost Host { get; private set; } = null!;
    public CoopSession Coop { get; private set; } = null!;
    public PermanentRepel? Repel { get; private set; }
    public string? RepelReason { get; private set; }
    /// <summary>Pourquoi le joueur ne peut pas être déplacé dans cette partie (Rassemblement, Unstuck) ; null : il peut.</summary>
    public string? TravelReason { get; private set; }
    public RoomClient? Room { get; private set; }
    public RunEntry? Run { get; private set; }
    public AudioOut Audio { get; } = new();
    public string? Invite { get; private set; }
    public string? CableNote { get; private set; }
    public bool Online => Room != null;
    RelayServer? _relay; Tunnel? _tunnel; ChallengeEngine? _challenge; readonly DateTime _started = DateTime.Now; int[] _lastAuto = []; string _table = "";
    IGameExperience? _experience; volatile IMoveSplit? _split;
    /// <summary>Ce que PokeCoop sait faire de propre à ce jeu ; null pour les jeux sans fichier à eux.</summary>
    public GameSupport? Support { get; }
    volatile int _multiXp;
    volatile bool _experienceReady;
    bool _sharedExperienceOff, _levelCapRequested;
    PlaySession(GameEntry g) { Game = g; Support = GameSupports.For(g.Identity()); _multiXp = Gen3Experience.NormalizeShare(g.MultiXp); Audio.Volume = AppState.Settings.Volume; }

    public bool ExperienceSupported => _experienceReady && !_sharedExperienceOff;
    /// <summary>Valeur de l'hôte qui laisse chacun régler sa part.</summary>
    public const int OwnShare = -1;
    /// <summary>Part commune, ou null si chacun règle la sienne. La valeur vient du réseau : hors limites, elle est ignorée.</summary>
    public static int? CommonShare(int share) => Gen3Experience.ValidShare(share) ? share : null;
    /// <summary>Part fixée par l'hôte pour ce salon ou, hors ligne, pour ce monde.</summary>
    public int? CommonMultiXp => CommonShare(Room?.Info.MultiXp ?? Run?.MultiXp ?? OwnShare);
    public int MultiXp => CommonMultiXp ?? _multiXp;
    public string ExperienceUnavailable => _sharedExperienceOff
        ? "Le MultiXP et le blocage de l'XP sont indisponibles en partie partagée synchrone."
        : $"Disponible en solo et en monde partagé sur {Gen3Experience.Revision} et {Gen5Experience.Revision}, avec un moteur qui expose la mémoire du jeu.";
    /// <summary>Le jeu peut distinguer physique et spéciale attaque par attaque, dans cette partie.</summary>
    public bool SplitSupported => _split != null && !_sharedExperienceOff;
    /// <summary>Règle fixée par l'hôte pour ce salon ou, hors ligne, pour ce monde ; null : celle du jeu.</summary>
    public bool? CommonSplit => Room?.Info.MoveSplit ?? Run?.MoveSplit;
    public bool MoveSplit => SplitSupported && (CommonSplit ?? Game.MoveSplit);
    public void SetMoveSplit(bool on) { if (!SplitSupported) return; Game.MoveSplit = on; AppState.SaveLibrary(); }
    public string? LevelCapNotice => _levelCapRequested && !ExperienceSupported
        ? "Limite indicative pour ce jeu ou ce mode." : null;

    public void SetMultiXp(int share)
    {
        if (!ExperienceSupported || !Gen3Experience.ValidShare(share))
            return;
        Game.MultiXp = share;
        AppState.SaveLibrary();
        _multiXp = share;
    }

    // ---- Solo -----------------------------------------------------------------------------
    /// <summary>Seul, sur la partie du jeu ou dans une course : les règles et le tableau de la course restent les mêmes.</summary>
    public static async Task<PlaySession> Solo(GameEntry g, bool resume = true, RunEntry? run = null, IProgress<string>? status = null, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var s = new PlaySession(g) { Run = run };
        try { await Mixes.Ready(g, status, progress, ct); await s.Boot(false, RoomMode.SharedWorld, resume, false); s.Attach(null, run != null ? run.Rules : g.Challenge); return s; }
        catch { await s.DisposeAsync(); throw; }
    }

    // ---- Hôte -----------------------------------------------------------------------------
    public static async Task<PlaySession> Hosted(GameEntry g, GameEntry original, HostRequest r, IProgress<string> status, IProgress<double> progress, CancellationToken ct)
    {
        var s = new PlaySession(g) { Run = r.Run }; var set = AppState.Settings;
        try
        {
            Uri local; Uri shared; string? key = null;
            if (r.Access == HostAccess.Relay) { local = shared = RelayUri(set.RelayUrl); key = RelayKey(set.RelayUrl); }
            else
            {
                s._relay = r.Access == HostAccess.Local ? Listen() : new RelayServer(IPAddress.Loopback, 0, true);
                local = new($"ws://127.0.0.1:{s._relay.Port}/ws"); shared = new($"ws://{PokeCoop.Core.Net.Invite.LocalAddress()}:{s._relay.Port}/ws");
                if (r.Access == HostAccess.Internet)
                {
                    if (!Tunnel.IsInstalled(AppState.ComponentsDir)) { status.Report("Téléchargement du module de connexion…"); await Tunnel.InstallAsync(AppState.ComponentsDir, progress, ct); }
                    s._tunnel = await Tunnel.StartAsync(AppState.ComponentsDir, s._relay.Port, status, ct); shared = s._tunnel.PublicUri;
                }
            }
            await Mixes.Ready(g, status, progress, ct); status.Report("Démarrage du jeu…");
            await s.Boot(true, r.Mode, true, false);
            var info = new RoomInfo(r.Name, r.Mode, r.Listing, original.Title, original.GameCode, original.Sha1, original.System.ToString(), r.Plan, r.Challenge, RunId: r.Run?.Id ?? "", OwnSave: r.Run is { OwnSave: true }, Speed: r.Speed, TopSpeed: r.TopSpeed, MultiXp: r.MultiXp, AppVersion: Updates.Current, Seats: Seats.Open(set.PlayerId, r.Run?.Seats), SameSpeed: r.SameSpeed, MoveSplit: r.MoveSplit);
            status.Report("Ouverture du salon…");
            s.Room = await RoomClient.CreateAsync(local, info, set.PlayerId, set.PlayerName, ct, key);
            s.Invite = new Invite(shared, s.Room.Room).ToString(); s.Attach(s.Room, r.Challenge); s.KeepRun(); return s;
        }
        catch { await s.DisposeAsync(); throw; }
    }
    static RelayServer Listen() { try { return new RelayServer(IPAddress.Any, 41800, true); } catch (System.Net.Sockets.SocketException) { return new RelayServer(IPAddress.Any, 0, true); } }
    /// <summary>« adresse#clé » : la clé permet de créer un salon, elle n'est jamais affichée ni mise dans le code d'invitation.</summary>
    public static string? RelayKey(string text) => text.Split('#', 2) is [_, var k] && k.Trim() is { Length: > 0 } key ? key : null;
    public static string RelayName(string text) => text.Split('#')[0].Trim();
    public static Uri RelayUri(string text)
    {
        var t = RelayName(text).TrimEnd('/'); if (t == "") throw new RoomException("Indique d'abord l'adresse du relais dans Réglages.");
        if (!t.Contains("://")) t = (t.Contains(':') || t.StartsWith("localhost") ? "ws://" : "wss://") + t;
        t = t.Replace("https://", "wss://").Replace("http://", "ws://"); if (!t.EndsWith("/ws")) t += "/ws";
        return Uri.TryCreate(t, UriKind.Absolute, out var u) ? u : throw new RoomException("L'adresse du relais n'est pas valable.");
    }

    // ---- Invité ---------------------------------------------------------------------------
    public static async Task<PlaySession> Joined(Invite invite, RoomInfo info, GameEntry g, IProgress<string> status, CancellationToken ct)
    {
        var s = new PlaySession(g) { Run = RunOf(g, info) }; var set = AppState.Settings;
        try
        {
            status.Report("Démarrage du jeu…");
            // Partie partagée : la sauvegarde de l'hôte est rangée à part, celle du joueur n'est jamais touchée.
            await s.Boot(true, info.Mode, info.Mode == RoomMode.SharedWorld, info.Mode == RoomMode.SharedGame);
            status.Report("Entrée dans le salon…");
            s.Room = await RoomClient.JoinAsync(invite.Relay, invite.Room, set.PlayerId, set.PlayerName, ct, set.Secret);
            s.Invite = invite.ToString(); s.Attach(s.Room, s.Room.Info.Challenge); s.KeepRun(); return s;
        }
        catch { await s.DisposeAsync(); throw; }
    }

    /// <summary>La course du salon chez ce joueur : celle qu'il a déjà, ou une nouvelle. Null si le salon n'en a pas.</summary>
    public static RunEntry? RunOf(GameEntry g, RoomInfo info)
    {
        if (info.Mode != RoomMode.SharedWorld || !RunEntry.ValidId(info.RunId)) return null;
        // Une course ne change pas de sauvegarde en route, même si l'hôte annonce autre chose.
        if (g.Runs.FirstOrDefault(r => r.Id == info.RunId) is { } known) { known.Rules = info.Challenge; known.Speed = info.Speed; known.TopSpeed = info.TopSpeed; known.MultiXp = info.MultiXp; known.SameSpeed = info.SameSpeed; known.MoveSplit = info.MoveSplit; return known; }
        return new() { Id = info.RunId, Name = Wire.CleanName(info.Name, 40, "Course"), Rules = info.Challenge, OwnSave = info.OwnSave, Plan = info.Randomizer, Speed = info.Speed, TopSpeed = info.TopSpeed, MultiXp = info.MultiXp, SameSpeed = info.SameSpeed, MoveSplit = info.MoveSplit };
    }
    void KeepRun()
    {
        if (Run == null) return; Run.LastPlayed = DateTime.Now; Run.HostName = Room?.Members.FirstOrDefault(m => m.Id == Room.Host)?.Name ?? Run.HostName;
        if (!Game.Runs.Contains(Run)) Game.Runs.Add(Run); AppState.SaveLibrary();
    }

    /// <summary>La copie du jeu avec les programmes de PokeCoop, et ce qui règle son expérience. La fiche du jeu pose la même question pour dire ce qui marche.</summary>
    internal static byte[]? PrepareRom(GameSupport? support, string code, byte[] rom, bool active, out IGameExperience? experience)
    {
        if (support != null) return support.Prepare(rom, active, out experience);
        var patched = EmeraldRom.Prepare(rom, active, out experience); experience ??= Gen5Experience.Create(code); return patched;
    }

    async Task Boot(bool online, RoomMode mode, bool resume, bool guestCopy)
    {
        if (Game.Missing) throw new FileNotFoundException(Game.Randomized ? $"Pour refaire « {Game.Title} », il faut la ROM d'origine. Ajoute-la de nouveau." : $"La ROM de « {Game.Title} » n'est plus à sa place. Ajoute-la de nouveau.");
        var core = AppState.CoreFor(Game, online, mode); var path = AppState.CorePath(core);
        if (!File.Exists(path)) throw new FileNotFoundException($"Le moteur {core.DisplayName} manque dans le dossier « moteurs ». Réinstalle PokeCoop.");
        bool shared = online && mode == RoomMode.SharedGame; var dir = AppState.GameDir(Game);
        var saves = guestCopy ? new SaveStore(Path.Combine(dir, "Partie partagée")) : AppState.Saves(Game, Run);
        // Première entrée dans une course avec sa partie habituelle : une copie de secours d'abord.
        if (Run is { OwnSave: false } && !Game.Runs.Contains(Run)) saves.Backup();
        var cheats = shared ? null : Game.Cheats.Where(c => c.Enabled).Select(c => c.Code).ToList();
        _sharedExperienceOff = shared;
        byte[]? Prepare(byte[] rom)
        {
            var copy = PrepareRom(Support, Game.GameCode, rom, !shared, out var experience); _experience = experience; _split = MoveSplits.For(Support, copy); return copy;
        }
        Host = await Task.Run(() => new EmulatorHost(new(core, path, Game.RomPath, Game.System, saves, dir,
            resume && !guestCopy, null, cheats, Prepare,
            shared ? c => Support is { } own ? own.CanShareState(c) : !DuoMailbox.Present(c) || DuoMailbox.State(c) == DuoPhase.Free : null,
            BeforeFrame: c => { ApplyExperience(c); Coop?.BeforeFrame(c); }, StartPaused: true), Audio));
        Host.SteadyMusic = AppState.Settings.SteadyMusic;
        Host.Post(c => c.Rumble += s => { if (AppState.Settings.Rumble && Views.MainWindow.Accepts) Gamepad.Rumble(s); });
    }

    void Attach(RoomClient? room, ChallengeRules? rules)
    {
        IGameTracker? tracker = null;
        try { tracker = Host.Do(c => GameTrackers.Create(c, Game.Identity())).GetAwaiter().GetResult(); } catch (Exception e) { AppState.Log("[suivi] " + e.Message); }
        _levelCapRequested = rules is { Mode: not ChallengeMode.None, LevelCaps.Length: > 0 };
        if (rules is { Mode: not ChallengeMode.None } && tracker != null && room?.Info.Mode != RoomMode.SharedGame)
        {
            _challenge = Challenges.New(room != null);
            _table = Run != null ? Path.Combine(AppState.RunDir(Game, Run), "defi.json") : room == null ? ChallengeFile(Game) : Path.Combine(AppState.GameDir(Game), "defi-salon.json");
            // Un salon sans course (hôte plus ancien) repart d'un tableau vide ; sinon on reprend où on en était.
            bool again = (Run != null || room == null) && File.Exists(_table);
            if (again) try { _challenge.Load(File.ReadAllText(_table)); } catch (Exception e) { AppState.Log("[défi] " + e.Message); try { File.Copy(_table, _table + ".abime", true); } catch (IOException) { } }
            _challenge.Continue(AppState.Settings.PlayerId, rules);
        }
        string stateIdentity = Game.Sha1 + (_sharedExperienceOff ? _experience?.StateRevision : "");
        TravelReason = TravelGames.UnavailableReason(Game.Identity(), _sharedExperienceOff); ITravelGame? travel = null;
        if (TravelReason == null)
        {
            try { travel = TravelGames.Create(Game.Identity()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppState.Log("[déplacement] " + e.Message); }
            if (travel == null) TravelReason = "Indisponible : les cartes de ce jeu ne sont pas lisibles.";
        }
        Coop = new CoopSession(Host, room, tracker, _challenge, stateIdentity,
            room?.Info.Mode == RoomMode.SharedWorld ? DuoGame.Create(Game.Identity(), Host.Prepared) : null, travel) { GameTitle = Game.Title };
        ApplySharing();
        RepelReason = PermanentRepel.UnavailableReason(Game.Identity(), Host.Options.Core, room?.Info.Mode == RoomMode.SharedGame, Host.Options.Cheats is { Count: > 0 });
        if (RepelReason == null)
        {
            var repel = Repel = new PermanentRepel(Support);
            Host.SaveStateOverride = repel.CleanSaveState;
            Host.FrameDone += OnRepelFrame;
        }
        Host.Do(c => { ApplyExperience(c); return true; }).GetAwaiter().GetResult();
        Host.Paused = false;
    }

    void ApplyExperience(LibretroCore core)
    {
        _split?.Apply(core, MoveSplit);
        if (_experience is not { } experience)
            return;
        if (_sharedExperienceOff)
        {
            experience.Silence(core);
            return;
        }
        int cap = _challenge?.LevelCapFor(experience.GameName, experience.ReadBadges(core)) ?? 0;
        _experienceReady = experience.Apply(core, MultiXp, cap);
    }
    void OnRepelFrame(LibretroCore c, int[] _) => Repel?.Sync(c);
    public static string ChallengeFile(GameEntry g) => Path.Combine(AppState.GameDir(g), "defi.json");
    public void ApplySharing() { var s = AppState.Settings; Coop.Sharing = new(s.ShareParty, s.ShareScreen, s.ShareTrack, s.Look); }

    /// <summary>Temps de jeu de ce monde, séance en cours comprise.</summary>
    public TimeSpan PlayTime => TimeSpan.FromSeconds(new World(Game, Run).PlaySeconds) + (DateTime.Now - _started);

    /// <summary>Appelé une fois par seconde par l'écran de jeu.</summary>
    public void Tick()
    {
        Audio.Volume = AppState.Settings.Volume; Host.SteadyMusic = AppState.Settings.SteadyMusic; Coop?.Team?.Tick(); KeepSeats();
        Coop?.Balance();
        if (_challenge != null && DateTime.Now.Second % 5 == 0) SaveChallenge();
        if (Coop?.Link is not { Supported: true } link || Room == null) { CableNote = null; return; }
        var same = Coop.Peers.Where(p => p.Presence is { HasLink: true } pr && pr.CoreId == Host.Options.Core.Id).Select(p => p.Member.Id).ToArray();
        CableNote = link.Active ? $"Câble branché ({link.Group.Count} joueurs)" : same.Length == 0 ? "Câble : en attente d'un ami" : "Câble débranché";
        // Le câble se branche tout seul : l'hôte relie tout le monde dès que le compte est bon.
        if (!AppState.Settings.AutoCable || !Room.IsHost) return;
        var all = same.Append(Room.Me).Order().ToArray(); if (all.Length < 2 || all.Length > link.MaxPlayers || all.SequenceEqual(_lastAuto) && link.Active) return;
        if (all.SequenceEqual(_lastAuto) && !link.Active) return;   // débranché exprès
        _lastAuto = all; link.Connect([Room.Me, .. all.Where(i => i != Room.Me)]);
    }
    void KeepSeats() { if (Run is { } run && Seats.Clean(Room?.Info.Seats) is { Length: > 0 } seats && !seats.SequenceEqual(run.Seats)) { run.Seats = seats; AppState.SaveLibrary(); } }
    /// <summary>Les joueurs dans l'ordre constant du tableau.</summary>
    public string[] InOrder(IEnumerable<string> players) => Seats.Order(Room?.Info.Seats ?? Run?.Seats, players, Room?.Members ?? [], Room?.Host ?? 0);
    void SaveChallenge() { try { AtomicFile.WriteText(_table, _challenge!.Save()); } catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException) { AppState.Log("[défi] " + e.Message); } }

    public async ValueTask DisposeAsync()
    {
        if (Run != null && Host != null)
        {
            Run.LastPlayed = DateTime.Now; Run.PlaySeconds += (DateTime.Now - _started).TotalSeconds; if (Room is { } room) { Run.MultiXp = room.Info.MultiXp; Run.MoveSplit = room.Info.MoveSplit; } if (Room is { IsHost: true } h) { Run.Speed = h.Info.Speed; Run.TopSpeed = h.Info.TopSpeed; Run.SameSpeed = h.Info.SameSpeed; }
            if (Coop?.Snapshot is { SaveLoaded: true } rs) { Run.LastPlace = rs.Position?.ZoneName ?? Run.LastPlace; Run.Badges = rs.Badges; Run.Party = [.. rs.Party]; }
            try { if (_challenge?.Status(AppState.Settings.PlayerId) is { } st) { Run.Falls = st.Falls; Run.Over = st.Over; } } catch (InvalidOperationException e) { AppState.Log("[défi] " + e.Message); }
        }
        // Un monde à part a sa propre fiche : il ne touche pas à celle de la partie habituelle.
        if (Run is not { OwnSave: true } && Coop?.Snapshot is { SaveLoaded: true } s) { Game.LastPlace = s.Position?.ZoneName ?? Game.LastPlace; Game.Badges = s.Badges; Game.Party = [.. s.Party]; }
        if (_challenge != null) SaveChallenge();
        if (Host != null) { if (Run is not { OwnSave: true }) { Game.PlaySeconds += (DateTime.Now - _started).TotalSeconds; Game.LastPlayed = DateTime.Now; } AppState.SaveLibrary(); }
        Coop?.Dispose(); if (Host != null) Host.FrameDone -= OnRepelFrame; await Task.Delay(Room != null ? 120 : 0);
        if (Host != null) await Task.Run(Host.Dispose);
        if (Room != null) await Room.DisposeAsync(); if (_relay != null) await _relay.DisposeAsync(); if (_tunnel != null) await _tunnel.DisposeAsync();
        Audio.Dispose(); Gamepad.Rumble(0);
    }

    // ---- Randomizer -------------------------------------------------------------------------
    public static RandomizerService Randomizer => new(Path.Combine(AppState.ComponentsDir, "Randomizer"));

    /// <summary>Le mélangeur, téléchargé la première fois.</summary>
    internal static async Task<RandomizerService> Tool(IProgress<string>? status, IProgress<double>? progress, CancellationToken ct)
    {
        var tool = Randomizer; if (!tool.IsInstalled) { status?.Report("Téléchargement du randomizer (41 Mo, une seule fois)…"); await tool.InstallAsync(progress, ct); } return tool;
    }

    /// <summary>Trouve ou fabrique la version randomisée d'un jeu. Mêmes réglages et même graine : même ROM, sur tous les PC.</summary>
    public static async Task<GameEntry> Randomized(GameEntry original, RandomizerPlan plan, string? title, IProgress<string> status, IProgress<double> progress, CancellationToken ct)
    {
        var settings = plan.AllMons && plan.SettingsJson == "" ? null : RandomizerSettings.FromJson(plan.SettingsJson); var json = settings?.ToJson() ?? "";
        var known = AppState.Library.FirstOrDefault(g => g.BaseSha1 == original.Sha1 && g.Seed == plan.Seed && g.RandomizerJson == json && g.AllMons == plan.AllMons && !g.Missing); if (known != null) { await Mixes.Ready(known, status, progress, ct); return known; }
        if (original.Missing) throw new FileNotFoundException($"La ROM de « {original.Title} » n'est plus à sa place. Ajoute-la de nouveau.");
        if (plan.AllMons && AllMons.Problem(original) is { } why) throw new RandomizerException(why); Directory.CreateDirectory(AppState.RomsDir);
        var path = Path.Combine(AppState.RomsDir, $"{Safe(original.Title)} - {plan.Seed:X}-{Crc32.Of(System.Text.Encoding.UTF8.GetBytes(json)):x8}{(plan.AllMons ? "-tous" : "")}{Path.GetExtension(original.RomPath)}");
        RandomizeResult r; if (settings == null || plan.AllMons) r = await AllMons.Make(original, json, plan.Seed, path, status, progress, ct); else { var tool = await Tool(status, progress, ct); status.Report("Mélange du jeu…"); r = await tool.RunAsync(original.RomPath, path, settings, plan.Seed, status, ct); }
        var e = AppState.AddRom(r.OutputPath, title ?? original.Title + (json == "" ? " · tous les Pokémon" : " randomisé")); e.AllMons = plan.AllMons; e.BaseSha1 = original.Sha1; e.Seed = plan.Seed; e.RandomizerJson = json; e.MixTool = AllMons.ToolOf(plan.AllMons, json); e.System = original.System; if (e.GameCode == "") e.GameCode = original.GameCode;
        AppState.SaveLibrary(); return e;
    }
    public static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
}
