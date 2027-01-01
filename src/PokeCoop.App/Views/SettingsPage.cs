using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
namespace PokeCoop.App.Views;

/// <param name="tab">Onglet ouvert. En jeu, « Jeu » : la bibliothèque ne se change pas pendant une partie.</param>
public sealed class SettingsPage(string tab = "Bibliothèque") : Page
{
    public override string Menu => "reglages";
    public override string Hint => "Survole un réglage pour savoir ce qu'il change.";
    protected override object Place => _tab; string _tab = tab; string? _shownTab; ScrollViewer? _scroll;
    static readonly (string, string)[] Tabs = [("Bibliothèque", "dossier"), ("Jeu", "jouer"), ("Image", "ecran"), ("Son", "son"), ("Commandes", "manette"), ("Multijoueur", "coop"), ("Profil", "coeur"), ("À propos", "note")];
    public static readonly (PadButtons B, string Name)[] Pads = [(PadButtons.Up, "Haut"), (PadButtons.Down, "Bas"), (PadButtons.Left, "Gauche"), (PadButtons.Right, "Droite"), (PadButtons.A, "A"), (PadButtons.B, "B"), (PadButtons.X, "X (DS)"), (PadButtons.Y, "Y (DS)"), (PadButtons.L, "L"), (PadButtons.R, "R"), (PadButtons.Start, "Start"), (PadButtons.Select, "Select")];

    public override void Refresh()
    {
        var left = new StackPanel(); foreach (var (t, i) in Tabs) { if (t == "Bibliothèque" && MainWindow.Current.InGame) continue; var b = Ui.Btn(Ui.H(10, Ui.Icon(i, 2), Ui.T(t, 20)), () => { _tab = t; Refresh(); }, null, "Line").Name(t); if (t == _tab) b.Tag = "on"; left.Children.Add(b); }
        // Après un choix, la page reste où elle était.
        var at = _shownTab == _tab ? _scroll?.VerticalOffset ?? 0 : 0; _shownTab = _tab; _scroll = Ui.Scroll(Narrow(Tab(_tab))); _scroll.ScrollToVerticalOffset(at);
        Content = Ui.Panel("Réglages", "reglages", Ui.G("", "210,*", left.At(0, 0), new Border { Background = Ui.NavyDark, Padding = new(6), Margin = new(8, 0, 0, 0), Child = _scroll }.At(0, 1)));
    }
    /// <summary>Le réglage et sa valeur restent proches, même dans une grande fenêtre.</summary>
    static StackPanel Narrow(StackPanel o) { o.MaxWidth = 780; o.HorizontalAlignment = HorizontalAlignment.Left; o.MinWidth = 0; return o; }
    static void Save() => AppState.SaveSettings();
    StackPanel Tab(string t)
    {
        var o = new StackPanel(); var s = AppState.Settings; var w = MainWindow.Current; void Add(UIElement e) => o.Children.Add(e); void Text(string x) => Add(Ui.T(x, 17, Ui.Muted, true).M(12, 8, 12, 6));
        switch (t)
        {
            case "Bibliothèque":
                Text("Un dossier, une carte par jeu. PokeCoop le relit à chaque ouverture et dès qu'il change. Il n'y écrit rien, n'y déplace rien et n'y efface rien.");
                Add(Ui.Row("Dossier de ROM", () => s.RomFolder == "" ? "À choisir" : s.RomFolder.Length > 44 ? "…" + s.RomFolder[^43..] : s.RomFolder, async () => { if (await Library.ChooseFolder()) Refresh(); }, s.RomFolder == "" ? "Choisis le dossier où tu ranges tes ROM. Les jeux que tu as déjà gardent leurs parties." : $"{s.RomFolder}. Clique pour en choisir un autre."));
                if (s.RomFolder != "")
                {
                    Add(Ui.Row("Relire maintenant", () => RomFolder.State switch { FolderState.Reading => "Lecture… " + RomFolder.Progress, FolderState.Absent => "Dossier introuvable", _ => $"{RomFolder.Last.Found.Count} ROM" }, () => { RomFolder.Scan(); return Task.CompletedTask; }, "Utile seulement si un changement n'a pas été vu, par exemple sur un disque réseau."));
                    if (RomFolder.Last.Skipped.Count > 0) Add(Ui.Row("Fichiers laissés de côté", () => RomFolder.Last.Skipped.Count.ToString(), Library.ShowSkipped, "Ce que PokeCoop ne sait pas lancer, et pourquoi."));
                    Add(Ui.Row("Ne plus utiliser de dossier", () => "", async () => { if (await w.Ask("Ne plus utiliser de dossier ?", "Tes jeux restent dans la bibliothèque, là où ils sont. Les prochains seront à ajouter à la main.", "Ne plus l'utiliser", "Annuler") == 0) { RomFolder.Choose(""); Refresh(); } }, "Pour gérer tes jeux un par un."));
                }
                if (s.HiddenRoms.Count > 0) Add(Ui.Row("Jeux masqués", () => s.HiddenRoms.Count.ToString(), async () =>
                {
                    var k = await w.Pick("Jeux masqués", [.. s.HiddenRoms.Select(AppState.HiddenTitle)], -1, "Choisis un jeu à remettre dans ta bibliothèque, avec ses parties."); if (k < 0) return; s.HiddenRoms.RemoveAt(k); Save(); if (s.RomFolder != "") RomFolder.Scan(); Refresh();
                }, "Les jeux que tu as retirés alors qu'ils sont toujours dans ton dossier."));
                Add(Ui.Row("Ajouter une ROM rangée ailleurs", () => "", Library.Browse, "Un jeu hors de ton dossier : .gba, .gb, .gbc, .nds ou .zip."));
                Add(Ui.Row("Créer un jeu avec un patch", () => "", () => Library.Patch(null, null), ".ips, .bps, .ups ou .xdelta. Le jeu d'origine n'est pas modifié."));
                var (mixes, bytes) = Mixes.OnDisk(true); if (mixes > 0) Add(Ui.Row("Place prise par les jeux mélangés", () => $"{mixes} · {Mixes.Size(bytes)}", Library.Free, "PokeCoop garde une copie du jeu par mélange, et retire celles dont plus aucun monde ne se sert. Clique pour libérer toute la place.")); break;
            case "Jeu":
                Text("Ces réglages valent pour tous tes mondes. Les règles d'un monde, elles, sont fixées à sa création.");
                Add(Ui.Choice("Noms des Pokémon, types et lieux", [(false, "Français"), (true, "Anglais")], () => s.EnglishNames, v => { s.EnglishNames = PokeCoop.Pokemon.Names.English = v; Save(); }, "Dans PokeCoop seulement : le jeu garde sa langue. En combat, tes attaques portent toujours le nom que leur donne le jeu. Chaque joueur choisit pour lui."));
                Add(Ui.Choice("Vitesse de l'accéléré", new[] { 2.0, 3, 4, 5 }.Select(v => (v, $"×{v:0}")).ToList(), () => s.FastSpeed, v => { s.FastSpeed = v; Save(); }, "Espace ou R2 pour l'accéléré temporaire. F9 pour le garder, F10 pour revenir à ×1. En vitesse commune, l'hôte fixe la limite."));
                Add(Ui.Toggle("Chronomètre", () => s.ShowTimer, v => { s.ShowTimer = v; Save(); }, "Affiche le temps de jeu du monde dans un coin de l'écran."));
                Add(Ui.Toggle("Efficacité des attaques", () => s.ShowMatchup, v => { s.ShowMatchup = v; Save(); }, "En combat, montre l'effet de tes attaques sur l'adversaire : dans le menu des attaques du jeu quand PokeCoop le connaît, sinon à côté de l'image (GBA et DS)."));
                Text("Fiche de l'adversaire : seulement ce que tout le monde peut savoir de son espèce. Une information changée par le mélange du jeu reste cachée, et rien ne s'affiche si les types ont été modifiés.");
                Add(Ui.Toggle("Types de l'adversaire", () => s.FoeTypes, v => { s.FoeTypes = v; Save(); }));
                Add(Ui.Toggle("Ses faiblesses et résistances", () => s.FoeWeaknesses, v => { s.FoeWeaknesses = v; Save(); }, "D'après ses types. Les talents ne sont pas comptés."));
                Add(Ui.Toggle("Stats de base de son espèce", () => s.FoeStats, v => { s.FoeStats = v; Save(); }));
                Add(Ui.Toggle("Évolutions de son espèce", () => s.FoeEvolutions, v => { s.FoeEvolutions = v; Save(); }));
                Add(Ui.Toggle("Pause quand la fenêtre est cachée", () => s.PauseInBackground, v => { s.PauseInBackground = v; Save(); }, "En solo seulement."));
                Text("Ta progression s'enregistre toute seule : la reprise toutes les 30 secondes, et la sauvegarde du jeu dès que tu sauvegardes, avec 12 copies de secours par monde."); break;
            case "Commandes":
                Add(Ui.Row("Disposition toute prête", () => LayoutName(s), async () => { var k = await w.Pick("Disposition du clavier", [.. Layouts.Select(l => $"{l.Name} — {l.Text}")], Array.FindIndex(Layouts, l => l.Name == LayoutName(s)), "Change toutes les touches d'un coup. La manette ne bouge pas."); if (k < 0) return; s.ApplyKeys(Layouts[k].Keys); Save(); Refresh(); }, "Un point de départ : chaque touche reste modifiable en dessous."));
                Text(Gamepad.Connected ? "Manette détectée. Les deux colonnes marchent en même temps." : "Branche une manette Xbox, PlayStation ou USB : elle est reconnue toute seule.");
                void Line(PadButtons b, string name, bool rapid)
                {
                    var key = rapid ? s.RapidKeys.GetValueOrDefault(b) : s.KeyFor(b); PadButtons? pad = !rapid ? s.PadFor(b) : s.RapidPad.TryGetValue(b, out var r) ? r : null;
                    var k = Ui.Btn(key == null ? "Aucune" : KeyName(key), () => { }, $"Clavier : change la touche pour {name}.", size: 17); k.Width = 170; k.Click += async (_, _) => await BindKey(b, name, rapid);
                    var p = Ui.Btn(pad is { } x ? PadName(x) : "Aucun", () => { }, $"Manette : change le bouton pour {name}.", size: 17); p.Width = 170; p.Click += async (_, _) => await BindPad(b, name, rapid);
                    Add(Ui.G("", "*,Auto,Auto", Ui.T(name, 19).M(12).At(0, 0), k.M(3, 2, 3, 2).At(0, 1), p.M(3, 2, 3, 2).At(0, 2)));
                }
                foreach (var (b, name) in Pads) Line(b, name, false);
                Text("Auto-clic : tant que la touche est tenue, PokeCoop appuie en rafale. En jeu, elle ne sert plus qu'à cela.");
                foreach (var b in AppSettings.RapidButtons) Line(b, $"{b} en rafale", true);
                Add(Ui.Btn("Remettre par défaut", () => { s.ResetControls(); Save(); Refresh(); }));
                Text("En jeu : Échap menu · , et . vitesse · Espace accéléré temporaire · F9 accélérer · F10 revenir à ×1 · 1 à 0 émotes · T discuter · Tab panneau · F5 état rapide · F8 le recharger · F12 capture · F11 plein écran.");
                Text("Commande maintenue : F2 pour choisir un bouton du jeu, F3 pour le relâcher. Disponible aussi dans le menu de pause.");
                Text("À la manette, en jeu : un clic sur un stick ouvre le menu · R2 accéléré · L2 panneau. Dans les menus : A valide, B revient."); break;
            case "Image":
                Add(Ui.Toggle("Plein écran", () => s.Fullscreen, _ => w.ToggleFullscreen(), "Raccourci : F11."));
                Add(Ui.Toggle("Pixels parfaits", () => s.IntegerScale, v => { s.IntegerScale = v; Save(); }, "Agrandit par nombres entiers : image nette, avec parfois une bordure. Ignoré quand l'image deviendrait trop petite."));
                Add(Ui.Choice("Filtre", [(ScreenFilter.None, "Aucun"), (ScreenFilter.Scanlines, "Lignes de balayage"), (ScreenFilter.Crt, "Télé cathodique"), (ScreenFilter.Lcd, "Écran portable")], () => s.Filter, v => { s.Filter = v; Save(); }));
                Add(Ui.Choice("Écrans DS", [(DsLayout.Vertical, "L'un au-dessus de l'autre"), (DsLayout.Horizontal, "Côte à côte"), (DsLayout.BigTop, "Grand écran du haut"), (DsLayout.BigBottom, "Grand écran du bas")], () => s.DsLayout, v => { s.DsLayout = v; Save(); }));
                break;
            case "Son":
                Add(Ui.Choice("Volume du jeu", Enumerable.Range(0, 11).Select(i => (i / 10.0, i == 0 ? "Coupé" : i * 10 + " %")).ToList(), () => Math.Round(s.Volume, 1), v => { s.Volume = v; Save(); }));
                Add(Ui.Toggle("Musique à vitesse normale", () => s.SteadyMusic, v => { s.SteadyMusic = v; Save(); }, "La musique ne s'emballe plus quand tu accélères le jeu. Sur DS avec DeSmuME et sur GBA, sauf en partie partagée."));
                Add(Ui.Toggle("Sons des menus", () => s.MenuSounds, v => { s.MenuSounds = v; Save(); })); Add(Ui.Toggle("Vibrations de la manette", () => s.Rumble, v => { s.Rumble = v; Save(); })); break;
            case "Multijoueur":
                Add(Ui.Toggle("Montrer mon équipe", () => s.ShareParty, v => { s.ShareParty = v; Save(); }, "Les autres peuvent voir tes Pokémon."));
                Add(Ui.Toggle("Laisser regarder mon écran", () => s.ShareScreen, v => { s.ShareScreen = v; Save(); }, "Un ami peut suivre ta partie en direct. Tu vois qui regarde."));
                Add(Ui.Toggle("Laisser suivre ma position", () => s.ShareTrack, v => { s.ShareTrack = v; Save(); }, "Une flèche indique où tu es. Désactivé, on ne te voit que sur le même écran."));
                Add(Ui.Toggle("Noms au-dessus des joueurs", () => s.ShowNames, v => { s.ShowNames = v; Save(); }));
                Add(Ui.Toggle("Câble link automatique", () => s.AutoCable, v => { s.AutoCable = v; Save(); }, "L'hôte relie tout le monde dès que les consoles sont compatibles (4 joueurs au plus)."));
                Add(Ui.Row("Relais", () => s.RelayUrl == "" ? "Aucun" : PlaySession.RelayName(s.RelayUrl), async () => { var r = await w.Prompt("Adresse du relais", "Facultatif. " + CoopPage.RelayHelp, s.RelayUrl); if (r != null) { s.RelayUrl = r.Trim(); Save(); } }));
                if (s.TunnelConsent) Add(Ui.Row("Accès Internet par Cloudflare", () => "Accepté", () => { s.TunnelConsent = false; Save(); Refresh(); return Task.CompletedTask; }, "Un clic retire ton accord : PokeCoop redemandera avant d'ouvrir un accès.")); break;
            case "Profil":
                Add(Ui.Row("Nom", () => s.PlayerName, async () => { var n = await w.Prompt("Ton nom", "16 caractères au plus, visible par les autres joueurs.", s.PlayerName, max: 16); if (n != null) { s.PlayerName = Wire.CleanName(n, 16, s.PlayerName); Save(); w.UpdateWho(); } }));
                Text("Ton apparence chez les autres quand le personnage du jeu ne peut pas être lu."); var looks = new WrapPanel(); for (int k = 0; k < PixelArt.LookCount; k++) { int i = k; var b = Ui.Btn(Ui.Avatar(i, 4), () => { s.Look = i; Save(); w.UpdateWho(); Refresh(); }).Name($"Apparence {i + 1}"); if (i == s.Look) b.Tag = "on"; looks.Children.Add(b); } Add(looks); break;
            default:
                Text($"PokeCoop {Updates.Current} — logiciel libre sous licence GPL-3. Projet de fans, sans lien avec Nintendo, Game Freak, The Pokémon Company, LinkCable ou Platinum Together. Aucun jeu n'est fourni.");
                Add(Ui.Row("Mise à jour", () => "Rechercher", UpdateFlow.SearchNow, "PokeCoop cherche aussi tout seul à chaque lancement. Rien ne s'installe sans ton accord."));
                Text("Moteurs : " + string.Join(", ", CoreCatalog.All.Select(c => $"{c.DisplayName.Split(" (")[0]} ({c.License})")) + ". Banque : PKHeX.Core (GPL-3). Mélange : Universal Pokémon Randomizer FVX (GPL-3). Police : Jersey 15 (OFL). Pokémon de tous les jeux dans Noir 2 : Pokémon Boundless Black 2, de magickappy, avec son accord.");
                Add(Ui.Row("Dossier des données", () => "Ouvrir", () => { System.Diagnostics.Process.Start("explorer.exe", $"\"{AppState.DataDir}\""); return Task.CompletedTask; }, AppState.DataDir));
                foreach (var f in new[] { "LICENCE.txt", "LICENCES-TIERCES.txt" }) if (File.Exists(Path.Combine(AppState.AppDir, f))) Add(Ui.Row(f, () => "Lire", () => { System.Diagnostics.Process.Start("notepad.exe", $"\"{Path.Combine(AppState.AppDir, f)}\""); return Task.CompletedTask; })); break;
        }
        return o;
    }
    static readonly PadButtons[] Order = [PadButtons.Up, PadButtons.Down, PadButtons.Left, PadButtons.Right, PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y, PadButtons.L, PadButtons.R, PadButtons.Start, PadButtons.Select];
    static Dictionary<PadButtons, string> Lay(string keys) => Order.Zip(keys.Split(' ')).ToDictionary(p => p.First, p => p.Second);
    static readonly (string Name, string Text, Dictionary<PadButtons, string> Keys)[] Layouts =
    [
        ("PokeCoop", "Flèches pour marcher, boutons à gauche.", []),
        ("Main gauche", "ZQSD ou WASD pour marcher, boutons à droite.", Lay($"{(AppSettings.Azerty ? "Z S Q D" : "W S A D")} L K I J U O Return Back")),
        ("Pavé numérique", "Flèches pour marcher, boutons sur le pavé.", Lay("Up Down Left Right NumPad6 NumPad2 NumPad8 NumPad4 NumPad7 NumPad9 Return Back")),
    ];
    static string LayoutName(AppSettings s) => Layouts.FirstOrDefault(l => Order.All(b => s.KeyFor(b) == (l.Keys.TryGetValue(b, out var k) ? k : AppSettings.DefaultKeys[b]))).Name ?? "Personnalisée";
    static string KeyName(string k)
    {
        if (!Enum.TryParse<Key>(k, out var key)) return k;
        return key switch { Key.Up => "↑", Key.Down => "↓", Key.Left => "←", Key.Right => "→", Key.Return => "Entrée", Key.Back => "Retour arrière", Key.Space => "Espace", Key.LeftShift => "Maj gauche", Key.RightShift => "Maj droite", Key.LeftCtrl => "Ctrl gauche", Key.RightCtrl => "Ctrl droite", _ => key.ToString() };
    }
    /// <summary>Nom du bouton tel qu'il est écrit sur une manette Xbox ; ailleurs, sa place sur une console.</summary>
    static string PadName(PadButtons b) => b switch
    {
        PadButtons.Up or PadButtons.Down or PadButtons.Left or PadButtons.Right => Pads.First(x => x.B == b).Name,
        _ when !Gamepad.Xbox => "Bouton " + b,
        PadButtons.A => "Bouton B", PadButtons.B => "Bouton A", PadButtons.X => "Bouton Y", PadButtons.Y => "Bouton X",
        PadButtons.L => "LB", PadButtons.R => "RB", PadButtons.L2 => "LT", PadButtons.R2 => "RT", PadButtons.Start => "Menu", PadButtons.Select => "Affichage",
        _ => "Bouton " + b,
    };
    async Task BindKey(PadButtons b, string name, bool rapid)
    {
        var s = AppState.Settings; Key? got = null; bool clear = false;
        await MainWindow.Current.Sheet("Touche pour " + name, end =>
        {
            var t = Ui.Field("", null, null, 0); t.IsReadOnly = true; t.Height = 44; t.PreviewKeyDown += (_, e) => { e.Handled = true; if (e.Key != Key.Escape) got = e.Key == Key.System ? e.SystemKey : e.Key; end(); };
            return Ui.V(8, Ui.T("Appuie sur la touche à utiliser. Échap pour annuler.", 20), t, rapid && s.RapidKeys.ContainsKey(b) ? Ui.Btn("Retirer la touche", () => { clear = true; end(); }) : null);
        }, 560);
        if (got is { } k)
        {
            if (!rapid) s.BindKey(b, k.ToString());
            else { s.BindRapidKey(b, k.ToString()); Taken(Pads.FirstOrDefault(p => s.KeyFor(p.B) == k.ToString()).Name, KeyName(k.ToString())); }
        }
        else if (clear) s.BindRapidKey(b, null); else return;
        Save(); Refresh();
    }
    async Task BindPad(PadButtons b, string name, bool rapid)
    {
        if (!Gamepad.Connected) { MainWindow.Current.Toast("Branche d'abord une manette.", NoticeKind.Warn); return; }
        var s = AppState.Settings; var (got, clear) = await MainWindow.Current.CapturePad("Bouton pour " + name, rapid && s.RapidPad.ContainsKey(b));
        if (got is { } p)
        {
            if (!rapid) s.BindPad(b, p);
            else { s.BindRapidPad(b, p); Taken(Pads.FirstOrDefault(x => s.PadFor(x.B) == p).Name, PadName(p)); }
        }
        else if (clear) s.BindRapidPad(b, null); else return;
        Save(); Refresh();
    }
    static void Taken(string? game, string key) { if (game != null) MainWindow.Current.Toast($"{key} servait à « {game} ». En jeu, cette commande est maintenant réservée à l'auto-clic."); }
}
