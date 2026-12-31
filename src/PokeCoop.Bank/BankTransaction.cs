using PKHeX.Core;

namespace PokeCoop.Bank;

/// <summary>Suite de déplacements en mémoire entre la banque et des sauvegardes ; rien n'est écrit avant <see cref="Commit"/>.</summary>
public sealed class BankTransaction
{
    sealed record Change((string Container, int Box) Key, Entry?[] Before, Entry?[] After);
    sealed record Step(string Description, Change[] Changes);

    // Capacités secrètes par génération du Pokémon.
    static readonly Dictionary<int, ushort[]> Hm = new()
    {
        [3] = [15, 19, 57, 70, 127, 148, 249, 291],
        [4] = [15, 19, 57, 70, 127, 249, 250, 431, 432],
        [5] = [15, 19, 57, 70, 127, 291],
    };

    readonly PokemonBank _bank;
    readonly Dictionary<string, SaveSession> _saves = new();
    readonly Dictionary<string, int> _saveVersions = new();
    readonly Dictionary<(string, int), (Entry?[] Original, Entry?[] Current)> _state = new();
    readonly Stack<Step> _done = new(), _undone = new();
    int _bankContent;

    public BankTransaction(PokemonBank bank, params SaveSession[] saves)
    {
        _bank = bank;
        _bankContent = bank.ContentVersion;
        foreach (var save in saves)
        {
            if (!_saves.TryAdd(save.Id, save)) throw new BankException("La même sauvegarde est ouverte deux fois.");
            _saveVersions[save.Id] = save.Version;
        }
    }

    public bool CanUndo => _done.Count > 0;
    public bool CanRedo => _undone.Count > 0;
    public bool HasChanges => Changes().Count > 0;

    /// <summary>Contenu d'une case en tenant compte des opérations pas encore écrites.</summary>
    public BankMon? Get(SlotRef slot)
    {
        var box = Box(slot);
        return slot.Slot >= 0 && slot.Slot < box.Length && box[slot.Slot] is { } e ? Mons.Describe(e) : null;
    }

    /// <summary>Déplace vers une case libre (vers l'équipe : ajouté à la suite).</summary>
    public BankResult Move(SlotRef from, SlotRef to, bool allowOriginMismatch = false) => Run(() =>
    {
        var source = Occupied(from);
        if (from == to) return BankResult.Ok();
        if (to.IsParty && from.IsParty && from.Container == to.Container)
            return BankResult.Fail("Ce Pokémon est déjà dans l'équipe (utilisez Échanger pour changer l'ordre).");
        var target = Box(to);
        int index = to.Slot;
        if (to.IsParty)
        {
            index = target.Count(e => e is not null);
            if (to.Slot < index) return BankResult.Fail("Case occupée : utilisez Échanger.");
            if (index >= 6) return BankResult.Fail("L'équipe est pleine.");
        }
        else
        {
            Check(to, target);
            if (target[index] is not null) return BankResult.Fail("Case occupée : utilisez Échanger.");
        }

        var warnings = new List<string>();
        var moved = Enter(source, from, to, allowOriginMismatch, warnings);
        return Apply("Déplacer " + Name(source), [(from, null), (to with { Slot = index }, moved)], warnings);
    });

    /// <summary>Échange le contenu de deux cases ; si l'une est vide, c'est un déplacement.</summary>
    public BankResult Swap(SlotRef a, SlotRef b, bool allowOriginMismatch = false) => Run(() =>
    {
        var x = Peek(a);
        var y = Peek(b);
        if (x is null && y is null) return BankResult.Fail("Les deux cases sont vides.");
        if (x is null) return Move(b, a, allowOriginMismatch);
        if (y is null) return Move(a, b, allowOriginMismatch);
        if (a == b) return BankResult.Ok();
        var warnings = new List<string>();
        var intoB = Enter(x, a, b, allowOriginMismatch, warnings);
        var intoA = Enter(y, b, a, allowOriginMismatch, warnings);
        return Apply($"Échanger {Name(x)} et {Name(y)}", [(a, intoA), (b, intoB)], warnings);
    });

    public bool Undo()
    {
        if (!_done.TryPop(out var step)) return false;
        foreach (var c in step.Changes) Set(c.Key, c.Before);
        _undone.Push(step);
        return true;
    }

    public bool Redo()
    {
        if (!_undone.TryPop(out var step)) return false;
        foreach (var c in step.Changes) Set(c.Key, c.After);
        _done.Push(step);
        return true;
    }

    /// <summary>Écrit les fichiers modifiés. Les sauvegardes concernées sont relues ; la transaction repart de zéro.</summary>
    public BankResult Commit()
    {
        var changes = Changes();
        if (changes.Count == 0) return BankResult.Ok();
        try
        {
            if (_saves.Values.Any(s => s.Version != _saveVersions[s.Id]))
                throw new BankException("Une sauvegarde a été réécrite par une autre opération. Recommencez.");

            // Solde de Pokémon par fichier : ceux qui perdent le plus sont écrits d'abord.
            var balance = changes.GroupBy(c => c.Key.Container).ToDictionary(
                g => g.Key, g => g.Sum(c => c.Value.After.Count(e => e is not null) - c.Value.Before.Count(e => e is not null)));
            var description = string.Join(", ", _done.Reverse().Select(s => s.Description));
            _bank.Commit(_saves.Values.ToArray(), _bankContent, changes, container => balance[container], description);
        }
        catch (BankException ex) { return BankResult.Fail(ex.Message); }

        _state.Clear();
        _done.Clear();
        _undone.Clear();
        _bankContent = _bank.ContentVersion;
        foreach (var save in _saves.Values) _saveVersions[save.Id] = save.Version;
        return BankResult.Ok();
    }

    // ----- Règles -----

    /// <summary>Vérifie qu'un Pokémon peut entrer dans la destination et le convertit si besoin.</summary>
    Entry Enter(Entry entry, SlotRef from, SlotRef to, bool allowOriginMismatch, List<string> warnings)
    {
        if (!from.IsBank && Save(from).IsReadOnly) throw new BankException("Sauvegarde en lecture seule : " + Save(from).ReadOnlyReason);
        if (to.IsBank) return entry;

        var save = Save(to);
        if (save.IsReadOnly) throw new BankException("Sauvegarde en lecture seule : " + save.ReadOnlyReason);
        if (from.Container == to.Container) return InParty(entry, to);

        if (entry.Origin != save.Origin)
        {
            if (!allowOriginMismatch)
                throw new BankException($"{Name(entry)} vient d'une autre partie (randomisée ou non) que celle de destination. Transfert refusé.");
            warnings.Add($"{Name(entry)} entre dans une partie différente de sa partie d'origine.");
            entry = entry with { Origin = save.Origin };
        }
        if (entry.IsHack || save.Hack != null)
        {
            if (!entry.IsHack) throw new BankException($"{Name(entry)} ne peut pas entrer dans Radical Red : ce jeu a son propre format et ses propres espèces.");
            if (save.Hack == null) throw new BankException($"{Name(entry)} vient de Radical Red et ne peut aller que dans une partie de ce jeu.");
            return InParty(entry, to);
        }

        var sav = save.Sav;
        var pk = entry.ToPkm();

        int source = pk.Format, target = sav.Generation;
        if (source != target)
        {
            if (!(source is 3 or 4 && target is 4 or 5 && target > source))
                throw new BankException($"Impossible de passer de la génération {source} à la génération {target} (seul le sens 3 → 4 → 5 est possible).");
            if (pk.IsEgg) throw new BankException("Un œuf ne peut pas changer de génération.");
            if (new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }.Any(Hm[source].Contains))
                throw new BankException($"{Name(entry)} connaît une capacité secrète (CS) : faites-la oublier avant de changer de génération.");
        }
        if (pk.GetType() != sav.PKMType)
        {
            var converted = EntityConverter.ConvertToType(pk, sav.PKMType, out var result);
            if (converted is null) throw new BankException($"{Name(entry)} ne peut pas être converti pour ce jeu ({result}).");
            converted.RefreshChecksum();
            pk = converted;
            warnings.Add($"{Name(entry)} est converti en génération {target} : aller simple, il ne pourra pas revenir en génération {source}.");
        }
        else if (pk is GBPKML gb && sav.BlankPKM is GBPKML blank && gb.Japanese != blank.Japanese)
            throw new BankException("Les jeux japonais et internationaux des générations 1 et 2 sont incompatibles.");

        if (pk.Species > sav.MaxSpeciesID || pk.HeldItem > sav.MaxItemID || pk.Ability > sav.MaxAbilityID ||
            pk.Move1 > sav.MaxMoveID || pk.Move2 > sav.MaxMoveID || pk.Move3 > sav.MaxMoveID || pk.Move4 > sav.MaxMoveID ||
            !sav.Personal.IsSpeciesInGame(pk.Species))
            throw new BankException($"{Name(entry)} (ou son objet, son talent ou une de ses attaques) n'existe pas dans le jeu de destination.");
        return Entry.From(pk, entry.Origin);
    }

    /// <summary>Les boîtes de Radical Red ne gardent ni PV ni statistiques : seul le jeu sait les refaire, selon ses propres réglages de difficulté.</summary>
    static Entry InParty(Entry entry, SlotRef to) => to.IsParty && entry.IsHack && entry.Raw.Length != RadicalRedMon.PartySize
        ? throw new BankException($"Pose {Name(entry)} dans une boîte, puis prends-le au PC dans le jeu : Radical Red calcule lui-même ses statistiques.") : entry;

    // ----- État -----

    static BankResult Run(Func<BankResult> action)
    {
        try { return action(); }
        catch (BankException ex) { return BankResult.Fail(ex.Message); }
    }

    BankResult Apply(string description, (SlotRef Slot, Entry? Value)[] writes, List<string> warnings)
    {
        var next = new Dictionary<(string, int), Entry?[]>();
        foreach (var (slot, value) in writes)
        {
            var key = (slot.Container, slot.Box);
            if (!next.TryGetValue(key, out var box)) next[key] = box = Box(slot).ToArray();
            box[slot.Slot] = value;
        }
        foreach (var (key, box) in next.ToArray())
        {
            if (key.Item2 != SlotRef.PartyBox) continue;
            var packed = box.Where(e => e is not null).ToArray();
            Array.Resize(ref packed, 6);
            next[key] = packed;
            static bool Fighter(Entry?[] p) => p.Any(e => e is not null && !e.IsEgg);
            if (packed.All(e => e is null) || (Fighter(Box(new SlotRef(key.Item1, key.Item2, 0))) && !Fighter(packed)))
                return BankResult.Fail("L'équipe ne peut pas rester vide (il faut au moins un Pokémon qui ne soit pas un œuf).");
        }

        var changes = next.Select(n => new Change(n.Key, Box(new SlotRef(n.Key.Item1, n.Key.Item2, 0)), n.Value)).ToArray();
        foreach (var c in changes) Set(c.Key, c.After);
        _done.Push(new Step(description, changes));
        _undone.Clear();
        return BankResult.Ok(warnings);
    }

    static string Name(Entry e) => Mons.Describe(e).Nickname;

    SaveSession Save(SlotRef slot) => _saves.TryGetValue(slot.Container, out var s) ? s
        : throw new BankException("Cette sauvegarde ne fait pas partie de l'opération.");

    Entry? Peek(SlotRef slot)
    {
        var box = Box(slot);
        Check(slot, box);
        return box[slot.Slot];
    }

    Entry Occupied(SlotRef slot) => Peek(slot) ?? throw new BankException("La case de départ est vide.");

    static void Check(SlotRef slot, Entry?[] box)
    {
        if (slot.Slot < 0 || slot.Slot >= box.Length) throw new BankException("Case inexistante.");
    }

    Entry?[] Box(SlotRef slot)
    {
        var key = (slot.Container, slot.Box);
        if (_state.TryGetValue(key, out var s)) return s.Current;
        Entry?[] original;
        if (slot.IsBank)
        {
            if (slot.Box < 0 || slot.Box >= _bank.BoxCount) throw new BankException("Boîte inexistante.");
            original = _bank.SlotsOf(slot.Box).ToArray();
        }
        else
        {
            var save = Save(slot);
            if (slot.IsParty)
            {
                original = save.ReadParty().ToArray();
                Array.Resize(ref original, 6);
            }
            else
            {
                if (slot.Box < 0 || slot.Box >= save.BoxCount) throw new BankException("Boîte inexistante.");
                original = save.ReadBox(slot.Box);
            }
        }
        _state[key] = (original, original);
        return original;
    }

    void Set((string, int) key, Entry?[] value) => _state[key] = (_state[key].Original, value);

    Dictionary<(string Container, int Box), (Entry?[] Before, Entry?[] After)> Changes() =>
        _state.Where(s => !s.Value.Original.SequenceEqual(s.Value.Current))
            .ToDictionary(s => (s.Key.Item1, s.Key.Item2), s => (s.Value.Original, s.Value.Current));
}
