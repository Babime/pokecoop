using System.Buffers.Binary;
using PKHeX.Core;

namespace PokeCoop.Bank.Tests;

/// <summary>Cartouche et sauvegarde fabriquées : aucune donnée du jeu.</summary>
public sealed class RadicalRedBankTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("pkbank-rr-").FullName;
    readonly string _rom, _sav;
    readonly PokemonBank _bank;
    static readonly int[] Sizes = [0xF24, 0xFF0, 0xFF0, 0xFF0, 0xD98, 0xFF0, 0xFF0, 0xFF0, 0xFF0, 0xFF0, 0xFF0, 0xFF0, 0xFF0, 0x450];
    public void Dispose() => Directory.Delete(_dir, true);

    static void P32(Span<byte> b, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b, v);
    static void P16(Span<byte> b, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)v);
    static byte[] Text(string s) => [.. s.Select(c => (byte)(c == ' ' ? 0 : char.IsUpper(c) ? c + 122 : c + 116)), 0xFF];

    static byte[] Mon(int species, string nick, byte level = 10)
    {
        var m = new byte[100];
        P32(m, 0x1000u + (uint)species); P32(m.AsSpan(4), 0x12345678); Text(nick).CopyTo(m, 8); m[0x12] = 2; m[0x13] = 2;
        P16(m.AsSpan(0x20), species); P32(m.AsSpan(0x24), 1000); P16(m.AsSpan(0x2C), 33); P16(m.AsSpan(0x2E), 1000); P16(m.AsSpan(0x32), 513);
        for (int i = 0; i < 6; i++) m[0x38 + i] = (byte)(i + 1);
        P32(m.AsSpan(0x48), 0x3FFFFFFF); m[84] = level; P16(m.AsSpan(86), 30); P16(m.AsSpan(88), 30);
        return m;
    }

    static void Sum(byte[] s)
    {
        for (int k = 0; k < 28; k++)
        {
            var b = s.AsSpan(k * 4096, 4096); if (BinaryPrimitives.ReadUInt32LittleEndian(b[0xFF8..]) != 0x08012025) continue; uint sum = 0;
            for (int i = 0; i < Sizes[BinaryPrimitives.ReadUInt16LittleEndian(b[0xFF4..])]; i += 4) sum += BinaryPrimitives.ReadUInt32LittleEndian(b[i..]);
            P16(b[0xFF6..], (ushort)(sum + (sum >> 16)));
        }
    }

    public RadicalRedBankTests()
    {
        _rom = Path.Combine(_dir, "jeu.gba"); _sav = Path.Combine(_dir, "partie.sav");
        using (var f = File.Create(_rom))
        {
            void At(long at, params byte[] b) { f.Position = at; f.Write(b); }
            void Word(long at, uint v) { var b = new byte[4]; P32(b, v); At(at, b); }
            f.SetLength(1 << 25); At(0xAC, "BPRE"u8.ToArray());
            foreach (var (at, v) in new[] { (0x144, 0x08900000u), (0x1BC, 0x097B98ECu), (0x1C0, 0x090E32C0u), (0x1C8, 0x093C0000u), (0x1148930, 0x02029318u), (0x114897C, 0x0203CB44u), (0x1148988, 0x02027434u), (0x1148990, 0x02024638u) }) Word(at, v);
            At(0x900000 + 11 * 1200, Text("Nymble")); At(0x18218F0 + 2 * 1199, 0x97, 0x03); // n° 919
            At(0x17B98EC + 28 * 1200 + 6, 6, 23); At(0x10EEEDC + 17 * 33, Text("Tackle")); At(0x10EEEDC + 17 * 1000, Text("Attaque neuve"));
            for (int n = 1; n <= 101; n++) Word(0x115514C + 4 * n, (uint)(n * n * n));
        }
        var s = new byte[0x20010]; Array.Fill(s, (byte)0xFF, 0, 28 * 4096); Array.Fill(s, (byte)7, 0x20000, 16); // horloge de mGBA
        for (int id = 0; id < 14; id++)
        {
            var b = s.AsSpan((14 + (id + 5) % 14) * 4096, 4096); b.Clear(); P16(b[0xFF4..], id); P32(b[0xFF8..], 0x08012025); P32(b[0xFFC..], 1);
            if (id == 0) Text("TEST").CopyTo(b); if (id == 1) { b[0x34] = 2; Mon(1200, "UN").CopyTo(b[0x38..]); Mon(1200, "DEUX").CopyTo(b[0x9C..]); }
        }
        Sum(s); File.WriteAllBytes(_sav, s); _bank = new(Path.Combine(_dir, "banque"));
    }

    static void Ok(BankResult r) => Assert.True(r.Success, r.Error);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 10)]   // à cheval sur deux secteurs
    [InlineData(18, 29)]
    [InlineData(19, 0)]   // données ajoutées par le hack
    [InlineData(21, 29)]
    [InlineData(23, 29)]
    [InlineData(24, 29)]
    public void Aller_retour_sans_toucher_au_reste(int box, int slot)
    {
        var original = File.ReadAllBytes(_sav); var save = SaveSession.Open(_sav, null, _rom);
        Assert.Null(save.ReadOnlyReason); Assert.Equal(("TEST", "Radical Red", 25, 2), (save.TrainerName, save.Game, save.Boxes.Count, save.Party.Count));
        var mon = save.Party[1]; Assert.Equal((919, 10, "DEUX"), (mon.Species, mon.Level, mon.Nickname)); Assert.Equal(["Insecte", "Fée"], mon.Types); Assert.Contains("Charge", mon.Moves); Assert.Contains("Attaque neuve", mon.Moves);
        Assert.Contains("Nymble", Mons.ExportShowdown(mon));

        var tx = new BankTransaction(_bank, save); Ok(tx.Move(SlotRef.Party(save, 1), SlotRef.Pc(save, box, slot))); Ok(tx.Commit());
        save = SaveSession.Open(_sav, null, _rom); Assert.Single(save.Party);
        Assert.Equal((box, slot), save.Boxes.SelectMany((b, i) => b.Slots.Select((m, k) => (m, i, k))).Where(x => x.m != null).Select(x => (x.i, x.k)).Single());
        // 58 octets de la boîte, 100 de l'équipe, son compteur, et deux octets de contrôle par secteur : rien d'autre.
        var now = File.ReadAllBytes(_sav); int changed = now.Zip(original).Count(p => p.First != p.Second); Assert.InRange(changed, 20, 58 + 100 + 1 + 2 * 5); Assert.Equal(original[^16..], now[^16..]); Assert.Equal(original[..(14 * 4096)], now[..(14 * 4096)]);

        // Par la banque, puis par un code envoyé à un ami.
        tx = new(_bank, save); Ok(tx.Move(SlotRef.Pc(save, box, slot), SlotRef.Bank(0, 3))); Ok(tx.Commit());
        Assert.Equal("DEUX", new PokemonBank(Path.Combine(_dir, "banque")).Get(0, 3)!.Nickname);
        var got = _bank.Receive(_bank.Send(0, 3)); Assert.Equal(mon with { RawData = got.Mon.RawData, IVs = got.Mon.IVs, EVs = got.Mon.EVs, Moves = got.Mon.Moves, Types = got.Mon.Types }, got.Mon);
        tx = new(_bank, save); int at = _bank.GetBox(0).Slots.ToList().FindIndex(m => m != null);
        Assert.Contains("prends-le au PC", tx.Move(SlotRef.Bank(0, at), SlotRef.Party(save, 1)).Error);
        Ok(tx.Move(SlotRef.Bank(0, at), SlotRef.Pc(save, box, slot))); Ok(tx.Commit()); Assert.Equal(now, File.ReadAllBytes(_sav));
    }

    [Fact]
    public void Les_autres_jeux_ne_se_melangent_pas()
    {
        var emerald = SaveSession.Open(Saves.Create(_dir, GameVersion.E, "e.sav")); var save = SaveSession.Open(_sav, null, _rom); var tx = new BankTransaction(_bank, emerald, save);
        Assert.Contains("ne peut pas entrer", tx.Move(SlotRef.Party(emerald, 1), SlotRef.Pc(save, 0, 0)).Error);
        Assert.Contains("vient de Radical Red", tx.Move(SlotRef.Party(save, 1), SlotRef.Pc(emerald, 0, 0)).Error);
        Assert.False(tx.HasChanges);
    }

    [Fact]
    public void Une_case_illisible_ou_une_ROM_absente_interdit_l_ecriture()
    {
        var s = File.ReadAllBytes(_sav); int sector = (14 + (5 + 5) % 14) * 4096; P16(s.AsSpan(sector + 4 + 0x1C), 2000); Sum(s); File.WriteAllBytes(_sav, s);
        var save = SaveSession.Open(_sav, null, _rom); Assert.True(save.IsReadOnly); Assert.Single(Mons.CheckBadEggs(save)); Assert.False(new BankTransaction(_bank, save).Move(SlotRef.Party(save, 1), SlotRef.Bank(0, 0)).Success);
        s[14 * 4096 + 5]++; File.WriteAllBytes(_sav, s); Assert.Throws<BankException>(() => SaveSession.Open(_sav, null, _rom));
    }
}
