using System.Windows;
using System.Windows.Controls;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Pokemon;
using PokeCoop.Randomizer;
namespace PokeCoop.App.Views;

public sealed class CoopPage : Page
{
    public override string Menu => "coop";
    public override string Hint => "Crée un salon et envoie le code, ou colle celui d'un ami. Jusqu'à 8 joueurs.";
    GameEntry? _game; string _name; RoomMode _mode = RoomMode.SharedWorld; HostAccess _access; RoomAccess _listing = RoomAccess.Invite; ChallengeRules _rules = new(); string _code = "";
    bool _mix, _all, _same = true, _own, _sameSpeed; bool? _split; RunEntry? _run; SpeedRule _speed = SpeedRule.Vote; int _top = 3, _multiXp = PlaySession.OwnShare; RandomizerEditor _ed = new(AppState.Settings.LastRandomizer); string _seed = Seeds.New().ToString();

    public CoopPage(GameEntry? g = null, RunEntry? run = null, RoomMode mode = RoomMode.SharedWorld)
    {
        _mode = mode; _game = g ?? (AppState.Library.Where(x => !x.Missing).OrderByDescending(x => x.LastActivity).FirstOrDefault() is { } l ? Mixes.Original(l) ?? l : null); _access = AppState.Settings.Access; _name = "Salon de " + AppState.Settings.PlayerName; Take(run);
        try { if (Invite.TryParse(AppState.Paste(), out var i)) _code = i.ToString(); } catch (System.Runtime.InteropServices.COMException) { }
    }
    /// <summary>Reprend une course : ses règles et sa sauvegarde ne changent plus.</summary>
    void Take(RunEntry? r) { _run = r; if (r == null) return; _mode = RoomMode.SharedWorld; _name = r.Name; _rules = r.Rules; _own = r.OwnSave; _speed = r.Speed; _top = r.TopSpeed; _sameSpeed = r.SameSpeed; _multiXp = r.MultiXp; _split = r.MoveSplit; }
    /// <summary>Catégories modernes : le choix fait ici, sinon celui du jeu.</summary>
    bool Split => _split ?? _game?.MoveSplit ?? false;
    async Task PickRun()
    {
        var l = Family().OrderByDescending(x => x.Run.LastPlayed).ToList(); var k = await MainWindow.Current.Pick("Quel monde ?", ["Nouveau", .. l.Select(x => $"{x.Run.Name} — {ChallengeEditor.Describe(x.Run.Rules)}{(x.Game.Randomized ? ", mélangé" : "")}{(x.Run.LastPlayed == default ? "" : $", {x.Run.LastPlayed:d MMMM}")}")], _run == null ? 0 : l.FindIndex(x => x.Run == _run) + 1, "Un monde repris garde son tableau, ses règles et sa sauvegarde.");
        if (k < 0) return; if (k == 0 && _run != null) { _rules = new(); _own = false; _name = "Salon de " + AppState.Settings.PlayerName; }
        _game = k == 0 ? Mixes.Original(_game!) ?? _game : l[k - 1].Game; Take(k == 0 ? null : l[k - 1].Run); Refresh();
    }
    /// <summary>Mondes du jeu choisi et de ses versions mélangées : le joueur ne voit qu'un seul jeu.</summary>
    IEnumerable<(GameEntry Game, RunEntry Run)> Family()
    {
        var root = _game == null ? null : Mixes.Original(_game) ?? _game; return root == null ? [] : AppState.Library.Where(g => g == root || g == _game || g.BaseSha1 == root.Sha1).Where(g => !g.Missing).SelectMany(g => g.Runs.Select(r => (g, r)));
    }
    bool All => _all && AllMons.Offered(_game);
    string? _preset;
    async Task PickPreset()
    {
        List<GamePreset> l = [.. AppState.Presets.List().Select(p => p.Preset), .. GameModels.All.Where(m => m.Name != GameModels.Mono)]; var k = await MainWindow.Current.Pick("Quel preset ?", [.. l.Select(p => $"{p.Name} — {(p.Text != "" ? p.Text : NewWorldPage.Brief(p))}")], -1, "Remplace le défi, le mélange et la vitesse ci-dessous."); if (k < 0) return;
        var x = l[k]; _preset = x.Name; _rules = x.Rules; _speed = x.Speed; _top = x.TopSpeed; _sameSpeed = x.SameSpeed; _mix = x.Mix != null; _all = x.AllMons; _same = x.SameMixForAll; if (x.Mix != null) _ed = new(x.Mix.ToJson()); _seed = (x.Seed ?? Seeds.New()).ToString(); Refresh();
        if ((_mix || _all) && _game is { Randomized: true }) MainWindow.Current.Toast("Ce jeu est déjà mélangé : son mélange est gardé. Choisis le jeu d'origine pour utiliser celui du preset.", NoticeKind.Warn);
    }
    public override void Refresh()
    {
        var w = MainWindow.Current; var s = AppState.Settings;
        // ---- Rejoindre
        var code = Ui.Field(_code, t => _code = t, "Le code reçu de l'hôte, par exemple « mot-mot-mot-mot/ABC123 ».", 200); code.FontSize = 21; code.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Return) try { await Join(_code); } catch (Exception x) { if (x is not OperationCanceledException) w.Toast(x.Message, NoticeKind.Bad); } };
        var join = Ui.Panel("Rejoindre un ami", "bulle", Ui.G("", "*,Auto,Auto", Ui.Hinted(code, "Colle ici le code reçu").M(4).At(0, 0), Ui.Btn("Rejoindre", () => Join(_code), "Entre dans le salon de ton ami.", "Main", "jouer", 22).At(0, 1), Ui.Btn("Salons publics", Public, "Liste des salons ouverts à tous sur ton relais.", "Card", "globe").At(0, 2)));
        // ---- Héberger
        var o = new StackPanel();
        o.Children.Add(Ui.Row("Jeu", () => _game?.Title ?? "Choisir…", async () => { if (await Library.PickGame("À quoi jouez-vous ?") is { } g) { if (_run != null && g != _game) { _run = null; _rules = new(); _own = false; } _game = g; Refresh(); } }, "Chaque joueur doit avoir sa propre copie de ce jeu. PokeCoop n'envoie jamais la ROM."));
        o.Children.Add(Ui.Choice("Façon de jouer", [(RoomMode.SharedWorld, "Monde partagé"), (RoomMode.SharedGame, "Partie partagée")], () => _mode, v => { _mode = v; if (v == RoomMode.SharedGame) _run = null; Dispatcher.BeginInvoke(Refresh); },
            _mode == RoomMode.SharedWorld ? "Monde partagé : chacun sa partie et sa sauvegarde. On se voit sur la carte, on échange et on combat par câble link." : "Partie partagée : une seule partie, tout le monde tient la manette. Marche avec toutes les ROM, même inconnues."));
        o.Children.Add(Ui.Choice("Accès", [(HostAccess.Internet, "Internet"), (HostAccess.Local, "Même réseau"), (HostAccess.Relay, "Mon relais")], () => _access, v => { _access = v; s.Access = v; AppState.SaveSettings(); Dispatcher.BeginInvoke(Refresh); },
            _access switch { HostAccess.Internet => "Internet : un accès chiffré temporaire passe par Cloudflare. Rien à régler sur ta box.", HostAccess.Local => "Même réseau : maison, Wi-Fi commun ou VPN. Le code contient l'adresse de ton PC.", _ => "Mon relais : une adresse fixe, prête tout de suite. Sur Cloudflare, il s'arrête tout seul avant 100 000 requêtes par jour. Permet aussi les salons publics." }));
        if (_access == HostAccess.Relay) { o.Children.Add(Ui.Row("Adresse du relais", () => s.RelayUrl == "" ? "À indiquer" : PlaySession.RelayName(s.RelayUrl), async () => { var t = await w.Prompt("Adresse du relais", RelayHelp, s.RelayUrl); if (t != null) { s.RelayUrl = t.Trim(); AppState.SaveSettings(); Refresh(); } })); if (s.RelayUrl != "") o.Children.Add(Ui.Row("Utilisé aujourd'hui", () => _usage, Usage, "Clique pour demander au relais. Le compteur repart à minuit UTC.")); o.Children.Add(Ui.Choice("Visibilité", [(RoomAccess.Invite, "Sur invitation"), (RoomAccess.Public, "Public")], () => _listing, v => _listing = v, "Un salon public apparaît dans la liste de ce relais.")); }
        o.Children.Add(Ui.Row("Nom du salon", () => _name, async () => { var t = await w.Prompt("Nom du salon", "", _name, max: 40); if (!string.IsNullOrWhiteSpace(t)) _name = t.Trim(); }));
        if (_run == null && _mode == RoomMode.SharedWorld) o.Children.Add(Ui.Row("Preset", () => _preset ?? "Aucun", PickPreset, "Applique en un clic une configuration enregistrée : défi, mélange et vitesse."));
        if (_mode == RoomMode.SharedWorld)
        {
            if (Family().Any()) o.Children.Add(Ui.Row("Monde", () => _run?.Name ?? "Nouveau", PickRun, "Reprends un monde commencé seul ou avec tes amis : le tableau et les règles sont gardés. N'importe lequel d'entre vous peut rouvrir le salon."));
            if (_run == null) o.Children.Add(Ui.Choice("Sauvegarde", [(false, "Ma partie habituelle"), (true, "Nouvelle partie à part")], () => _own, v => _own = v, "À part : tout le monde commence une partie neuve, réservée à ce monde. Vos sauvegardes habituelles ne bougent pas."));
            else o.Children.Add(Ui.Row("Sauvegarde", () => _own ? "Partie à part" : "Ma partie habituelle", Locked));
            o.Children.Add(Ui.Row("Défi", () => ChallengeEditor.Describe(_rules), async () => { if (_run != null) { await Locked(); return; } if (await ChallengeEditor.Edit(_rules, true) is { } r) _rules = r; }, "Nuzlocke, Soul Link, vies, limite de niveau… avec un tableau partagé par tout le salon."));
            o.Children.Add(Ui.Row("MultiXP", () => MultiXpSheet.Describe(_multiXp), async () => { if (await MultiXpSheet.Edit("MultiXP du salon", "Les Pokémon restés en réserve reçoivent une part de l'expérience. Le réglage vaut pour tous les joueurs.", _multiXp, true) is { } share) _multiXp = share; }, "Choisis la part pour tout le monde, ou laisse chacun la régler. Marche sur Noir 2 en anglais, Émeraude en français et Émeraude d'origine en anglais. Modifiable en jeu."));
            if (_game != null && PokeCoop.Pokemon.Categories.MoveSplits.Offered(_game.Identity())) o.Children.Add(Ui.Toggle(GameFeatures.SplitName, () => Split, v => _split = v, GameFeatures.SplitText + " La règle vaut pour tout le salon. Modifiable en jeu."));
        }
        o.Children.Add(Ui.Choice("Accéléré", Speeds, () => _speed, v => { _speed = v; Dispatcher.BeginInvoke(Refresh); }, _speed switch { SpeedRule.Vote => "Accélérer demande l'accord de tous. Revenir à la normale, jamais.", SpeedRule.Direct => "N'importe qui change la vitesse de tout le monde.", SpeedRule.Off => "Toujours à vitesse normale.", _ => _mode == RoomMode.SharedGame ? "L'hôte règle la vitesse." : "Chacun règle la sienne." }));
        if (_speed is SpeedRule.Vote or SpeedRule.Direct) o.Children.Add(Ui.Choice("Vitesse la plus haute", [(2, "×2"), (3, "×3"), (4, "×4")], () => _top, v => _top = v));
        if (_speed is SpeedRule.Vote or SpeedRule.Direct && _mode == RoomMode.SharedWorld) o.Children.Add(Ui.Toggle("Même vitesse pour tous", () => _sameSpeed, v => _sameSpeed = v, SameSpeedHelp));
        if (_run != null) { }
        else if (_game is { Randomized: true }) o.Children.Add(Ui.Row("Randomizer", () => $"Graine {_game.Seed:X}", () => { w.Toast("Ce jeu est déjà mélangé : chaque ami recevra les mêmes réglages et la même graine, et fabriquera la même version chez lui."); return Task.CompletedTask; }));
        else
        {
            if (AllMons.Offered(_game)) o.Children.Add(AllMons.Toggle(_game, () => _all, v => { _all = v; Dispatcher.BeginInvoke(Refresh); }));
            o.Children.Add(Ui.Toggle("Randomizer", () => _mix, v => { _mix = v; Dispatcher.BeginInvoke(Refresh); }, "Mélange le jeu pour tout le salon. Chaque PC fabrique sa version à partir de sa propre ROM."));
            if (_mix || All)
            {
                if (_mix) o.Children.Add(Ui.Row("Réglages du mélange", () => "Ouvrir", async () => { _ed.Generation = _game == null ? null : RomGeneration.Detect(Mixes.HeaderPath(_game)); await w.Sheet("Réglages du mélange", _ => new Border { Height = 460, Child = _ed.Build() }, 980); }, "Rencontres, starters, dresseurs, talents, objets…"));
                if (_mode == RoomMode.SharedWorld) o.Children.Add(Ui.Choice("Mélange", [(true, "Le même pour tous"), (false, "Différent par joueur")], () => _same, v => _same = v, "Le même : tout le monde trouve les mêmes Pokémon aux mêmes endroits."));
                o.Children.Add(Ui.Row("Graine", () => _seed, async () => { var t = await w.Prompt("Graine", "Un nombre ou un mot. La même graine redonne le même mélange.", _seed, max: 24); if (!string.IsNullOrWhiteSpace(t)) _seed = t.Trim(); }));
            }
        }
        if (_run == null && _mode == RoomMode.SharedWorld) o.Children.Add(Ui.Row("Garder ces réglages comme preset", () => "", () => PresetsPage.SaveAs(new() { Name = _name, Rules = _rules, Mix = _mix ? _ed.Settings.Clone() : null, AllMons = All, SameMixForAll = _same, Speed = _speed, TopSpeed = _top, SameSpeed = _sameSpeed }), "Pour rouvrir plus tard un salon pareil sans tout refaire."));
        // À droite : ce qu'on s'apprête à ouvrir, en clair.
        var art = _game == null ? null : Library.Poster(_game); if (art != null) art.Height = 150;
        var recap = Ui.V(8, art == null ? null : new Border { BorderBrush = Ui.Outline, BorderThickness = new(3), Child = art }, Ui.T(_run?.Name ?? _game?.Title ?? "Choisis d'abord un jeu", 23, wrap: true, maxLines: 2),
            Ui.T(_mode == RoomMode.SharedWorld ? "Chacun joue sa partie, avec sa sauvegarde, dans le même monde." : "Tout le monde joue la même partie et tient la manette.", 18, Ui.Muted, true), Ui.T("Tes amis te rejoignent avec un code. Chacun doit avoir ce jeu chez lui.", 18, Ui.Muted, true), (All || _game is { AllMons: true }) ? Ui.T($"{AllMons.Name} : chaque ami doit aussi avoir la ROM de Pokémon Boundless Black 2.", 18, Ui.Yellow, true) : null);
        var open = Ui.Btn("Ouvrir le salon", Host, "Lance le jeu et te donne le code à envoyer.", "Main", "coop", 25); open.IsEnabled = _game is { Missing: false };
        var host = Ui.Panel("Créer un salon", "coop", Ui.G("", "*,312", Ui.Scroll(o).At(0, 0), Ui.G("*,Auto", "", Ui.Scroll(recap).M(6, 4, 6).At(0), open.At(1)).M(10).At(0, 1)));
        Content = Ui.G("Auto,*", "", join.At(0), host.M(0, 12).At(1));
    }

    public static readonly (SpeedRule, string)[] Speeds = [(SpeedRule.Vote, "Au vote"), (SpeedRule.Direct, "Tout le monde décide"), (SpeedRule.Free, "Chacun la sienne"), (SpeedRule.Off, "Coupé")];
    public const string SameSpeedHelp = "En accéléré, le salon se cale sur le PC le plus lent : personne ne prend d'avance. Sinon, un PC qui ne tient pas la vitesse reste derrière.";
    static Task Locked() { MainWindow.Current.Toast("Un monde repris garde ses règles. Choisis un nouveau monde pour en changer."); return Task.CompletedTask; }
    public const string RelayHelp = "Par exemple relais.exemple.fr, ou 192.168.1.20:41800.\n\nPour un relais Cloudflare, colle l'adresse suivie de # et de la clé. Tes amis n'ont besoin que du code d'invitation.";
    string _usage = "Voir";
    async Task Usage()
    {
        var w = MainWindow.Current; var uri = PlaySession.RelayUri(AppState.Settings.RelayUrl);
        try { _usage = await w.Busy("Relais", (_, _, ct) => RoomClient.UsageAsync(uri, ct)) is { } u ? $"{u.Used:N0} / {u.Limit:N0} requêtes" : "Sans limite"; }
        catch (System.Net.Http.HttpRequestException) { w.Toast("Le relais ne répond pas.", NoticeKind.Bad); }
        Refresh();
    }
    static async Task<bool> NeedTools(bool tunnel, bool mix)
    {
        var w = MainWindow.Current; var s = AppState.Settings;
        if (tunnel && !s.TunnelConsent)
        {
            if (await w.Ask("Jouer par Internet", "Pour que tes amis te rejoignent sans toucher à ta box, PokeCoop ouvre un accès temporaire avec l'outil officiel de Cloudflare (cloudflared, environ 55 Mo, téléchargé une fois).\n\nLes échanges du salon passent par Cloudflare pendant la partie : positions, messages, noms. La ROM et tes fichiers ne sont pas envoyés. En partie partagée, l'état du jeu et la sauvegarde de cette partie sont envoyés aux joueurs.\n\nL'accès se ferme avec le salon.", "Continuer", "Annuler") != 0) return false;
            s.TunnelConsent = true; AppState.SaveSettings();
        }
        return !mix || PlaySession.Randomizer.IsInstalled || await w.Ask("Module à télécharger", "Ce salon est randomisé. PokeCoop va télécharger Universal Pokémon Randomizer FVX, un logiciel libre, depuis GitHub (41 Mo, une seule fois).", "Télécharger", "Annuler") == 0;
    }

    async Task Host()
    {
        var w = MainWindow.Current; if (_game == null) { w.Toast("Choisis d'abord un jeu.", NoticeKind.Warn); return; }
        var original = _game; GameEntry? ready = null; RandomizerPlan plan = RandomizerPlan.Off;
        if (_game.Randomized)
        {
            original = AppState.Library.FirstOrDefault(g => g.Sha1 == _game.BaseSha1); if (original == null) { await w.Ask("Jeu d'origine introuvable", "Pour partager ce mélange, ajoute aussi la ROM d'origine à ta bibliothèque.", "D'accord"); return; }
            plan = new(true, true, _game.Seed, _game.RandomizerJson!, _game.AllMons); ready = _game;
            if (_run != null) plan = _run.Plan;   // les amis doivent retrouver leur propre mélange
        }
        else if (_mix || All)
        {
            if (All && AllMons.Problem(_game) is { } why) { await w.Ask(AllMons.Name, why + "\n\nTu peux aussi couper cette option.", "D'accord"); Refresh(); return; }
            plan = new(true, _same || _mode == RoomMode.SharedGame, RandomizerPage.ParseSeed(_seed), _mix ? _ed.Settings.ToJson() : "", All); if (_mix) { AppState.Settings.LastRandomizer = plan.SettingsJson; AppState.SaveSettings(); }
        }
        if (!await NeedTools(_access == HostAccess.Internet, plan.Enabled && plan.SettingsJson != "" && (ready == null || Mixes.Absent(ready)))) return;
        var rules = _mode == RoomMode.SharedWorld ? _rules : new(); var run = _mode != RoomMode.SharedWorld ? null : _run ?? (_own || rules.Mode != ChallengeMode.None ? new RunEntry { Id = Guid.NewGuid().ToString("N"), Name = _name, Rules = rules, OwnSave = _own, Plan = plan } : null);
        int multiXp = _mode == RoomMode.SharedWorld ? _multiXp : PlaySession.OwnShare;
        bool split = _mode == RoomMode.SharedWorld && Split && PokeCoop.Pokemon.Categories.MoveSplits.Offered(_game.Identity());
        if (run != null) { run.Speed = _speed; run.TopSpeed = _top; run.SameSpeed = _sameSpeed; run.MultiXp = multiXp; run.MoveSplit = split; }
        var req = new HostRequest(_name, _mode, _access == HostAccess.Relay ? _listing : RoomAccess.Invite, _access, plan, rules, run, _speed, _top, multiXp, _sameSpeed, split);
        try
        {
            var ses = await w.Busy("Ouverture du salon", async (s, p, ct) => await PlaySession.Hosted(ready ?? (plan.Enabled ? await PlaySession.Randomized(original, Mine(plan), null, s, p, ct) : original), original, req, s, p, ct));
            w.StartPlay(ses); w.Play!.ShowInvite();
        }
        catch (RandomizerException e) { AppState.Log("[randomizer] " + e.Message + "\n" + e.Details); await w.Ask("Le mélange a échoué", e.Message, "D'accord"); }
    }
    public static RandomizerPlan Mine(RandomizerPlan p) => p.SameForEveryone ? p : p with { Seed = Seeds.ForPlayer(p.Seed, AppState.Settings.PlayerId) };

    public static async Task Join(string text)
    {
        var w = MainWindow.Current; if (!Invite.TryParse(text, out var inv)) { w.Toast("Ce code n'a pas la bonne forme. Copie-le en entier : adresse, barre oblique, puis 6 caractères.", NoticeKind.Warn); return; }
        var room = await w.Busy("Recherche du salon", (_, _, ct) => RoomClient.PeekAsync(inv.Relay, inv.Room, ct)); var info = room.Info;
        if (room.Players >= room.MaxPlayers) { w.Toast("Ce salon est complet.", NoticeKind.Warn); return; }
        if (!await UpdateFlow.JoinWith(info.AppVersion)) return;
        Enum.TryParse<GameSystem>(info.System, out var sys);
        var original = AppState.Library.FirstOrDefault(g => g.Sha1 == info.BaseRomSha1 && !g.Missing);
        while (original == null)
        {
            bool free = info.Mode == RoomMode.SharedWorld && !info.Randomizer.Enabled; var b = new List<string> { "Ajouter ma ROM" }; if (free) b.Add("Prendre un autre jeu"); b.Add("Annuler");
            var c = await w.Ask(info.Name, $"Ce salon joue à {info.GameTitle}. Il te faut le même fichier de jeu, à l'octet près{(info.Randomizer.Enabled ? $", en version d'origine : PokeCoop fera {(info.Randomizer.AllMons ? "la copie avec les Pokémon de tous les jeux" : "le mélange")}" : "")}.{(free ? " Tu peux aussi venir avec un autre jeu compatible, par exemple pour échanger entre deux versions." : "")}\n\nEmpreinte attendue : {info.BaseRomSha1[..Math.Min(12, info.BaseRomSha1.Length)].ToUpper()}", [.. b]);
            if (c == 0)
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "Choisir la ROM de " + info.GameTitle, Filter = "Jeux et archives|*.gba;*.gb;*.gbc;*.nds;*.zip|Tous les fichiers|*.*" }; if (d.ShowDialog(w) != true) continue;
                try { var g = await Task.Run(() => AppState.AddRom(d.FileName)); if (g.Sha1 == info.BaseRomSha1) original = g; else await w.Ask("Ce n'est pas la même ROM", $"{g.Title} est une autre version (région, révision ou patch différents). Demande à l'hôte quelle version il utilise.", "D'accord"); }
                catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException) { w.Toast(e.Message, NoticeKind.Bad); }
            }
            else if (free && c == 1) original = await Library.PickGame("Avec quel jeu viens-tu ?", g => sys == GameSystem.NintendoDS ? g.System == sys : g.System != GameSystem.NintendoDS);
            else return;
        }
        while (info.Randomizer is { Enabled: true, AllMons: true } && AllMons.Problem(original) is { } why)
        {
            if (await w.Ask(info.Name, $"Ce salon joue avec les Pokémon de tous les jeux et le type Fée.\n\n{why}", "Ajouter ma ROM", "Annuler") != 0) return;
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Choisir la ROM de Pokémon Boundless Black 2", Filter = "Jeux et archives|*.nds;*.zip|Tous les fichiers|*.*" }; if (d.ShowDialog(w) != true) continue;
            try { var g = await Task.Run(() => AppState.AddRom(d.FileName)); if (AllMons.Problem(original) != null) await w.Ask("Ce n'est pas la bonne ROM", $"{g.Title} est une autre version. Demande à l'hôte quel fichier il utilise.", "D'accord"); }
            catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException) { w.Toast(e.Message, NoticeKind.Bad); }
        }
        if (RunEntry.ValidId(info.RunId) && info.Mode == RoomMode.SharedWorld && !AppState.Library.Any(g => g.Runs.Any(r => r.Id == info.RunId))
            && await w.Ask(info.Name, (info.OwnSave ? "Ce monde a sa propre partie : tu commences une partie neuve, ta sauvegarde habituelle ne bouge pas." : "Ce monde se joue sur ta partie habituelle. PokeCoop en garde une copie de secours.") + "\n\n" + ChallengeEditor.Summary(info.Challenge) + (PlaySession.CommonShare(info.MultiXp) == null ? "" : $"\n\nMultiXP : {MultiXpSheet.Describe(info.MultiXp).ToLower()}."), "Rejoindre", "Annuler") != 0) return;
        if (!await NeedTools(false, info.Randomizer.Enabled && info.Randomizer.SettingsJson != "")) return;
        try
        {
            var ses = await w.Busy("Entrée dans le salon", async (s, p, ct) => await PlaySession.Joined(inv, info, info.Randomizer.Enabled ? await PlaySession.Randomized(original, Mine(info.Randomizer), null, s, p, ct) : original, s, ct));
            w.StartPlay(ses);
        }
        catch (RandomizerException e) { AppState.Log("[randomizer] " + e.Message + "\n" + e.Details); await w.Ask("Le mélange a échoué", e.Message, "D'accord"); }
    }

    static async Task Public()
    {
        var w = MainWindow.Current; var s = AppState.Settings;
        if (s.RelayUrl == "") { await w.Ask("Aucun relais", "Les salons publics passent par un relais dédié, hébergé par une communauté ou par toi. Indique son adresse dans Réglages, onglet Multijoueur.\n\nPour jouer entre amis, le code d'invitation suffit.", "D'accord"); return; }
        var uri = PlaySession.RelayUri(s.RelayUrl); IReadOnlyList<PublicRoom> l;
        try { l = await w.Busy("Salons publics", (_, _, ct) => RoomClient.ListAsync(uri, ct)); } catch (System.Net.Http.HttpRequestException) { w.Toast("Le relais ne répond pas.", NoticeKind.Bad); return; }
        if (l.Count == 0) { w.Toast("Aucun salon public pour le moment. Crée le tien !"); return; }
        var i = await w.Pick("Salons publics", l.Select(r => $"{r.Info.Name} — {r.Info.GameTitle}{(r.Info.Randomizer.AllMons ? ", Pokémon de tous les jeux" : r.Info.Randomizer.Enabled ? ", randomisé" : "")}{(r.Info.Challenge.Mode != ChallengeMode.None ? ", " + ChallengeEditor.Describe(r.Info.Challenge) : "")} ({r.Players}/{r.MaxPlayers})").ToList(), -1);
        if (i >= 0) await Join(new Invite(uri, l[i].Code).ToString());
    }
}
