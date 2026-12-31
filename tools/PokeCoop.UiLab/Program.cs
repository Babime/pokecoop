using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PokeCoop.App.Services;
using PokeCoop.App.Views;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;

// Banc d'essai de l'interface : ouvre la fenêtre hors de l'écran, joue un petit script et enregistre des images.
// PokeCoop.UiLab <dossier images> "add:rom;page:jeux;shot:nom;click:Texte;wait:ms;type:Texte;size:LxH;look:x"
sealed class FakeFeed(string version, string notes, bool fails) : IUpdateFeed
{
    public bool CanInstall => version != "zip";
    public Task<NewVersion?> Find() => Task.FromResult(version == "" ? null : new NewVersion(version, Updates.PlainNotes(notes)));
    public async Task Download(NewVersion v, IProgress<double> p, CancellationToken ct) { for (int i = 0; i < 10; i++) { p.Report(i / 10.0); if (fails && i == 5) throw new IOException("coupure"); await Task.Delay(120, ct); } }
    public void InstallAfterExit(NewVersion v) => Console.WriteLine($"INSTALLATION {v.Version}");
}
static class Program
{
    static MainWindow W => MainWindow.Current;
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int value);
    [STAThread]
    static int Main(string[] a)
    {
        Directory.CreateDirectory(a[0]); int code = 0; if (Console.IsOutputRedirected) Console.OutputEncoding = System.Text.Encoding.UTF8;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.Resources.MergedDictionaries.Add(new() { Source = new("pack://application:,,,/PokeCoop;component/Theme.xaml") });
        app.DispatcherUnhandledException += (_, e) => { Console.WriteLine("ERREUR " + e.Exception); code = 1; e.Handled = true; };
        string? clip = null; AppState.Copy = t => clip = t; AppState.Paste = () => clip; AppState.OpenPage = u => Console.WriteLine("PAGE " + u); AppState.Load(); Dialogs.Folder = (_, _) => Environment.GetEnvironmentVariable("UILAB_FOLDER"); CoopSession.FallbackAvatars = PixelArt.Avatar; if (Environment.GetEnvironmentVariable("UILAB_WELCOME") != "1") AppState.Settings.Welcomed = true; AppState.Settings.MenuSounds = false;
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        // Ni la manette ni le clavier du joueur ne doivent arriver ici : la fenêtre ne devient jamais active.
        Gamepad.Ignored = true; w.SourceInitialized += (_, _) => { var h = new System.Windows.Interop.WindowInteropHelper(w).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000); }; w.PreviewKeyDown += (_, e) => e.Handled = true; w.Show();
        app.Dispatcher.BeginInvoke(async () => { try { foreach (var s in a[1].Split(';', StringSplitOptions.RemoveEmptyEntries)) await Step(s.Trim(), a[0]); if (w.InGame) await w.StopPlay(); } catch (Exception e) { Console.WriteLine("ERREUR " + e); code = 1; } app.Shutdown(); }, DispatcherPriority.ApplicationIdle);
        // Signale tout blocage de la fenêtre de plus d'une seconde et demie.
        new Thread(() => { while (true) { Thread.Sleep(300); var t = System.Diagnostics.Stopwatch.StartNew(); try { app.Dispatcher.Invoke(() => { }, DispatcherPriority.Input); } catch { return; } if (t.ElapsedMilliseconds > 1500) Console.WriteLine($"BLOCAGE {t.ElapsedMilliseconds} ms"); } }) { IsBackground = true }.Start();
        app.Run(); return code;
    }
    static async Task Step(string s, string dir)
    {
        var i = s.IndexOf(':'); var (k, v) = i < 0 ? (s, "") : (s[..i], s[(i + 1)..]);
        switch (k)
        {
            case "add": AppState.AddRom(v); break;
            case "party": // party:jeu|lieu|badges|minutes : une séance inventée, pour voir les fiches remplies
                var pa = v.Split('|'); var pg = AppState.Library.First(g => g.Title.Contains(pa[0], StringComparison.OrdinalIgnoreCase)); (pg.LastPlace, pg.Badges, pg.PlaySeconds, pg.LastPlayed) = (pa[1], int.Parse(pa[2]), int.Parse(pa[3]) * 60, DateTime.Now.AddHours(-int.Parse(pa[4]))); pg.Party = [new(1, 384, 384, "Rayquaza", "Ray", 42, 120, 131, "", 0, true, false, false, true, 0, ["Dragon"]) { IVs = new(31, 20, 12, 30, 9, 28), Friendship = 140 }, new(2, 25, 25, "Pikachu", "Pika", 24, 0, 60, "", 0, false, false, false, false, 0, ["Électrik"])]; AppState.SaveLibrary(); break;
            case "sav": var p = v.Split('|'); AppState.Saves(AppState.Library.First(g => g.Title.Contains(p[0], StringComparison.OrdinalIgnoreCase))).Import(p[1]); break;
            case "resume": var rp = v.Split('|'); var rf = AppState.Saves(AppState.Library.First(g => g.Title.Contains(rp[0], StringComparison.OrdinalIgnoreCase))).ResumePath(rp[1]); File.Copy(rp[2], rf, true); File.SetLastWriteTimeUtc(rf, DateTime.UtcNow.AddSeconds(5)); break;
            case "file": Dialogs.Open = (_, _) => v; Dialogs.Save = (_, _, _) => v; break;
            case "new": Worlds.Create(AppState.Library.First(), v, new() { Rules = new(PokeCoop.Core.Pokemon.ChallengeMode.Nuzlocke) }, RandomizerPlan.Off); break;
            case "home": W.Home(); break;
            case "sprite": // sprite:nom de fichier|chemin|code|numéro|1 si chromatique
                var sp = v.Split('|'); foreach (var (im, nm) in new[] { (RomSprites.Front(sp[1], sp[2], int.Parse(sp[3]), sp[4] == "1"), "face"), (RomSprites.DsIcon(sp[1]), "icone") }) if (im == null) Console.WriteLine($"SPRITE {sp[0]} {nm} : rien"); else File.WriteAllBytes(Path.Combine(dir, $"{sp[0]}-{nm}.png"), PokeCoop.Core.Emulation.Png.Encode(im.Pixels, im.Width, im.Height)); break;
            case "folder": // choisit le dossier de ROM et attend la fin de la lecture
                RomFolder.Choose(v); for (int z = 0; z < 3000 && RomFolder.State == FolderState.Reading; z++) await Task.Delay(50); Console.WriteLine($"DOSSIER {RomFolder.State} : {RomFolder.Last.Found.Count} jeux, {RomFolder.Last.Skipped.Count} laissés de côté, {AppState.Games.Count()} cartes"); break;
            case "library": foreach (var gl in AppState.Library) Console.WriteLine($"JEU {gl.Title} | {GameNames.Kind(gl)} | {gl.Header} | parti {gl.Away} | {gl.Source}"); break;
            case "covers": foreach (var gc in AppState.Games) { var tc = System.Diagnostics.Stopwatch.StartNew(); var im = await Task.Run(() => CoverArt.Draw(gc)); File.WriteAllBytes(Path.Combine(dir, "affiche-" + PlaySession.Safe(gc.Title) + ".png"), Png.Encode(im.Pixels, im.Width, im.Height)); Console.WriteLine($"AFFICHE {gc.Title} {tc.ElapsedMilliseconds} ms"); } break;
            case "features": foreach (var gf in AppState.Games) { var tf2 = System.Diagnostics.Stopwatch.StartNew(); var fx = await GameFeatures.Of(gf); Console.WriteLine($"== {gf.Title} ({tf2.ElapsedMilliseconds} ms) mélange : {fx?.MixTrouble ?? "oui"}"); foreach (var x in fx!.All) Console.WriteLine($"   {(x.Works ? "+" : "-")} {x.Name} : {x.State} — {x.Why}"); } break;
            case "dpi": Dpi = double.Parse(v); break;
            case "watch": for (int z = 0; z < 200 && AppState.Games.Count() != int.Parse(v); z++) await Task.Delay(50); Console.WriteLine($"CARTES {AppState.Games.Count()} dossier {RomFolder.State}"); break; // attend n cartes
            case "deletefile": File.Delete(v); break;
            case "copyfile": var cf = v.Split('|'); File.Copy(cf[0], cf[1], true); break;
            case "movedir": var md = v.Split('|'); Directory.Move(md[0], md[1]); break;
            case "reach": Reach(v); break; // reach:nom d'écran : ce que les flèches et la manette n'atteignent pas
            case "focused": Console.WriteLine("SÉLECTION " + (System.Windows.Input.Keyboard.FocusedElement is DependencyObject fo ? System.Windows.Automation.AutomationProperties.GetName(fo) + " " + fo.GetType().Name : "rien")); break;
            case "back": W.GoBack(); break;
            case "drop": await Library.AddFiles([v]); break;
            case "opts": await W.Play!.Session.Host.Do(core => { foreach (var o in core.OptionChoices.Where(o => o.Key.Contains(v))) Console.WriteLine($"OPT {o.Key} = {string.Join(" | ", o.Value)}"); return 0; }); break;
            case "core": var cp = v.Split('|'); AppState.Library.First(g => g.Title.Contains(cp[0], StringComparison.OrdinalIgnoreCase)).CoreId = cp[1]; break;
            case "dbg": { const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; var c = W.Play!.Session.Coop; var tf = c.GetType().GetFields(F).First(x => typeof(PokeCoop.Core.Pokemon.IGameTracker).IsAssignableFrom(x.FieldType)); var tr = tf.GetValue(c)!; if (tr.GetType().GetFields(F).FirstOrDefault(x => x.Name.Contains("inner")) is { } inn) tr = inn.GetValue(tr)!;
                uint G(string n) => (uint)tr.GetType().GetField(n, F)!.GetValue(tr)!; Console.WriteLine($"DBG main {G("_main"):X} obj {G("_object"):X} field {G("_field"):X} overworld {tr.GetType().GetField("_overworld", F)!.GetValue(tr)}");
                await W.Play.Session.Host.Do(core => { uint ram = 0x02000000; var b = core.Bytes(ram, 0x400000)!; uint U(uint a) => a >= ram && a < ram + 0x3FFFFC ? BitConverter.ToUInt32(b, (int)(a - ram)) : 0xDEAD; uint loc = G("_main") - 0x98 + 0x1280;
                    for (uint a = ram + 0x20; a < ram + 0x3FFFF0; a += 4) if (U(a) == loc) { var fs = a - 0x1C; Console.WriteLine($"DBG loc@{a:X} fs=[{string.Join(" ", Enumerable.Range(0, 18).Select(i => U(fs + (uint)i * 4).ToString("X")))}] proc=[{U(U(fs)):X} {U(U(fs) + 4):X} {U(U(fs) + 8):X}] proc20=[{U(U(fs - 4)):X} {U(U(fs - 4) + 4):X}]"); } return 0; }); break; }
            case "pad": Gamepad.Simulated = v == "" ? null : Enum.Parse<PadButtons>(v); break;
            case "vol": AppState.Settings.Volume = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture); break;
            case "name": AppState.Settings.PlayerName = v; break;
            case "lookid": AppState.Settings.Look = int.Parse(v); break;
            case "relay": AppState.Settings.RelayUrl = v; AppState.Settings.Access = HostAccess.Relay; break;
            case "internet": AppState.Settings.TunnelConsent = true; AppState.Settings.Access = HostAccess.Internet; break;
            case "tools": Directory.CreateDirectory(AppState.ComponentsDir); File.Copy(v, PokeCoop.Core.Net.Tunnel.ExePath(AppState.ComponentsDir), true); break;
            case "upr": if (!PlaySession.Randomizer.IsInstalled) PlaySession.Randomizer.InstallFromZip(v); break;
            case "answer": _ = Task.Run(async () => { for (int z = 0; z < 100; z++) { await Task.Delay(200); if (await W.Dispatcher.InvokeAsync(() => { try { Click(v); return true; } catch { return false; } })) return; } }); break;
            case "page": W.Open(v); break;
            case "game": W.Go(new GamePage(AppState.Library.FirstOrDefault(g => g.Title.Equals(v, StringComparison.OrdinalIgnoreCase)) ?? AppState.Library.First(g => g.Title.Contains(v, StringComparison.OrdinalIgnoreCase)))); break;
            case "size": var d = v.Split('x'); W.Width = int.Parse(d[0]); W.Height = int.Parse(d[1]); break;
            case "wait": await Task.Delay(int.Parse(v)); break;
            case "menu": W.Play!.ToggleMenu(); break;
            case "invite": var t = 0; while (W.Play?.Session.Invite == null && t++ < 600) await Task.Delay(100); File.WriteAllText(v, W.Play!.Session.Invite!); break;
            case "maj": var mj = v.Split('|'); Updates.Feed = new FakeFeed(mj[0], mj.Length > 1 ? mj[1].Replace("\\n", "\n") : "", mj.Length > 2 && mj[2] == "echec"); _ = UpdateFlow.SearchQuietly(); break;
            case "joinas": Console.WriteLine($"entrer avec {v} : {await UpdateFlow.JoinWith(v)}"); break;
            case "touch": File.WriteAllText(v, ""); break;
            case "waitfile": while (!File.Exists(v)) await Task.Delay(100); break;
            case "join": _ = Guard(CoopPage.Join(File.ReadAllText(v))); break;
            case "ingame": var u = 0; while (!W.InGame && u++ < 300) await Task.Delay(100); if (!W.InGame) { Shot(Path.Combine(dir, "echec.png")); throw new("pas en jeu"); }; break;
            case "ask": W.Play!.Session.Coop.Team!.AskSpeed(double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)); break;
            case "rule": var ru = v.Split(' '); W.Play!.Session.Coop.Team!.SetRule(Enum.Parse<SpeedRule>(ru[0]), int.Parse(ru[1]), ru[2] == "1"); break; // rule:Direct 3 1
            case "pace": for (int z = 0; z < int.Parse(v); z++) { await Task.Delay(1000); var pc = W.Play!.Session; Console.WriteLine($"[{AppState.Settings.PlayerName}] {pc.Host.Reading} plafond {pc.Coop.Team?.Limit}"); } break;
            case "serve": var sv = v.Split('|'); DuoPlay.Serve(int.Parse(sv[0]), int.Parse(sv[1])); break;
            case "cut": DuoPlay.Cut(v == "1"); break;
            case "host": await DuoPlay.Host(v); break;
            case "hostshared": await DuoPlay.Host(v, RoomMode.SharedGame); break;
            case "challenge": await DuoPlay.Host(v, rules: new(PokeCoop.Core.Pokemon.ChallengeMode.Nuzlocke)); break;
            case "duo": // duo:invite|yes|no|split|rules Écran 1 1 0
                var du = W.Play!.Session.Coop.Duo; if (du == null) { Console.WriteLine($"[{AppState.Settings.PlayerName}] pas de duo pour ce jeu"); break; }
                if (v == "invite") { for (int z = 0; z < 100 && !W.Play.Session.Coop.Peers.Any(p => du.Suits(p.Member.Id)); z++) await Task.Delay(100); du.Invite(W.Play.Session.Coop.Peers.First(p => du.Suits(p.Member.Id)).Member.Id); } else if (v == "split") du.Split(); else if (v is "yes" or "no") { for (int z = 0; z < 300 && du.Question.Kind == PartnerQuestion.None; z++) await Task.Delay(100); du.Answer(v == "yes"); }
                else if (v == "wait") { for (int z = 0; z < 200 && du.Partner < 0; z++) await Task.Delay(100); } else if (v.StartsWith("rules")) { var x = v.Split(' '); du.SetRules(new((PartnerReach)int.Parse(x[1]), x[2] == "1", x[3] == "1", x[4] == "1")); }
                Console.WriteLine($"[{AppState.Settings.PlayerName}] duo {v} : partenaire {du.Partner} invité {du.Invited} question {du.Question} réglages {du.Rules}"); break;
            case "dump": await W.Play!.Session.Host.Do(c => { File.WriteAllBytes(Path.Combine(dir, v + ".bin"), c.Bytes(0x02000000, 0x400000)!); return 0; }); break; // mémoire DS
            case "placed": Console.WriteLine($"[{AppState.Settings.PlayerName}] programme DS {(await W.Play!.Session.Host.Do(c => PokeCoop.Pokemon.Duo.DuoRam.Placed(c)) ? "posé" : "absent")}"); break;
            case "trainer": DuoLab.English = W.Play!.Session.Game.GameCode == "BPEE"; var tr2 = v.Split(' ').Select(int.Parse).ToArray(); await W.Play!.Session.Host.Do(c => { DuoLab.Trainer(c, tr2[0], tr2.Length > 1 ? tr2[1] : 0, 0); return 0; }); break;
            case "warp": var wp = v.Split(' ').Select(int.Parse).ToArray(); await W.Play!.Session.Host.Do(c => { DuoLab.Warp(c, wp[0], wp[1], wp[2], wp[3]); return 0; }); break;
            case "hp": await W.Play!.Session.Host.Do(c => { for (uint i = 0; i < 6; i++) c.Write(0x020244EC + i * 100 + 0x56, BitConverter.GetBytes((ushort)(v == "seul" ? i == 0 ? 1 : 0 : int.Parse(v)))); return 0; }); break;
            case "backups": foreach (var bf in Directory.GetFiles(AppState.DataDir, "*", SearchOption.AllDirectories).Where(x => !x.Contains("cores"))) Console.WriteLine($"  {Path.GetRelativePath(AppState.DataDir, bf)} {new FileInfo(bf).Length}"); break;
            case "play": var pl = v.Split('|'); await DuoPlay.Play(W.Play!.Session, int.Parse(pl[0]), int.Parse(pl[1]), n => Shot(Path.Combine(dir, n + ".png"))); break;
            case "play5": var p5 = v.Split('|'); await DuoPlay.Play5(W.Play!.Session, int.Parse(p5[0]), int.Parse(p5[1]), n => Shot(Path.Combine(dir, n + ".png"))); break;
            case "state": var stb = File.ReadAllBytes(v); if (!await W.Play!.Session.Host.Do(c => c.LoadState(stb))) throw new("état refusé"); break;
            case "tap": var ta = v.Split(' ').Select(byte.Parse).ToArray(); W.Play!.Session.Host.Input = () => new(0, true, ta[0], ta[1]); await Task.Delay(120); W.Play!.Session.Host.Input = () => default; await Task.Delay(900); break;
            case "hold": var ho = v.Split('|'); var hk = Enum.Parse<PokeCoop.Core.Emulation.PadButtons>(ho[0]); W.Play!.Session.Host.Input = () => new(hk); await Task.Delay(int.Parse(ho[1])); W.Play!.Session.Host.Input = () => default; break;
            case "rally": W.Play!.Session.Coop.Team!.AskRally(v); break;
            case "team": var tm = W.Play!.Session.Coop.Team!; Console.WriteLine($"[{AppState.Settings.PlayerName}] règle {tm.Rule} vitesse {tm.Speed} moteur {W.Play!.Session.Host.Speed} question {tm.Current?.Kind} course {W.Play!.Session.Run?.Name} défi {W.Play!.Session.Coop.Challenge?.Entries.Count}, perdus {string.Join(" ", W.Play!.Session.Coop.Challenge?.Entries.Where(e => e.Outcome == PokeCoop.Core.Pokemon.EncounterOutcome.Dead).Select(e => $"{e.PlayerId[..3]}:{e.MonKey:X}") ?? [])}"); break;
            case "say": W.Play!.Session.Coop.Say(v); break;
            case "emote": W.Play!.Session.Coop.Emote(int.Parse(v)); break;
            case "info": var q = W.Play!.Session; Console.WriteLine($"[{AppState.Settings.PlayerName}] fps {q.Host.MeasuredFps:0.0} ping {q.Room?.LatencyMs} joueurs {q.Room?.Members.Count} câble {q.CableNote} statut {q.Coop.Shared?.Status} resync {q.Coop.Shared?.Resyncs} rom {q.Game.Sha1[..8]} crc {(q.Coop.Snapshot?.Position is { } ps ? $"{ps.X},{ps.Y}" : "")} suivi {q.Coop.Snapshot}"); break;
            case "image": // le jeu dessine vraiment : au moins v couleurs à la fois, sinon « ÉCRAN VIDE »
                {
                    var im = W.Play!.Session.Host; im.Speed = 4; long ver = 0; int[] px = []; int best = 0;
                    for (int z = 0; z < 200 && best < int.Parse(v); z++) { await Task.Delay(100); if (im.TryCopyFrame(ref ver, ref px, out var iw, out var ih2)) best = Math.Max(best, px.Take(iw * ih2).Distinct().Count()); }
                    im.Speed = 1; Console.WriteLine($"{(best >= int.Parse(v) ? "IMAGE" : "ÉCRAN VIDE")} {W.Play.Session.Game.Title} : {best} couleurs"); break;
                }
            case "track": for (int z = 0; z < 50 && W.Play!.Session.Coop.Snapshot?.Party.Count is null or 0; z++) await Task.Delay(100); Console.WriteLine(W.Play!.Session.Coop.Snapshot is { } sn ? $"SUIVI {sn.GameName} {sn.Support} badges={sn.Badges} lieu={sn.Position?.ZoneName} : {string.Join(", ", sn.Party.Select(m => $"{m.SpeciesName} N.{m.Level}"))}" : "PAS DE SUIVI"); break;
            case "keys": foreach (var st in v.Split(',')) { var x = st.Split('*'); int n = x.Length > 1 ? int.Parse(x[1]) : 1; for (int r = 0; r < n; r++) { var b = Enum.Parse<PokeCoop.Core.Emulation.PadButtons>(x[0]); W.Play!.Session.Host.Input = () => new(b); await Task.Delay(120); W.Play!.Session.Host.Input = () => default; await Task.Delay(400); } } break;
            case "start": // A jusqu'à être sur la carte
                var h = W.Play!.Session.Host; h.Speed = 4; if (W.Play!.Session.Coop.Shared is { } sg) sg.RequestedSpeed = 4; for (int z = 0; z < 90 && W.Play!.Session.Coop.Snapshot?.InOverworld != true; z++) { h.Input = () => new(PokeCoop.Core.Emulation.PadButtons.A); await Task.Delay(60); h.Input = () => default; await Task.Delay(240); }
                h.Speed = 1; if (W.Play!.Session.Coop.Shared is { } sh) sh.RequestedSpeed = 1; if (W.Play!.Session.Coop.Snapshot?.InOverworld != true) Console.WriteLine("pas sur la carte"); break;
            case "cpu": var me = System.Diagnostics.Process.GetCurrentProcess(); var c0 = me.TotalProcessorTime; var w0 = System.Diagnostics.Stopwatch.StartNew(); await Task.Delay(int.Parse(v)); me.Refresh(); Console.WriteLine($"CPU {(me.TotalProcessorTime - c0) / w0.Elapsed * 100:0} % d'un coeur, mémoire {me.WorkingSet64 >> 20} Mo, image {W.Play?.Session.Host.FrameMs:0.00} ms"); break;
            case "speed": W.Play!.Session.Host.Speed = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture); break;
            case "monkey": await Monkey(v); break;
            case "click": Click(v); break;
            case "inputs": // ce que le jeu reçoit, image par image
                var ih = W.Play!.Session.Host; var old = ih.Input; var seen = new System.Text.StringBuilder(); ih.Input = () => { var x = old(); if (seen.Length < 200) seen.Append(x.Buttons == 0 ? "." : x.Buttons == PadButtons.A ? "A" : x.Buttons == PadButtons.B ? "B" : "+"); return x; }; await Task.Delay(int.Parse(v)); ih.Input = old; Console.WriteLine("ENTRÉES " + seen); break;
            case "rapid": AppState.Settings.BindRapidPad(PadButtons.A, Enum.Parse<PadButtons>(v)); break;
            case "newlink": Worlds.Create(AppState.Library.First(), v, new() { Rules = new(PokeCoop.Core.Pokemon.ChallengeMode.SoulLink, StartAtFirstBalls: false) }, RandomizerPlan.Off); break;
            case "links": // un tableau de démonstration pour n joueurs
                {
                    int n = int.Parse(v); var cs = W.Play!.Session.Coop; var me2 = AppState.Settings.PlayerId; long tm2 = 1000; var zones = new (string Key, string Name, (int, string)[] Mons)[] { ("starter", "Départ", [(258, "Gobou"), (255, "Poussifeu"), (252, "Arcko"), (25, "Pikachu"), (1, "Bulbizarre")]), ("route:1", "Route 101", [(263, "Zigzaton"), (89, "Grotadmorv"), (29, "Nidoran♀"), (122, "M. Mime"), (150, "Mewtwo")]), ("route:2", "Bois Clémenti", [(265, "Chenipotte"), (0, ""), (286, "Chapignon"), (6, "Dracaufeu"), (9, "Tortank")]) };
                    await W.Play.Session.Host.Do(_ => { foreach (var z in zones) cs.Challenge!.Merge(Enumerable.Range(0, n).Where(i => z.Mons[i].Item1 > 0).Select(i => new PokeCoop.Core.Pokemon.EncounterEntry(i == 0 ? me2 : $"ami{i}", z.Key, z.Name, 7u + (uint)i, (ushort)z.Mons[i].Item1, z.Mons[i].Item2, "Surnom", [], 5, z.Key == "route:1" ? PokeCoop.Core.Pokemon.EncounterOutcome.Dead : i == 2 ? PokeCoop.Core.Pokemon.EncounterOutcome.Missed : PokeCoop.Core.Pokemon.EncounterOutcome.Caught, ++tm2)), []); cs.Challenge!.Merge([new(me2, "extra:9", "Hors zone", 99, 143, "Ronflex", "", [], 5, PokeCoop.Core.Pokemon.EncounterOutcome.Dead, ++tm2)], []); return 0; }); break;
                }
            case "scroll": Find<ScrollViewer>(W).Last(x => x.IsVisible && x.ScrollableHeight > 0).ScrollToVerticalOffset(double.Parse(v)); break;
            case "slide": Find<Slider>(W).Last(x => x.IsVisible).Value = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture); break;
            case "xp": var xs = W.Play!.Session; for (int z = 0; z < 200 && !xs.ExperienceSupported; z++) await Task.Delay(100); Console.WriteLine($"[{AppState.Settings.PlayerName}] {v} MultiXP {xs.MultiXp}, commun {xs.CommonMultiXp?.ToString() ?? "non"}, perso {xs.Game.MultiXp}, actif {xs.ExperienceSupported}, en mémoire {await xs.Host.Do(c => c.U32(0x023D8004).ToString("X"))}"); break;
            case "categories": // categories:1 : l'hôte les active pour tous ; categories: seul dit où on en est, jeu compris
                if (v != "") { W.Play!.Session.Coop.Team!.SetMoveSplit(v == "1"); await Task.Delay(500); }
                Console.WriteLine($"[{AppState.Settings.PlayerName}] CATÉGORIES {(W.Play!.Session.MoveSplit ? "modernes" : "origine")}, en mémoire {await W.Play.Session.Host.Do(c => PokeCoop.Pokemon.Categories.EmeraldSplit.Instance.Active(c))}"); break;
            case "type": var f = Find<TextBox>(W).Last(b => b.IsVisible); f.Text = v; break;
            case "shot": await Task.Delay(250); Shot(Path.Combine(dir, v + ".png")); break;
            default: throw new("étape inconnue : " + k);
        }
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }
    // Clique au hasard sur les boutons visibles. Rien qui ouvre une fenêtre Windows, télécharge ou quitte.
    static readonly string[] Never = ["Volume", "Sons", " %", "Quitter", "Continuer", "Commencer", "RETOUR À MES JEUX", "mon dossier", "de dossier", "Retrouver le fichier", "DERNIÈRE SAUVEGARDE", "Créer et inviter", "Garder comme", "Garder ces", "Ajouter une ROM", "Ajouter ma ROM", "patch", "Importer", "Exporter", "Dossier", "dossier", "Ouvrir le salon", "Télécharger", "Créer le jeu", "Retirer", "Supprimer", "Menu principal", "Randomiser ce jeu", "Rejoindre", "Jouer", "Reprendre", "Relais", "Salons publics", "Plein écran", "Site", "Licence", "Projet"];
    static async Task Monkey(string v)
    {
        var a = v.Split('|'); var r = new Random(int.Parse(a[0])); var end = Environment.TickCount64 + int.Parse(a[1]); int n = 0; var seen = new HashSet<string>(); var play = W.InGame;
        while (Environment.TickCount64 < end)
        {
            var top = Find<Button>(W).Where(b => b.IsVisible && b.IsEnabled).Select(b => (b, name: System.Windows.Automation.AutomationProperties.GetName(b))).Where(x => x.name != "" && !Never.Any(z => x.name.Contains(z, StringComparison.OrdinalIgnoreCase))).ToList();
            var overlay = top.Where(x => Under(x.b)).ToList(); if (overlay.Count > 0) top = overlay;
            if (play && r.Next(12) == 0 && overlay.Count == 0) { W.Play?.ToggleMenu(); } else if (top.Count > 0) { var (b, name) = top[r.Next(top.Count)]; if (seen.Add(name)) Console.WriteLine("CLIC " + name); b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); n++; }
            await Task.Delay(r.Next(20, 160));
        }
        Console.WriteLine($"MONKEY {n} clics, {seen.Count} boutons différents");
    }
    static bool Under(DependencyObject o) { var ov = typeof(MainWindow).GetField("_overlay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(W); for (var p = o; p != null; p = VisualTreeHelper.GetParent(p)) if (p == ov) return true; return false; }
    /// <summary>Suit les quatre flèches depuis le bouton de départ. La fenêtre n'est jamais active ici : WPF sait dire où irait la sélection sans la déplacer.</summary>
    static void Reach(string name)
    {
        var all = Find<Button>(W).Where(b => b.IsVisible && b.IsEnabled && b.Focusable && System.Windows.Automation.AutomationProperties.GetName(b) != "").ToList(); var over = all.Where(Under).ToList(); if (over.Count > 0) all = over;
        var start = over.Count > 0 ? over[0] : W.Shown?.Start is { IsVisible: true, IsEnabled: true } st ? st : all[0]; var seen = new HashSet<DependencyObject> { start }; var todo = new Queue<UIElement>([start]);
        while (todo.TryDequeue(out var e))
            foreach (var d in new[] { System.Windows.Input.FocusNavigationDirection.Up, System.Windows.Input.FocusNavigationDirection.Down, System.Windows.Input.FocusNavigationDirection.Left, System.Windows.Input.FocusNavigationDirection.Right })
                if (e.PredictFocus(d) is UIElement n && seen.Add(n)) todo.Enqueue(n);
        var lost = all.Where(b => !seen.Contains(b)).Select(b => System.Windows.Automation.AutomationProperties.GetName(b)).ToList();
        Console.WriteLine($"FLÈCHES {name} : {all.Count - lost.Count}/{all.Count} depuis « {System.Windows.Automation.AutomationProperties.GetName(start)} »{(lost.Count > 0 ? ", hors d'atteinte : " + string.Join(" / ", lost) : "")}");
    }
    static async Task Guard(Task t) { try { await t; } catch (Exception e) { Console.WriteLine("ERREUR join " + e.Message); } }
    static void Click(string name)
    {
        var l = Find<Button>(W).Where(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b).Contains(name, StringComparison.OrdinalIgnoreCase)).ToList(); if (l.Count == 0) throw new("bouton introuvable : " + name);
        l = [.. l.Where(b => !System.Windows.Automation.AutomationProperties.GetName(b).Equals(name, StringComparison.OrdinalIgnoreCase)), .. l.Where(b => System.Windows.Automation.AutomationProperties.GetName(b).Equals(name, StringComparison.OrdinalIgnoreCase))];
        l[^1].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
    static IEnumerable<T> Find<T>(DependencyObject o) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in Find<T>(c)) yield return x; } }
    /// <summary>96 : 100 %. À 144, l'image a les pixels d'un écran réglé à 150 % ; la fenêtre, elle, a d'autant moins de place.</summary>
    static double Dpi = 96;
    static void Shot(string f)
    {
        var e = (FrameworkElement)W.Content; e.UpdateLayout(); var b = new RenderTargetBitmap((int)(e.ActualWidth * Dpi / 96), (int)(e.ActualHeight * Dpi / 96), Dpi, Dpi, PixelFormats.Pbgra32); b.Render(e); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using var s = File.Create(f); p.Save(s);
    }
}
