using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Rejoue les scénarios de tools/PokeCoop.Lab/essais sur les vraies ROM du joueur et juge le résultat tout seul.
/// usage : lab essais --roms dossier --saves dossier --cores dossier [--jeu texte] [--essai texte] [--deux 2] [--garder dossier]
/// Un essai réussi tient en une ligne ; un essai raté montre ce qui manquait et la fin de sa sortie.
/// Code de sortie : 0 tout est bon, 1 au moins un échec, 2 rien d'échoué mais des essais n'ont pas pu être faits.
/// </summary>
/// <remarks>
/// Un fichier par jeu. Avant la première [section] : « rom: CODE taille-en-Mo », « moteurs: a b », « sauvegarde: fichier », « avec: CODE » (une deuxième ROM nécessaire), « banc: arguments du banc ».
/// Dans une [section] : « joue: script » (plusieurs lignes = plusieurs programmes en même temps), « attend: motif » (dans l'ordre), « refuse: motif »,
/// « compte: 0 motif » ou « compte: >=3 motif », « moteurs: », « duree: secondes », « banc: ». [préparer] fabrique « depart.sav », qui devient la sauvegarde si elle manque.
/// {rom} {roms} {moteur} {moteurs} (leur dossier) {work} {sav} {sauvegardes} sont remplacés. Une ligne qui commence par deux espaces continue la précédente.
/// « commun: voyage xp … » ajoute les essais de _commun.txt qui portent ces noms ([voyage : …]) : ils marchent pour tous les jeux, sur le banc « jeu ».
/// « options: … », avant « commun: », ajoute ces arguments au banc des essais communs.
/// « herbes: octets » donne l'endroit où ils se jouent (affiché par « here ») si la sauvegarde n'est pas déjà dans les hautes herbes.
/// </remarks>
internal static class EssaisLab
{
    sealed class Test(string name)
    {
        public readonly string Name = name;
        public readonly List<string> Plays = [];
        public readonly List<(string Kind, string Pattern)> Checks = [];
        public string? Bench; public string[]? Cores; public int Seconds = 60;
    }
    sealed class Game
    {
        public string Title = "", Code = "", Save = "", Bench = "", Grass = "", With = "", Options = ""; public int Megabytes; public string[] Cores = [""];
        public Test? Prepare; public readonly List<Test> Tests = [];
    }
    sealed record Result(Game Game, Test Test, string Core, string State, string Detail, double Seconds);

    /// <summary>Un banc qui se plaint a échoué, même si le reste de sa sortie est bon.</summary>
    static readonly Regex Broken = new(@"Exception\b|^ARRÊT|^ERREUR|PAS ATTEINT", RegexOptions.Multiline);

    /// <summary>Ce que les moteurs racontent d'eux-mêmes et qui ne dit rien de l'essai.</summary>
    static readonly Regex Noise = new(@"^\s*(WIFI|MC9?|MMU|BackupDevice|CPU mode|JIT|Already decrypted|SoftRasterizer|DeSmuME|Microphone|ROM |gamepak|Slot|DLDI)\b");

    /// <summary>Appelé par Program.cs et non par un initialiseur de module, comme les autres bancs : plusieurs fils à la fois s'y bloqueraient.</summary>
    public static int Start(string[] a)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try { return Run(a.Chunk(2).ToDictionary(p => p[0].TrimStart('-'), p => p.Length > 1 ? p[1] : "")); } catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }

    static int Run(Dictionary<string, string> o)
    {
        var clock = Stopwatch.StartNew(); var roms = Path.GetFullPath(o["roms"]); var saves = Path.GetFullPath(o["saves"]); var cores = Path.GetFullPath(o["cores"]); Directory.CreateDirectory(saves);
        var root = o.TryGetValue("garder", out var kept) ? Path.GetFullPath(kept) : Path.Combine(Path.GetTempPath(), "pokecoop-essais-jeux-" + Environment.ProcessId); Directory.CreateDirectory(root);
        var known = Directory.EnumerateFiles(roms, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".gba" or ".nds").Select(f => (File: f, Id: Header(f))).ToList();
        var games = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "essais"), "*.txt").Where(f => Path.GetFileName(f)[0] != '_').Order(StringComparer.Ordinal).Select(Read).Where(g => Has(g.Title, o.GetValueOrDefault("jeu"))).ToList();
        var results = new ConcurrentBag<Result>(); var jobs = new List<(Game G, Test T, string Core, string Rom, Lazy<string?> Ready)>(); int n = 0;
        foreach (var g in games)
        {
            var rom = g.Code == "" ? "" : known.FirstOrDefault(k => k.Id == (g.Code, g.Megabytes)).File; var sav = g.Save == "" ? "" : Path.Combine(saves, g.Save);
            // La sauvegarde n'est fabriquée qu'une fois, par le premier essai du jeu qui en a besoin.
            var ready = new Lazy<string?>(() =>
            {
                if (rom == null) return $"ROM {g.Code} de {g.Megabytes} Mo absente de {roms}"; if (g.With != "" && !known.Any(k => k.Id.Item1 == g.With)) return $"ROM {g.With} absente de {roms}"; if (sav == "" || File.Exists(sav)) return null; if (g.Prepare == null) return $"sauvegarde absente : {sav}";
                var r = Play(g, g.Prepare, g.Cores[0], rom, "préparer"); if (r.State == "OK" && Directory.GetFiles(root, "depart.sav", SearchOption.AllDirectories).FirstOrDefault(f => f.Contains(Slug(g.Title))) is { } made) File.Copy(made, sav);
                return File.Exists(sav) ? null : $"la sauvegarde de départ n'a pas pu être fabriquée. {r.Detail}";
            });
            foreach (var t in g.Tests.Where(t => Has(t.Name, o.GetValueOrDefault("essai")))) foreach (var c in t.Cores ?? g.Cores) jobs.Add((g, t, c, rom!, ready));
        }
        if (jobs.Count == 0) { Console.WriteLine("Aucun essai ne correspond."); return 2; }
        // Un essai prend autant de places qu'il ouvre de jeux : un combat à deux en ouvre deux dans le même banc.
        int places = int.Parse(o.GetValueOrDefault("deux", "2")), free = places; var door = new object();
        Parallel.ForEach(Partitioner.Create(jobs, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = places }, j =>
        {
            int need = Math.Min(places, j.T.Plays.Count * ((j.T.Bench ?? j.G.Bench).StartsWith("duo") ? 2 : 1)); lock (door) { while (free < need) Monitor.Wait(door); free -= need; }
            try { var why = j.Ready.Value; results.Add(why != null ? new(j.G, j.T, j.Core, why.StartsWith("la ") ? "RATÉ" : "NON FAIT", why, 0) : Play(j.G, j.T, j.Core, j.Rom, $"{Interlocked.Increment(ref n):00}")); }
            finally { lock (door) { free += need; Monitor.PulseAll(door); } }
        });

        foreach (var g in games)
        {
            var mine = results.Where(r => r.Game == g).OrderBy(r => g.Tests.IndexOf(r.Test)).ThenBy(r => r.Core).ToList(); if (mine.Count == 0) continue;
            int good = mine.Count(r => r.State == "OK"); Console.WriteLine($"{(good == mine.Count ? "OK      " : mine.Any(r => r.State == "RATÉ") ? "RATÉ    " : "NON FAIT")} {g.Title} : {good}/{mine.Count}");
            foreach (var group in mine.Where(r => r.State != "OK").GroupBy(r => (r.State, r.Detail))) Console.WriteLine($"   {group.Key.State} {string.Join(", ", group.Select(r => $"{r.Test.Name}{(r.Core == "" ? "" : $" ({r.Core})")}").Distinct())}\n      {group.Key.Detail.Replace("\n", "\n      ")}");
        }
        int bad = results.Count(r => r.State == "RATÉ"), missing = results.Count(r => r.State == "NON FAIT"); Console.WriteLine($"{results.Count - bad - missing} réussis, {bad} ratés, {missing} non faits en {clock.Elapsed.TotalSeconds:F0} s{(bad > 0 || kept != null ? $" ; sorties dans {root}" : "")}");
        if (o.ContainsKey("temps")) foreach (var r in results.OrderByDescending(r => r.Seconds)) Console.WriteLine($"   {r.Seconds,5:F1} s {r.Game.Title} : {r.Test.Name} {r.Core}");
        if (bad == 0 && kept == null) try { Directory.Delete(root, true); } catch (IOException) { }
        return bad > 0 ? 1 : missing > 0 ? 2 : 0;

        Result Play(Game g, Test t, string core, string rom, string id)
        {
            var time = Stopwatch.StartNew(); var work = Path.Combine(root, $"{id}-{Slug(g.Title)}-{Slug(t.Name)}-{core}"); Directory.CreateDirectory(work);
            string Fill(string s) => s.Replace("{roms}", roms).Replace("{rom}", rom).Replace("{moteurs}", cores).Replace("{moteur}", core).Replace("{work}", work).Replace("{herbes}", g.Grass == "" ? "free" : "go " + g.Grass).Replace("{sauvegardes}", saves).Replace("{sav}", Path.Combine(saves, g.Save));
            var runs = t.Plays.Select((script, i) => Launch([.. (t.Bench ?? g.Bench).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Fill), Fill(script)], cores, Path.Combine(work, $"donnees{i}"))).ToList();
            bool late = false; foreach (var r in runs) { int left = Math.Max(1, t.Seconds * 1000 - (int)time.ElapsedMilliseconds); if (!r.Process.WaitForExit(left)) { late = true; r.Process.Kill(true); } r.Process.WaitForExit(); }
            var text = string.Join("\n", runs.Select(r => { lock (r.Text) return r.Text.ToString(); })); File.WriteAllText(Path.Combine(work, "sortie.txt"), text); foreach (var r in runs) r.Process.Dispose();
            var fault = late ? $"pas fini en {t.Seconds} s" : Judge(t, text);
            return new(g, t, core, fault == null ? "OK" : "RATÉ", fault == null ? "" : $"{fault}\nfin de la sortie :\n{string.Join("\n", text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(l => !Noise.IsMatch(l)).TakeLast(6).Select(l => l.Length > 200 ? l[..200] + "…" : l.TrimEnd()))}", time.Elapsed.TotalSeconds);
        }
    }

    static string Slug(string s) => Regex.Replace(s, @"[^\w-]+", "_");

    static string? Judge(Test t, string text)
    {
        if (Broken.Match(text) is { Success: true } b) return "erreur : " + text[b.Index..].Split('\n')[0].Trim(); int from = 0;
        foreach (var (kind, pattern) in t.Checks)
        {
            if (kind == "attend") { var m = new Regex(pattern, RegexOptions.Multiline).Match(text, from); if (!m.Success) return $"attendu, pas trouvé : {pattern}"; from = m.Index + m.Length; }
            else if (kind == "refuse") { if (Regex.Match(text, pattern, RegexOptions.Multiline) is { Success: true } m) return $"ne devait pas arriver : {m.Value.Trim()}"; }
            else
            {
                var p = pattern.Split(' ', 2); int want = int.Parse(p[0].TrimStart('>', '=')), got = Regex.Matches(text, p[1], RegexOptions.Multiline).Count;
                if (p[0].StartsWith(">=") ? got < want : got != want) return $"{got} fois au lieu de {p[0]} : {p[1]}";
            }
        }
        return t.Checks.Count == 0 ? "cet essai ne vérifie rien" : null;
    }

    static (Process Process, StringBuilder Text) Launch(string[] args, string cores, string data)
    {
        // « ui: » en tête du banc : la vraie application, hors de l'écran.
        bool ui = args[0] == "ui"; var exe = ui ? Path.Combine(AppContext.BaseDirectory.Replace("PokeCoop.Lab", "PokeCoop.UiLab").Replace("net8.0" + Path.DirectorySeparatorChar, "net8.0-windows" + Path.DirectorySeparatorChar), "PokeCoop.UiLab.exe") : Environment.ProcessPath!;
        var info = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var a in ui ? args[1..] : args) info.ArgumentList.Add(a);
        // Jamais les vraies parties du joueur.
        info.Environment["POKECOOP_CORES"] = cores; info.Environment["POKECOOP_DATA"] = data;
        var p = Process.Start(info)!; var text = new StringBuilder();
        void Add(object _, DataReceivedEventArgs e) { if (e.Data != null) lock (text) text.Append(e.Data).Append('\n'); }
        p.OutputDataReceived += Add; p.ErrorDataReceived += Add; p.BeginOutputReadLine(); p.BeginErrorReadLine(); return (p, text);
    }

    static (string, int) Header(string file)
    {
        using var f = File.OpenRead(file); var b = new byte[4]; f.Position = Path.GetExtension(file).Equals(".nds", StringComparison.OrdinalIgnoreCase) ? 0x0C : 0xAC;
        return f.ReadAtLeast(b, 4, false) == 4 ? (Encoding.ASCII.GetString(b), (int)(f.Length >> 20)) : ("", 0);
    }
    static bool Has(string text, string? part) => string.IsNullOrEmpty(part) || System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, part, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;

    static Game Read(string file)
    {
        var g = new Game { Title = Path.GetFileNameWithoutExtension(file) }; Test? t = null; var lines = new List<string>();
        foreach (var l in File.ReadAllLines(file)) if (l.StartsWith("  ") && lines.Count > 0) lines[^1] += " " + l.Trim(); else if (l.Trim() is { Length: > 0 } s && s[0] != '#') lines.Add(s);
        foreach (var l in lines)
        {
            if (l[0] == '[') { t = new(l.Trim('[', ']')); if (t.Name == "préparer") g.Prepare = t; else g.Tests.Add(t); continue; }
            int i = l.IndexOf(':'); var (k, v) = i < 0 ? ("", l) : (l[..i], l[(i + 1)..].Trim());
            switch (k)
            {
                case "titre" when t == null: g.Title = v; break;
                case "rom" when t == null: { var p = v.Split(' '); (g.Code, g.Megabytes) = (p[0], int.Parse(p[1])); break; }
                case "avec" when t == null: g.With = v; break;
                case "sauvegarde" when t == null: g.Save = v; break;
                case "options" when t == null: g.Options = v; break;
                case "herbes" when t == null: g.Grass = v; break;
                case "commun" when t == null:
                {
                    var all = Read(Path.Combine(Path.GetDirectoryName(file)!, "_commun.txt")); foreach (var x in all.Tests) x.Bench = all.Bench.Replace("{rom}", $"{{rom}} {g.Options}".TrimEnd());
                    foreach (var word in v.Split(' ', StringSplitOptions.RemoveEmptyEntries)) { var mine = all.Tests.Where(x => x.Name.StartsWith(word + " : ")).ToList(); if (mine.Count == 0) throw new InvalidDataException($"{Path.GetFileName(file)} : essai commun inconnu : {word}"); g.Tests.AddRange(mine); }
                    break;
                }
                case "moteurs": if (t == null) g.Cores = v.Split(' '); else t.Cores = v.Split(' '); break;
                case "banc": if (t == null) g.Bench = v; else t.Bench = v; break;
                case "joue" when t != null: t.Plays.Add(v); break;
                case "duree" when t != null: t.Seconds = int.Parse(v); break;
                case "attend" or "refuse" or "compte" when t != null: _ = k == "compte" ? null : new Regex(v); t.Checks.Add((k, v)); break;
                default: throw new InvalidDataException($"{Path.GetFileName(file)} : ligne incomprise : {l}");
            }
        }
        return g;
    }
}
