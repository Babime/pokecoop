using PokeCoop.Bank;

internal static class KantoBank
{
    public static void Check(string input, string output, string romPath)
    {
        File.Copy(input, output, true);
        var save = SaveSession.Open(output, romPath: romPath);
        if (save.IsReadOnly || save.Party.Count < 2)
            throw new InvalidDataException(save.ReadOnlyReason ?? "Deux Pokémon sont nécessaires.");

        var bank = new PokemonBank(Path.Combine(Path.GetDirectoryName(output)!, "banque-" + Path.GetFileNameWithoutExtension(output)));
        var mon = save.Party[^1];
        int box = save.Boxes.ToList().FindIndex(b => b.Slots.Any(slot => slot == null));
        if (box < 0) throw new InvalidDataException("Aucune place libre au PC.");
        int slot = save.Boxes[box].Slots.ToList().FindIndex(mon => mon == null);
        var partySlot = new SlotRef(save.Id, -1, save.Party.Count - 1);
        var boxSlot = new SlotRef(save.Id, box, slot);
        var transaction = new BankTransaction(bank, save);
        Check(transaction.Move(partySlot, SlotRef.Bank(0, 0)));
        Check(transaction.Move(SlotRef.Bank(0, 0), boxSlot));
        Check(transaction.Commit());

        var reopened = SaveSession.Open(output, romPath: romPath);
        if (reopened.IsReadOnly || reopened.Party.Count != partySlot.Slot ||
            reopened.Boxes[box].Slots[slot] is not { } stored || stored.Species != mon.Species || stored.Nickname != mon.Nickname)
            throw new InvalidDataException("Le Pokémon déplacé ne se retrouve pas au PC.");
        Console.WriteLine($"{reopened.Game} : {stored.SpeciesName} déplacé au PC, {reopened.Party.Count} Pokémon dans l'équipe.");
    }

    static void Check(BankResult result)
    {
        if (!result.Success) throw new InvalidOperationException(result.Error);
    }
}
