using System.IO.Compression;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Net;
using PokeCoop.Core.Roms;
using PokeCoop.Core.Storage;
using Xunit;
namespace PokeCoop.Tests;

public sealed class CoreTests : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("pokecoop-é").FullName; public void Dispose() => Directory.Delete(_d, true);
    string P(string n) => Path.Combine(_d, n);

    [Fact] public void Une_sauvegarde_remplacee_garde_une_copie()
    {
        var s = new SaveStore(P("s")); s.Save([1, 2, 3]); s.Save([4, 5, 6]); Assert.Equal([4, 5, 6], s.Load()); Assert.Equal([1, 2, 3], File.ReadAllBytes(Assert.Single(s.Backups()))); Assert.Empty(Directory.GetFiles(P("s"), "*.tmp"));
    }
    [Fact] public void Un_dsv_perd_son_pied_et_la_reprise_est_oubliee()
    {
        var foot = new byte[SaveStore.DsvFooter]; "|-DESMUME SAVE-|"u8.CopyTo(foot.AsSpan(SaveStore.DsvFooter - 16)); File.WriteAllBytes(P("a.dsv"), [.. new byte[] { 9, 8, 7, 6 }, .. foot]);
        var s = new SaveStore(P("s")); s.Save([1]); File.WriteAllBytes(s.ResumePath("desmume"), [1]); s.Import(P("a.dsv")); Assert.Equal([9, 8, 7, 6], s.Load()); Assert.False(File.Exists(s.ResumePath("desmume")));
    }
    [Fact] public void Un_mauvais_fichier_ne_touche_pas_la_sauvegarde()
    {
        var s = new SaveStore(P("s")); s.Save([1, 2]); File.WriteAllBytes(P("vide.sav"), []); File.WriteAllBytes(P("x.state"), [1]); Assert.Throws<InvalidDataException>(() => s.Import(P("vide.sav"))); Assert.Throws<InvalidDataException>(() => s.Import(P("x.state"))); Assert.Equal([1, 2], s.Load());
    }
    [Fact] public void Une_rom_en_zip_est_reconnue()
    {
        var rom = new byte[0x8000]; new byte[] { 0x24, 0xFF, 0xAE, 0x51 }.CopyTo(rom, 4); "POKEMON FIREBPRE01"u8.CopyTo(rom.AsSpan(0xA0)); rom[0xB2] = 0x96;
        using (var z = ZipFile.Open(P("jeu.zip"), ZipArchiveMode.Create)) { using (var w = z.CreateEntry("lisez-moi.txt").Open()) w.WriteByte(1); using var s = z.CreateEntry("../../Rouge.gba").Open(); s.Write(rom); }
        var path = RomFile.Unpack(P("jeu.zip"), P("roms")); Assert.StartsWith(P("roms"), Path.GetFullPath(path)); var id = RomFile.Identify(path); Assert.Equal((GameSystem.GameBoyAdvance, "BPRE"), (id.System, id.GameCode)); Assert.Equal(40, id.Sha1.Length);
    }
    [Fact] public void Un_fichier_quelconque_n_est_pas_un_jeu() { File.WriteAllText(P("a.gba.txt"), "bonjour"); Assert.ThrowsAny<Exception>(() => RomFile.Identify(P("a.gba.txt"))); }
    [Fact] public void L_image_en_direct_revient_a_l_identique_ou_presque()
    {
        var r = new Random(2); var e = new FrameEncoder(); var d = new FrameDecoder(); var px = new int[240 * 160];
        for (int f = 0; f < 12; f++)
        {
            for (int k = 0; k < 900; k++) px[r.Next(px.Length)] = unchecked((int)0xFF000000) | r.Next(1 << 24); var m = e.Encode(px, 240, 160, f == 0); if (m == null) continue; Assert.True(d.Decode(m)); Assert.Equal((240, 160), (d.Width, d.Height));
            for (int i = 0; i < px.Length; i++) for (int s = 0; s < 24; s += 8) Assert.InRange(Math.Abs((px[i] >> s & 255) - (d.Pixels[i] >> s & 255)), 0, 8);
        }
    }
    [Fact] public void Une_image_abimee_est_refusee_sans_planter()
    {
        var e = new FrameEncoder(); var px = new int[240 * 160]; new Random(3).NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(px.AsSpan())); var m = e.Encode(px, 240, 160, true)!; var r = new Random(4); var d = new FrameDecoder();
        for (int i = 0; i < 300; i++) { var x = m[..r.Next(m.Length)]; for (int k = 0; k < 4 && x.Length > 0; k++) x[r.Next(x.Length)] = (byte)r.Next(256); d.Decode(x); }
    }
    [Fact] public void Les_touches_font_l_aller_retour() { var i = new InputState(PadButtons.A | PadButtons.Up, true, 200, 190); Span<byte> b = stackalloc byte[InputState.Size]; i.Write(b); Assert.Equal(i, InputState.Read(b)); Assert.Equal(PadButtons.A | PadButtons.Up | PadButtons.B, i.Merge(new(PadButtons.B)).Buttons); }
}
