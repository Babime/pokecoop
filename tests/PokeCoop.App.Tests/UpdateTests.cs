using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using PokeCoop.App.Services;
using Velopack;
using Velopack.Locators;
namespace PokeCoop.App.Tests;

public sealed class UpdateTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("pokecoop-maj").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    string App(bool updater, bool portable)
    {
        var app = Path.Combine(_dir, "current"); Directory.CreateDirectory(app); if (updater) File.WriteAllText(Path.Combine(_dir, "Update.exe"), ""); if (portable) File.WriteAllText(Path.Combine(_dir, ".portable"), ""); return app + Path.DirectorySeparatorChar;
    }

    [Fact] public void Les_parties_portables_ne_vont_jamais_dans_le_dossier_remplace_par_une_mise_a_jour() => Assert.Equal(_dir, AppState.PortableRoot(App(true, true)));
    [Fact] public void Une_copie_installee_ne_garde_rien_dans_son_dossier() => Assert.Null(AppState.PortableRoot(App(true, false)));
    [Fact] public void Un_ancien_zip_garde_ses_parties_a_cote_du_programme() { var app = App(false, false); Assert.Equal(app.TrimEnd(Path.DirectorySeparatorChar), AppState.PortableRoot(app)); Assert.Equal(_dir, AppState.PortableRoot(_dir)); }

    [Fact] public void La_version_d_un_autre_joueur_est_comparee_sans_risque()
    {
        var v = Version.Parse(Updates.Current); Assert.True(v > new Version(0, 1, 0));
        Assert.Equal(0, Updates.Compare(Updates.Current)); Assert.True(Updates.Compare("0.1.0") < 0); Assert.True(Updates.Compare($"{v.Major}.{v.Minor}.{v.Build + 1}") > 0); Assert.True(Updates.Compare($"{v.Major}.{v.Minor + 10}.0") > 0);
        foreach (var bad in new[] { null, "", "1.2", "abc", "1.2.3-beta", "-1.0.0", new string('9', 400) }) Assert.Equal(0, Updates.Compare(bad));
    }
    [Fact] public void Les_notes_de_version_deviennent_du_texte_simple()
    {
        Assert.Equal("• MultiXP de l'hôte\n• Mise à jour en un clic\nBon jeu !", Updates.PlainNotes("# PokeCoop 0.2.0\r\n\r\n- **MultiXP** de l'hôte\r\n* Mise à jour en un `clic`\r\n\r\nBon jeu !\r\n"));
        Assert.Equal("", Updates.PlainNotes(null)); Assert.True(Updates.PlainNotes(new string('a', 9000)).Length < 1600);
    }

    /// <summary>Un faux site de téléchargement. Mode : ok, abimee (contenu changé), coupee (la connexion se ferme au milieu) ou figee (plus rien n'arrive).</summary>
    sealed class Site : IDisposable
    {
        readonly TcpListener _l = new(IPAddress.Loopback, 0); readonly CancellationTokenSource _end = new(); readonly byte[] _package = RandomNumberGenerator.GetBytes(3_000_000); readonly string _mode;
        public string Url => $"http://127.0.0.1:{((IPEndPoint)_l.LocalEndpoint).Port}/";
        public Site(string mode) { _mode = mode; _l.Start(); _ = Task.Run(async () => { while (!_end.IsCancellationRequested) { var c = await _l.AcceptTcpClientAsync(_end.Token); _ = Serve(c); } }); }
        async Task Serve(TcpClient c)
        {
            using var _ = c; var s = c.GetStream(); var buffer = new byte[8192]; var request = Encoding.ASCII.GetString(buffer, 0, await s.ReadAsync(buffer, _end.Token)); byte[] body;
            if (request.Contains("releases.")) body = Encoding.UTF8.GetBytes($$"""{"Assets":[{"PackageId":"Essai","Version":"9.0.0","Type":"Full","FileName":"Essai-9.0.0-full.nupkg","SHA1":"{{Convert.ToHexString(SHA1.HashData(_package))}}","SHA256":"{{Convert.ToHexString(SHA256.HashData(_package))}}","Size":{{_package.Length}},"NotesMarkdown":"- **Nouveau**"}]}""");
            else { body = [.. _package]; if (_mode == "abimee") body[1_000_000] ^= 1; }
            await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"), _end.Token);
            bool half = body.Length > 1_000_000 && _mode is ("coupee" or "figee"); await s.WriteAsync(half ? body.AsMemory(0, body.Length / 2) : body, _end.Token);
            if (half && _mode == "figee") await Task.Delay(Timeout.Infinite, _end.Token);
        }
        public void Dispose() { _end.Cancel(); _l.Stop(); }
    }
    [Theory] [InlineData("ok", null)] [InlineData("abimee", "SHA256")] [InlineData("coupee", "")] [InlineData("figee", "n'avance plus")]
    public async Task Une_mise_a_jour_incomplete_ou_abimee_n_est_jamais_gardee(string mode, string? error)
    {
        using var site = new Site(mode); var feed = new VelopackFeed(new UpdateManager(site.Url, null, new TestVelopackLocator("Essai", "1.0.0", _dir)), TimeSpan.FromSeconds(2));
        var v = await feed.Find(); Assert.Equal(("9.0.0", "• Nouveau"), (v!.Version, v.Notes)); var package = Path.Combine(_dir, "Essai-9.0.0-full.nupkg");
        var download = feed.Download(v, new Progress<double>(), default); if (await Task.WhenAny(download, Task.Delay(15_000)) != download) Assert.Fail("Le téléchargement ne rend pas la main.");
        if (error == null) { await download; Assert.True(File.Exists(package)); return; }
        Assert.Contains(error, (await Assert.ThrowsAnyAsync<Exception>(() => download)).Message); Assert.False(File.Exists(package));
    }
}
