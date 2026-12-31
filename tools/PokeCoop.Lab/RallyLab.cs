using System.IO; using System.Net; using System.Text;
using PokeCoop.Core.Emulation; using PokeCoop.Core.Net; using PokeCoop.Core.Pokemon; using PokeCoop.Core.Roms; using PokeCoop.Core.Storage; using PokeCoop.Pokemon; using PokeCoop.Pokemon.Experience; using PokeCoop.Pokemon.Voyage;

/// <summary>
/// Un rassemblement entier entre deux vraies parties de Noir 2 ou de Noir reliées par un vrai salon, chacune démarrée à froid sur sa sauvegarde.
/// Ava va d'abord dans une grotte ; Ben est resté dans un dialogue (sauvegarde de Noir 2), dit oui, le ferme, et doit arriver sur la case d'Ava. Puis Ben utilise Unstuck.
/// usage : lab rally &lt;ava.nds&gt; &lt;ben.nds&gt; --sav a.sav --cores dossier --work d [--core desmume] [--centre 443] (zone du dernier Centre de la sauvegarde ; 8 pour la partie fabriquée de Noir)
/// </summary>
public static class RallyLab
{
    public static async Task<int> Start(string[] a)
    {
        Console.OutputEncoding = Encoding.UTF8; new Thread(() => { Thread.Sleep(55_000); Console.WriteLine("ARRÊT après 55 s"); System.Diagnostics.Process.GetCurrentProcess().Kill(); }) { IsBackground = true }.Start();
        try { await Run(a[1..]); return 0; } catch (Exception e) { Console.WriteLine(e); return 2; }
    }

    sealed class Player(string name)
    {
        public readonly string Name = name; public EmulatorHost Host = null!; public RoomClient Room = null!; public CoopSession? Coop; public VoyageGen5 Game = null!; public uint System; public SaveStore Saves = null!; public volatile bool Alone; long _n; public Func<long, InputState> Keys = Boot;
        static InputState Boot(long n) => n > 900 && n < 1824 && (n - 900) % 66 < 6 ? new(PadButtons.A) : default;
        public InputState Next() => Keys(_n++);
        public Task<T> Do<T>(Func<LibretroCore, T> f) => Host.Do(f);
        public long Frames => _n;
        public string Where() => Do(c => { var p = c.Bytes(c.U32(c.U32(System) + 0x1C) + 0x114, 0x44); return p == null ? "?" : $"zone {BitConverter.ToUInt16(p, 0)} case {BitConverter.ToInt32(p, 4) >> 16},{BitConverter.ToInt32(p, 12) >> 16} libre={Game.Ready(c)}"; }).Result;
        public void Shot(string work, string n) { long v = -1; int[] b = []; Host.TryCopyFrame(ref v, ref b, out var w, out var h); File.WriteAllBytes(Path.Combine(work, $"{n}-{Name}.png"), Png.Encode(b, w, h)); }
    }
    static async Task Until(string what, Func<bool> f, int secs = 25) { var end = Environment.TickCount64 + secs * 1000; while (!f()) { if (Environment.TickCount64 > end) throw new TimeoutException(what); await Task.Delay(20); } Console.WriteLine("ok : " + what); }

    static async Task Run(string[] args)
    {
        var o = new Dictionary<string, string>(); var pos = new List<string>(); for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) o[args[i][2..]] = args[++i]; else pos.Add(args[i]);
        var work = Path.GetFullPath(o["work"]); var ci = CoreCatalog.Get(o.GetValueOrDefault("core") ?? "desmume"); var sav = File.ReadAllBytes(o["sav"]); if (SaveStore.IsDsv(sav)) sav = sav[..^SaveStore.DsvFooter];
        await using var relay = new RelayServer(IPAddress.Loopback, 0); var uri = new Uri($"ws://127.0.0.1:{relay.Port}/ws"); Player[] ps = [new("Ava"), new("Ben")];
        for (int i = 0; i < 2; i++)
        {
            var p = ps[i]; var rom = Path.GetFullPath(pos[i]); var id = RomFile.Identify(rom); var dir = Path.Combine(work, p.Name + "-" + Environment.ProcessId); Directory.CreateDirectory(dir); var dll = Path.Combine(dir, ci.FileName); File.Copy(Path.Combine(o["cores"], ci.FileName), dll);
            p.Saves = new(Path.Combine(dir, "sav")); Directory.CreateDirectory(p.Saves.Directory); File.WriteAllBytes(p.Saves.SavPath, sav); var xp = Gen5Experience.Create(id.GameCode); p.Game = VoyageGen5.Create(id)!; p.System = VoyageGen5.For(id)!.GameSystem;
            p.Host = new(new(ci, dll, rom, id.System, p.Saves, dir, BeforeFrame: c => { xp?.Apply(c, 50, 0); if (!p.Alone) p.Coop?.BeforeFrame(c); }, StartPaused: true), null) { Input = p.Next, Speed = 5 };
            p.Room = i == 0 ? await RoomClient.CreateAsync(uri, new("Test", RoomMode.SharedWorld, RoomAccess.Invite, id.Title, id.GameCode, id.Sha1, id.System.ToString(), RandomizerPlan.Off, new()), "p0", p.Name) : await RoomClient.JoinAsync(uri, ps[0].Room.Room, "p1", p.Name);
            p.Coop = new(p.Host, p.Room, await p.Do(c => GameTrackers.Create(c, id)), null, id.Sha1, null, p.Game); p.Coop.Notice += n => Console.WriteLine($"  [{p.Name}] {n.Text}"); p.Host.Paused = false;
        }
        var (a, b) = (ps[0], ps[1]);
        await Until("les deux jeux sont lancés à froid", () => a.Frames > 1830 && b.Frames > 1830, 40); Console.WriteLine($"  Ava {a.Where()} ; Ben {b.Where()}");
        a.Keys = n => n % 16 < 6 ? new(PadButtons.B) : default; await Until("Ava est libre", () => a.Do(a.Game.Ready).Result); a.Keys = _ => default;
        var cave = new byte[32]; cave[0] = 1; cave[4] = 1; BitConverter.GetBytes((ushort)324).CopyTo(cave, 8); cave[10] = cave[11] = 0xFF; cave[12] = 3; BitConverter.GetBytes(28 << 16 | 0x8000).CopyTo(cave, 20); BitConverter.GetBytes(5 << 16 | 0x8000).CopyTo(cave, 28);
        // Ava se rend dans la grotte pour l'essai, sans passer par le salon.
        a.Alone = true; a.Host.BeforeTrip(a, cave); await Until("Ava est dans la grotte", () => a.Where().StartsWith("zone 324") && a.Do(a.Game.Ready).Result); a.Alone = false;
        a.Keys = n => n % 40 < 20 ? new(PadButtons.Left) : default; await Task.Delay(300); a.Keys = _ => default; await Task.Delay(500); Console.WriteLine($"  Ava {a.Where()} ; Ben {b.Where()}"); a.Host.Speed = b.Host.Speed = 1; a.Shot(work, "1");
        await Until("chacun sait que l'autre peut voyager", () => a.Coop!.Peers.All(x => x.Presence?.Travel != null) && b.Coop!.Peers.All(x => x.Presence?.Travel != null));
        a.Coop!.Team!.AskRally("grotte"); await Until("Ben voit la question", () => b.Coop!.Team!.Asked); b.Shot(work, "1"); b.Coop!.Team!.Answer(true); await Until("Ben attend la fin de son dialogue", () => b.Coop.Travel.Busy); await Task.Delay(1500); Console.WriteLine($"  Ben {b.Where()}, copies de secours : {b.Saves.Backups().Count}");
        b.Keys = n => n % 16 < 6 ? new(PadButtons.B) : default; await Until("Ben est parti", () => b.Where().StartsWith("zone 324")); b.Keys = _ => default; await Until("Ben est arrivé", () => !b.Coop.Travel.Busy); await Task.Delay(500);
        string wa = a.Where(), wb = b.Where(); Console.WriteLine($"  Ava {wa} ; Ben {wb} ; {(wa == wb ? "MÊME CASE" : "CASES DIFFÉRENTES")} ; copies de secours : {b.Saves.Backups().Count}"); b.Shot(work, "2");
        b.Keys = n => n % 60 < 24 ? new(PadButtons.Down) : default; await Task.Delay(700); b.Keys = _ => default; await Task.Delay(500); Console.WriteLine($"  Ben marche : {b.Where()}"); a.Shot(work, "3"); b.Shot(work, "3");
        b.Coop.Travel.Unstuck(); await Until("Ben est au Centre", () => b.Where().StartsWith("zone " + o.GetValueOrDefault("centre", "443")) && !b.Coop.Travel.Busy); Console.WriteLine($"  Ben {b.Where()}"); b.Shot(work, "4"); Console.WriteLine("fin");
    }
    static void BeforeTrip(this EmulatorHost h, Player p, byte[] spot) => Console.WriteLine($"  départ direct : {h.Do(c => p.Game.Go(c, spot)).Result}");
}
