using PKHeX.Core;

namespace PokeCoop.Bank;

/// <summary>Pokémon dans son format d'origine, tel qu'il est déplacé et stocké. Immuable.</summary>
internal sealed record Entry(string Format, byte[] Raw, string? Origin)
{
    /// <summary>Description des Pokémon que PKHeX ne connaît pas (Radical Red).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MonCard? Card { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public bool IsHack => Format == RadicalRedMon.Format;
    [System.Text.Json.Serialization.JsonIgnore] public bool IsEgg => IsHack ? RadicalRedMon.IsEgg(Raw) : ToPkm().IsEgg;
    public static Entry From(PKM pk, string? origin) => new(pk.GetType().Name, Mons.Encode(pk), origin);
    public PKM ToPkm() => Mons.Decode(Format, Raw);
}

/// <summary>Sérialisation et description des Pokémon.</summary>
public static class Mons
{
    static readonly GameStrings Fr = Strings("fr");
    /// <summary>Même verrou que GameData, dans PokeCoop.Pokemon : PKHeX ne supporte pas deux premières demandes en même temps.</summary>
    internal static GameStrings Strings(string lang) { lock (typeof(GameInfo)) return GameInfo.GetStrings(lang); }

    // Gen 1/2 : le nom du dresseur et le surnom ne font pas partie des données, on les ajoute à la suite.
    internal static byte[] Encode(PKM pk) => pk is GBPKML g
        ? [.. g.Data, .. g.OriginalTrainerTrash, .. g.NicknameTrash]
        : [.. pk.Data];

    internal static PKM Decode(string format, byte[] raw)
    {
        switch (format)
        {
            case nameof(PK3): return new PK3(raw.ToArray());
            case nameof(PK4): return new PK4(raw.ToArray());
            case nameof(PK5): return new PK5(raw.ToArray());
        }
        GBPKML Make(bool jp) => format switch
        {
            nameof(PK1) => new PK1(jp),
            nameof(PK2) => new PK2(jp),
            _ => throw new BankException($"Format de Pokémon inconnu : {format}."),
        };
        var pk = Make(false);
        if (pk.Data.Length + pk.OriginalTrainerTrash.Length + pk.NicknameTrash.Length != raw.Length) pk = Make(true);
        int data = pk.Data.Length, ot = pk.OriginalTrainerTrash.Length;
        raw.AsSpan(0, data).CopyTo(pk.Data);
        raw.AsSpan(data, ot).CopyTo(pk.OriginalTrainerTrash);
        raw.AsSpan(data + ot).CopyTo(pk.NicknameTrash);
        return pk;
    }

    static string At(IReadOnlyList<string> list, int i) => i >= 0 && i < list.Count ? list[i] : $"#{i}";

    public static string GameName(GameVersion v) => v switch
    {
        GameVersion.RD => "Rouge", GameVersion.GN => "Vert/Bleu", GameVersion.BU => "Bleu", GameVersion.YW => "Jaune",
        GameVersion.RB or GameVersion.RBY => "Rouge/Bleu/Jaune",
        GameVersion.GD => "Or", GameVersion.SI => "Argent", GameVersion.C => "Cristal", GameVersion.GS or GameVersion.GSC => "Or/Argent",
        GameVersion.R => "Rubis", GameVersion.S => "Saphir", GameVersion.E => "Émeraude", GameVersion.RS or GameVersion.RSE => "Rubis/Saphir",
        GameVersion.FR => "Rouge Feu", GameVersion.LG => "Vert Feuille", GameVersion.FRLG => "Rouge Feu/Vert Feuille",
        GameVersion.CXD => "Colosseum/XD",
        GameVersion.D => "Diamant", GameVersion.P => "Perle", GameVersion.DP => "Diamant/Perle", GameVersion.Pt => "Platine",
        GameVersion.HG => "HeartGold", GameVersion.SS => "SoulSilver", GameVersion.HGSS => "HeartGold/SoulSilver",
        GameVersion.W => "Blanche", GameVersion.B => "Noire", GameVersion.BW => "Noire/Blanche",
        GameVersion.W2 => "Blanche 2", GameVersion.B2 => "Noire 2", GameVersion.B2W2 => "Noire 2/Blanche 2",
        _ => v.ToString(),
    };

    internal static BankMon Describe(Entry e)
    {
        if (e.IsHack) return RadicalRedMon.Describe(e);
        var pk = e.ToPkm();
        var pi = pk.PersonalInfo;
        var items = Fr.GetItemStrings(pk.Context, pk.Version);
        // Les tables des générations 1 et 2 gardent les numéros de type internes au jeu.
        string Type(int t) => At(Fr.types, pk.Format > 2 ? t : t switch { <= 5 => t, <= 9 => t - 1, >= 20 => t - 11, _ => -1 });
        var types = pi.Type1 == pi.Type2 ? new[] { Type(pi.Type1) } : new[] { Type(pi.Type1), Type(pi.Type2) };
        // PKHeX range les statistiques PV, Att, Déf, Vit, AttSpé, DéfSpé.
        int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
        int[] evs = [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE];
        var moves = new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }.Where(m => m != 0).Select(m => At(Fr.Move, m)).ToArray();
        return new BankMon(
            pk.Species, At(Fr.Species, pk.Species), pk.Nickname, pk.CurrentLevel,
            pk.Gender switch { 0 => MonGender.Male, 1 => MonGender.Female, _ => MonGender.Genderless },
            pk.IsShiny, pk.IsEgg, pk.HeldItem, pk.HeldItem == 0 ? "" : At(items, pk.HeldItem), types,
            pk.Format >= 3 ? At(Fr.Ability, pk.Ability) : "",
            pk.Format >= 3 ? At(Fr.Natures, (int)pk.Nature) : "",
            ivs, evs, moves,
            pk.Format >= 3 ? GameName(pk.Version) : $"Génération {pk.Format}",
            pk.Format, e.Format, e.Raw.ToArray(), e.Origin);
    }

    /// <summary>Texte au format Pokémon Showdown (en anglais, comme l'attend Showdown).</summary>
    public static string ExportShowdown(BankMon mon) => mon.Format == RadicalRedMon.Format ? RadicalRedMon.Showdown(mon) : ShowdownParsing.GetShowdownText(Decode(mon.Format, mon.RawData));

    /// <summary>Cherche les « mauvais œufs » et données corrompues d'une sauvegarde (équipe et PC).</summary>
    public static IReadOnlyList<BadEgg> CheckBadEggs(SaveSession save) => save.FindBadEggs();

    internal static string? BadReason(PKM pk, SaveFile sav)
    {
        if (!pk.ChecksumValid) return "somme de contrôle invalide (mauvais œuf)";
        if (pk.Species > sav.MaxSpeciesID) return $"espèce inconnue de ce jeu (n° {pk.Species})";
        return null;
    }
}
