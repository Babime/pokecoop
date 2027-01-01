using System.Buffers.Binary;
using PKHeX.Core;
using PokeCoop.Core.Roms;

namespace PokeCoop.Bank.Tests;

/// <summary>Sauvegardes fabriquées pour les tests (aucune sauvegarde de joueur).</summary>
static class Saves
{
    // PKHeX ne sait pas écrire telle quelle une sauvegarde vierge Gen 3 / Gen 4 : on pose la structure minimale.
    static byte[] Platinum()
    {
        var data = new byte[0x80000];
        foreach (var (start, size) in new[] { (0, 0xCF2C), (0xCF2C, 0x121E4) })
            foreach (var half in new[] { 0, 0x40000 })
            {
                var end = half + start + size;
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(end - 0xC), size);
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(end - 8), 0x20060623);
            }
        return data;
    }

    static byte[] Emerald()
    {
        var data = new byte[0x20000];
        for (int sector = 0; sector < 28; sector++)
        {
            var footer = data.AsSpan(sector * 0x1000 + 0xFF4);
            BinaryPrimitives.WriteUInt16LittleEndian(footer, (ushort)(sector % 14));
            BinaryPrimitives.WriteUInt32LittleEndian(footer[4..], 0x08012025);
        }
        return data;
    }

    static SaveFile Blank(GameVersion v) => v switch
    {
        GameVersion.Pt => new SAV4Pt(Platinum()),
        GameVersion.E => new SAV3E(Emerald()),
        _ => SaveUtil.GetBlankSAV(v, "Test", LanguageID.English),
    };

    public static PKM Mon(SaveFile sav, ushort species, bool egg = false, ushort move = 33)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.PID = 0x1000u + species;
        pk.Language = 2;
        pk.Version = sav.Version;
        pk.CurrentLevel = 20;
        pk.Move1 = move;
        pk.Nickname = $"MON{species}";
        pk.OriginalTrainerName = "Test";
        pk.Ball = 4;
        pk.IsEgg = egg;
        pk.RefreshChecksum();
        return pk;
    }

    public static string Create(string dir, GameVersion v, string name, PKM[]? party = null, PKM[]? box = null,
        ushort[]? species = null, bool dsv = false)
    {
        var sav = Blank(v);
        sav.OT = "Test";
        party ??= (species ?? [25, 1]).Select(s => Mon(sav, s)).ToArray();
        for (int i = 0; i < party.Length; i++)
        {
            party[i].ResetPartyStats();
            sav.SetPartySlotAtIndex(party[i], i);
        }
        for (int i = 0; i < (box?.Length ?? 0); i++) sav.SetBoxSlotAtIndex(box![i], 0, i);
        var bytes = sav.Write().ToArray();
        if (dsv)
        {
            var footer = new byte[122];
            Array.Fill(footer, (byte)'x');
            "|-DESMUME SAVE-|"u8.CopyTo(footer.AsSpan(122 - 16));
            bytes = [.. bytes, .. footer];
        }
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public static PKM Make(GameVersion v, ushort species, bool egg = false, ushort move = 33) => Mon(Blank(v), species, egg, move);
}

public sealed class BankTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("pkbank-").FullName;
    string BankDir => Path.Combine(_dir, "bank");
    public void Dispose() => Directory.Delete(_dir, true);

    static void Ok(BankResult r) => Assert.True(r.Success, r.Error);
    static void Refused(BankResult r, string fragment)
    {
        Assert.False(r.Success);
        Assert.Contains(fragment, r.Error);
    }

    /// <summary>Nombre d'exemplaires d'une espèce dans tous les fichiers.</summary>
    int Count(PokemonBank bank, ushort species, params string[] saves) =>
        bank.Boxes.SelectMany(b => b.Slots).Count(m => m?.Species == species) +
        saves.Select(p => SaveSession.Open(p)).Sum(s => s.Party.Count(m => m.Species == species) +
            s.Boxes.SelectMany(b => b.Slots).Count(m => m?.Species == species));

    [Theory]
    [InlineData(GameVersion.RD, 20)]
    [InlineData(GameVersion.C, 20)]
    [InlineData(GameVersion.E, 30)]
    [InlineData(GameVersion.Pt, 30)]
    [InlineData(GameVersion.B2, 30)]
    public void RoundTrip(GameVersion version, int slots)
    {
        // Gen 1/2 : PKHeX ne reconnaît une sauvegarde vierge que si la liste de la boîte courante est écrite.
        var path = Saves.Create(_dir, version, "a.sav", box: (version is GameVersion.RD or GameVersion.C) ? new[] { Saves.Make(version, 4) } : null);
        var bank = new PokemonBank(BankDir);
        Assert.Equal(30, bank.BoxCount);
        var save = SaveSession.Open(path);
        Assert.False(save.IsReadOnly, save.ReadOnlyReason);
        Assert.Equal(slots, save.Boxes[0].Slots.Count);
        var before = save.Party[1];

        var tx = new BankTransaction(bank, save);
        var file = File.ReadAllBytes(path);
        Ok(tx.Move(SlotRef.Party(save, 1), SlotRef.Bank(0, 5)));
        Assert.Equal(file, File.ReadAllBytes(path)); // rien avant Commit
        Ok(tx.Commit());
        Assert.Single(save.Party);
        Assert.Equal(before.RawData, new PokemonBank(BankDir).Get(0, 5)!.RawData);
        Assert.Equal("Bulbizarre", bank.Get(0, 5)!.SpeciesName);
        Assert.Equal(["Plante", "Poison"], bank.Get(0, 5)!.Types);
        Assert.Contains("Bulbasaur", Mons.ExportShowdown(bank.Get(0, 5)!));

        Ok(tx.Move(SlotRef.Bank(0, 5), SlotRef.Pc(save, 1, 3)));
        Ok(tx.Commit());
        var reread = SaveSession.Open(path);
        Assert.False(reread.IsReadOnly);
        Assert.Contains(reread.Boxes[1].Slots, m => m?.Species == 1);
        Assert.Null(bank.Get(0, 5));
        Assert.Empty(Mons.CheckBadEggs(reread));

        var box = reread.Boxes[1].Slots.ToList().FindIndex(m => m != null); // Gen 1/2 : les boîtes sont compactées
        tx = new BankTransaction(bank, reread);
        Ok(tx.Move(SlotRef.Pc(reread, 1, box), SlotRef.Party(reread, 5)));
        Ok(tx.Commit());
        Assert.Equal([25, 1], reread.Party.Select(m => (int)m.Species));
    }

    /// <summary>Noir 2 avec tous les Pokémon : la banque ne lit ni n'écrit rien, ROM connue ou non.</summary>
    [Fact]
    public void Les_parties_avec_tous_les_Pokémon_sont_refusées_avant_toute_lecture()
    {
        var path = Saves.Create(_dir, GameVersion.B2, "tous.sav", species: [25]); var rom = Path.Combine(_dir, "copie.nds"); var head = new byte[0x200]; "IREO"u8.CopyTo(head.AsSpan(12)); File.WriteAllBytes(rom, head);
        Assert.Single(SaveSession.Open(path, romPath: rom).Party);                                     // Noir 2 ordinaire : comme avant
        Noir2Copie.Mark.CopyTo(head.AsSpan(Noir2Copie.MarkAt)); File.WriteAllBytes(rom, head);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))                        // la lire échouerait autrement
            Assert.Equal(Noir2Copie.NoBank, Assert.Throws<BankException>(() => SaveSession.Open(path, romPath: rom)).Message);

        var grown = new byte[1 << 20]; File.ReadAllBytes(path).CopyTo(grown, 0); "B2DEXEXT"u8.CopyTo(grown.AsSpan(0x80000)); File.WriteAllBytes(path, grown);
        Assert.Equal(Noir2Copie.NoBank, Assert.Throws<BankException>(() => SaveSession.Open(path)).Message); Assert.Equal(grown, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".bak"));
    }

    [Fact]
    public void SendToFriend()
    {
        var save = SaveSession.Open(Saves.Create(_dir, GameVersion.Pt, "a.sav", species: [25, 133]), "graine-42");
        var bank = new PokemonBank(BankDir); var tx = new BankTransaction(bank, save);
        Ok(tx.Move(SlotRef.Party(save, 0), SlotRef.Bank(0, 7))); Ok(tx.Commit()); var before = bank.Get(0, 7)!;

        var code = bank.Send(0, 7); Assert.Null(bank.Get(0, 7)); Assert.Null(new PokemonBank(BankDir).Get(0, 7));
        Assert.Throws<BankException>(() => bank.Send(0, 7));

        var friend = new PokemonBank(Path.Combine(_dir, "ami"));
        foreach (var bad in new[] { "", "bonjour", "PKC1-", code[..^6], code[..40] + "A" + code[41..], "PKC1-" + new string('A', 300) }) if (bad != code) Assert.Throws<BankException>(() => friend.Receive(bad));
        Assert.Null(friend.Get(2, 0));
        var (mon, box) = friend.Receive("  " + code[..50] + "\n" + code[50..], 2); Assert.Equal((25, 2), (mon.Species, box)); // une messagerie coupe parfois la ligne
        Assert.Equal(before.RawData, new PokemonBank(Path.Combine(_dir, "ami")).Get(2, 0)!.RawData);
        Assert.Contains("déjà", Assert.Throws<BankException>(() => friend.Receive(code)).Message);

        // Il entre dans la même partie randomisée, pas dans une autre.
        var same = SaveSession.Open(Saves.Create(_dir, GameVersion.Pt, "b.sav", species: [1]), "graine-42"); var other = SaveSession.Open(Saves.Create(_dir, GameVersion.Pt, "c.sav", species: [1]));
        var t2 = new BankTransaction(friend, same, other); Assert.False(t2.Move(SlotRef.Bank(2, 0), SlotRef.Party(other, 1)).Success); Ok(t2.Move(SlotRef.Bank(2, 0), SlotRef.Party(same, 1))); Ok(t2.Commit());
        Assert.Equal(25, SaveSession.Open(same.Path).Party[1].Species);
        Assert.Equal(25, bank.Receive(code).Mon.Species); // annuler son propre envoi
    }

    [Fact]
    public void SwapUndoRedo()
    {
        var a = SaveSession.Open(Saves.Create(_dir, GameVersion.Pt, "a.sav", species: [25]));
        var b = SaveSession.Open(Saves.Create(_dir, GameVersion.Pt, "b.sav", species: [133]));
        var bank = new PokemonBank(BankDir);
        var tx = new BankTransaction(bank, a, b);

        Ok(tx.Swap(SlotRef.Party(a, 0), SlotRef.Party(b, 0)));
        Assert.Equal(133, tx.Get(SlotRef.Party(a, 0))!.Species);
        Assert.True(tx.Undo());
        Assert.Equal(25, tx.Get(SlotRef.Party(a, 0))!.Species);
        Assert.False(tx.HasChanges);
        Assert.True(tx.Redo());
        Ok(tx.Commit());
        Assert.Equal(133, SaveSession.Open(a.Path).Party[0].Species);
        Assert.Equal(25, SaveSession.Open(b.Path).Party[0].Species);
        Assert.False(tx.CanUndo);
    }

    [Fact]
    public void PartyNeverEmpty()
    {
        var sav = SaveUtil.GetBlankSAV(GameVersion.B2, "Test", LanguageID.English);
        var s = SaveSession.Open(Saves.Create(_dir, GameVersion.B2, "a.sav",
            party: [Saves.Mon(sav, 25), Saves.Mon(sav, 1, egg: true)]));
        var tx = new BankTransaction(new PokemonBank(BankDir), s);
        Refused(tx.Move(SlotRef.Party(s, 0), SlotRef.Bank(0, 0)), "équipe");
        Ok(tx.Move(SlotRef.Party(s, 1), SlotRef.Bank(0, 0)));
        Refused(tx.Move(SlotRef.Party(s, 0), SlotRef.Bank(0, 1)), "équipe");
    }

    [Fact]
    public void GenerationRules()
    {
        var gen3 = SaveSession.Open(Saves.Create(_dir, GameVersion.E, "e.sav",
            party: [Saves.Make(GameVersion.E, 25), Saves.Make(GameVersion.E, 1, move: 57), Saves.Make(GameVersion.E, 4, egg: true), Saves.Make(GameVersion.E, 7)]));
        var gen4 = SaveSession.Open(Saves.Create(_dir, GameVersion.Pt, "p.sav", species: [133]));
        var gen5 = SaveSession.Open(Saves.Create(_dir, GameVersion.B2, "n.sav", species: [152]));
        var bank = new PokemonBank(BankDir);
        var tx = new BankTransaction(bank, gen3, gen4, gen5);

        Refused(tx.Move(SlotRef.Party(gen3, 1), SlotRef.Pc(gen4, 0, 0)), "CS");
        Refused(tx.Move(SlotRef.Party(gen3, 2), SlotRef.Pc(gen4, 0, 0)), "œuf");
        var to4 = tx.Move(SlotRef.Party(gen3, 3), SlotRef.Pc(gen4, 0, 0));
        Ok(to4);
        Assert.Contains("aller simple", Assert.Single(to4.Warnings));
        Ok(tx.Move(SlotRef.Party(gen3, 0), SlotRef.Pc(gen5, 0, 0))); // 3 -> 5
        Refused(tx.Move(SlotRef.Pc(gen4, 0, 0), SlotRef.Pc(gen3, 0, 0)), "génération");
        Ok(tx.Commit());
        Assert.Equal((7, 4), ((int)gen4.Boxes[0].Slots[0]!.Species, gen4.Boxes[0].Slots[0]!.Generation));
        Assert.Equal((25, 5), ((int)gen5.Boxes[0].Slots[0]!.Species, gen5.Boxes[0].Slots[0]!.Generation));
    }

    [Fact]
    public void OriginMarker()
    {
        var random = SaveSession.Open(Saves.Create(_dir, GameVersion.Pt, "r.sav"), "graine-42");
        var normal = SaveSession.Open(Saves.Create(_dir, GameVersion.Pt, "n.sav"));
        var bank = new PokemonBank(BankDir);
        var tx = new BankTransaction(bank, random, normal);
        Ok(tx.Move(SlotRef.Party(random, 1), SlotRef.Bank(0, 0)));
        Ok(tx.Commit());
        Assert.Equal("graine-42", new PokemonBank(BankDir).Get(0, 0)!.Origin);
        Refused(tx.Move(SlotRef.Bank(0, 0), SlotRef.Pc(normal, 0, 0)), "Transfert refusé");
        Ok(tx.Move(SlotRef.Bank(0, 0), SlotRef.Pc(normal, 0, 0), allowOriginMismatch: true));
    }

    sealed class PowerCut : Exception;

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void InterruptionNeverDuplicates(int cutAt, bool gamePlayedAfter)
    {
        var a = Saves.Create(_dir, GameVersion.Pt, "a.sav", species: [25, 1]);
        var b = Saves.Create(_dir, GameVersion.Pt, "b.sav", species: [133, 4]);
        var bank = new PokemonBank(BankDir);
        var sa = SaveSession.Open(a);
        var sb = SaveSession.Open(b);
        var tx = new BankTransaction(bank, sa, sb);
        Ok(tx.Move(SlotRef.Party(sa, 1), SlotRef.Bank(0, 0)));  // A perd 1, la banque le gagne
        Ok(tx.Move(SlotRef.Party(sb, 1), SlotRef.Pc(sa, 0, 0))); // B perd 4, A le gagne

        var written = new List<string>();
        bank.BeforeReplace = (i, path) => { if (i == cutAt) throw new PowerCut(); written.Add(path); };
        Assert.Throws<PowerCut>(() => tx.Commit());

        // Avant même la reprise, aucun Pokémon n'est en double : les fichiers qui perdent sont écrits d'abord.
        var saves = new[] { SaveSession.Open(a), SaveSession.Open(b) };
        foreach (var species in new[] { 1, 4 })
            Assert.True(saves.Sum(s => s.Party.Count(m => m.Species == species) +
                s.Boxes.SelectMany(x => x.Slots).Count(m => m?.Species == species)) <= 1);
        if (cutAt > 0) Assert.Equal(b, written[0]);
        if (gamePlayedAfter)
        {
            var bytes = File.ReadAllBytes(a);
            bytes[0x30000] ^= 1;
            File.WriteAllBytes(a, bytes);
        }

        var recovered = new PokemonBank(BankDir);
        Assert.NotNull(recovered.RecoveryReport);
        Assert.Equal(1, Count(recovered, 1, a, b));
        Assert.Equal(1, Count(recovered, 4, a, b));
        // Reprise : terminée si rien n'a bougé, annulée si un jeu a été lancé entre-temps.
        Assert.Equal(gamePlayedAfter ? null : (ushort?)1, recovered.Get(0, 0)?.Species);
        Assert.Equal(gamePlayedAfter ? 2 : 1, SaveSession.Open(b).Party.Count);
        Assert.Empty(Directory.GetFiles(_dir, "*.pkbank-new", SearchOption.AllDirectories));
    }

    [Fact]
    public void DsvFooterIsKept()
    {
        var path = Saves.Create(_dir, GameVersion.Pt, "a.dsv", dsv: true);
        var footer = File.ReadAllBytes(path)[^122..];
        var save = SaveSession.Open(path);
        var tx = new BankTransaction(new PokemonBank(BankDir), save);
        Ok(tx.Move(SlotRef.Party(save, 1), SlotRef.Bank(0, 0)));
        Ok(tx.Commit());
        var after = File.ReadAllBytes(path);
        Assert.Equal(0x80000 + 122, after.Length);
        Assert.Equal(footer, after[^122..]);
    }

    [Fact]
    public void ExternalChangeBlocksCommit()
    {
        var path = Saves.Create(_dir, GameVersion.Pt, "a.sav");
        var save = SaveSession.Open(path);
        var bank = new PokemonBank(BankDir);
        var tx = new BankTransaction(bank, save);
        Ok(tx.Move(SlotRef.Party(save, 1), SlotRef.Bank(0, 0)));
        var bytes = File.ReadAllBytes(path);
        bytes[0x30000] ^= 1;
        File.WriteAllBytes(path, bytes);
        Refused(tx.Commit(), "a changé");
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Null(bank.Get(0, 0));
    }

    [Fact]
    public void ModifiedHackIsReadOnly()
    {
        var path = Saves.Create(_dir, GameVersion.E, "rr.sav");
        var bytes = File.ReadAllBytes(path);
        for (int sector = 0; sector < 28; sector++) bytes[sector * 0x1000 + 0xFF6] ^= 0x5A; // sommes d'un autre format
        File.WriteAllBytes(path, [.. bytes, .. new byte[16]]); // horloge (RTC)

        var save = SaveSession.Open(path);
        Assert.True(save.IsReadOnly);
        Assert.Contains("lecture seule", save.ReadOnlyReason);
        var tx = new BankTransaction(new PokemonBank(BankDir), save);
        Refused(tx.Move(SlotRef.Party(save, 1), SlotRef.Bank(0, 0)), "lecture seule");
        Refused(tx.Move(SlotRef.Party(save, 0), SlotRef.Pc(save, 0, 0)), "lecture seule");
    }

    [Fact]
    public void UnreadableFile()
    {
        var path = Path.Combine(_dir, "x.sav");
        File.WriteAllBytes(path, new byte[1234]);
        Assert.StartsWith("Sauvegarde non reconnue : ", Assert.Throws<BankException>(() => SaveSession.Open(path)).Message);
    }

    [Fact]
    public void RestoreAndHistoryLimit()
    {
        var a = Saves.Create(_dir, GameVersion.Pt, "a.sav");
        var b = Saves.Create(_dir, GameVersion.Pt, "b.sav", species: [133]);
        var original = File.ReadAllBytes(a);
        var originalB = File.ReadAllBytes(b);
        var bank = new PokemonBank(BankDir);
        var sa = SaveSession.Open(a);
        var sb = SaveSession.Open(b);
        var tx = new BankTransaction(bank, sa, sb);
        Ok(tx.Move(SlotRef.Party(sa, 1), SlotRef.Bank(0, 0)));
        Ok(tx.Commit());
        Ok(tx.Move(SlotRef.Bank(0, 0), SlotRef.Pc(sb, 0, 0)));
        Ok(tx.Commit());

        // Restaurer la première opération défait aussi la suivante : aucun double.
        Ok(bank.Restore(bank.History[^1]));
        Assert.Equal(original, File.ReadAllBytes(a));
        Assert.Equal(originalB, File.ReadAllBytes(b));
        Assert.Equal(1, Count(bank, 1, a, b));

        var bytes = File.ReadAllBytes(a);
        bytes[0x30000] ^= 1;
        File.WriteAllBytes(a, bytes);
        Refused(bank.Restore(bank.History[^1]), "progression");
        Ok(bank.Restore(bank.History[^1], overwriteExternalChanges: true));
        Assert.Equal(original, File.ReadAllBytes(a));

        var again = SaveSession.Open(a);
        tx = new BankTransaction(bank, again);
        Ok(tx.Move(SlotRef.Party(again, 1), SlotRef.Bank(0, 0)));
        Ok(tx.Commit());
        for (int i = 0; i < 55; i++)
        {
            Ok(tx.Move(SlotRef.Bank(0, i % 2), SlotRef.Bank(0, (i + 1) % 2)));
            Ok(tx.Commit());
        }
        Assert.Equal(PokemonBank.HistoryLimit, bank.History.Count);
    }
}
