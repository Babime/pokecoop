using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PKHeX.Core;

namespace PokeCoop.Bank;

/// <summary>
/// Envoi d'un Pokémon à un ami sous forme de texte à coller dans n'importe quelle messagerie. Il quitte la banque au moment de l'envoi.
/// Chaque code est noté dans « envois.txt » : recevoir son propre code annule l'envoi. Un code ne sert qu'une fois par banque.
/// </summary>
public sealed partial class PokemonBank
{
    const string GiftPrefix = "PKC1-";
    sealed record Gift(string Id, string Format, byte[] Raw, string? Origin)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public MonCard? Card { get; init; }
    }
    string GiftLog => Path.Combine(Path.GetDirectoryName(_file)!, "envois.txt");
    string UsedLog => Path.Combine(Path.GetDirectoryName(_file)!, "recus.txt");

    public string Send(int box, int slot)
    {
        string? code = null;
        Edit(boxes =>
        {
            var e = boxes[box].Slots[slot] ?? throw new BankException("Cette case est vide.");
            code = Pack(new(Convert.ToHexString(RandomNumberGenerator.GetBytes(8)), e.Format, e.Raw, e.Origin) { Card = e.Card });
            // Noté avant de retirer le Pokémon : une coupure ne peut pas le perdre.
            File.AppendAllText(GiftLog, $"{DateTime.Now:yyyy-MM-dd HH:mm}  {Mons.Describe(e).SpeciesName}{Environment.NewLine}{code}{Environment.NewLine}{Environment.NewLine}");
            Put(boxes, box, slot, null);
        });
        ContentVersion++; return code!;
    }

    /// <summary>Range le Pokémon dans la première case libre à partir de la boîte donnée.</summary>
    public (BankMon Mon, int Box) Receive(string code, int fromBox = 0)
    {
        var g = Unpack(code); var e = new Entry(g.Format, g.Raw, g.Origin) { Card = g.Card };
        // Au format des boîtes : le jeu refera les statistiques, celles du code n'entrent pas.
        if (e.IsHack) { Check(e); e = e with { Raw = RadicalRedMon.Compress(e.Raw) }; } else CheckPkm(e);
        int at = -1;
        Edit(boxes =>
        {
            if (File.Exists(UsedLog) && File.ReadLines(UsedLog).Contains(g.Id)) throw new BankException("Ce code a déjà été utilisé ici.");
            for (int k = 0; k < boxes.Count && at < 0; k++)
            {
                int b = (fromBox + k) % boxes.Count, s = Array.FindIndex(boxes[b].Slots, x => x is null);
                if (s >= 0) { Put(boxes, b, s, e); at = b; }
            }
            if (at < 0) throw new BankException("La banque est pleine.");
        });
        File.AppendAllText(UsedLog, g.Id + Environment.NewLine); ContentVersion++; return (Mons.Describe(e), at);
    }

    static void CheckPkm(Entry e)
    {
        PKM pk;
        try { pk = e.ToPkm(); } catch (Exception x) when (x is ArgumentException or IndexOutOfRangeException) { throw new BankException("Ce code ne contient pas un Pokémon lisible.", x); }
        if (pk.Species == 0 || pk.Species > pk.MaxSpeciesID || !pk.ChecksumValid) throw new BankException("Ce code ne contient pas un Pokémon valide.");
    }
    /// <summary>Un code vient d'un ami : tailles, numéros et description sont contrôlés avant d'entrer dans la banque.</summary>
    static void Check(Entry e)
    {
        if (e.Raw.Length is not (RadicalRedMon.BoxSize or RadicalRedMon.PartySize) || !RadicalRedRom.Plausible(RadicalRedMon.Compress(e.Raw))
            || e.Card is not { Dex: <= 1025, Level: >= 1 and <= 100, Species.Length: > 0 and <= 20, Ability.Length: <= 20, Item.Length: <= 20, Types.Length: <= 2, Moves.Length: <= 4 } c || c.Moves.Any(m => m is not { Length: <= 20 }))
            throw new BankException("Ce code ne contient pas un Pokémon valide.");
    }

    static void Put(List<BoxData> boxes, int box, int slot, Entry? e) { var s = boxes[box].Slots.ToArray(); s[slot] = e; boxes[box] = boxes[box] with { Slots = s }; }

    static string Pack(Gift g)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(g); using var ms = new MemoryStream(); ms.Write(SHA256.HashData(json).AsSpan(0, 4));
        using (var z = new DeflateStream(ms, CompressionLevel.SmallestSize, true)) z.Write(json);
        return GiftPrefix + Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
    static Gift Unpack(string code)
    {
        code = string.Concat(code.Where(c => !char.IsWhiteSpace(c) && c is not ('`' or '"')));
        if (!code.StartsWith(GiftPrefix, StringComparison.Ordinal) || code.Length > 4000) throw new BankException("Ce n'est pas un code de Pokémon.");
        try
        {
            var t = code[GiftPrefix.Length..].Replace('-', '+').Replace('_', '/'); var d = Convert.FromBase64String(t.PadRight((t.Length + 3) / 4 * 4, '='));
            using var z = new DeflateStream(new MemoryStream(d, 4, d.Length - 4), CompressionMode.Decompress); var buf = new byte[8192]; int n = z.ReadAtLeast(buf, buf.Length, false);
            if (!SHA256.HashData(buf.AsSpan(0, n)).AsSpan(0, 4).SequenceEqual(d.AsSpan(0, 4))) throw new BankException("Ce code est incomplet ou abîmé : demande à ton ami de le recopier.");
            if (JsonSerializer.Deserialize<Gift>(buf.AsSpan(0, n)) is { Id.Length: 16, Raw.Length: > 0 and < 512, Format: not null } g) return g;
        }
        catch (Exception x) when (x is FormatException or InvalidDataException or JsonException or ArgumentException) { }
        throw new BankException("Ce code est incomplet ou abîmé : demande à ton ami de le recopier.");
    }
}
