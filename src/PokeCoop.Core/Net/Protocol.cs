using System.Text.Json;
using System.Text.Json.Serialization;
using PokeCoop.Core.Pokemon;
namespace PokeCoop.Core.Net;

/// <summary>Canaux applicatifs. Le relais ne lit pas leur contenu, il transmet.</summary>
public enum Channel : byte { Chat = 1, Presence, Avatar, Link, Stream, Party, Challenge, Emote, SharedInput, SharedState, Request, StreamControl, SharedCheck, Team, Partner, Duo, Travel }

public enum RoomAccess : byte { Invite, Public }

public enum RoomMode : byte
{
    /// <summary>Chacun sa partie, on se voit sur la carte, câble link, échanges et combats.</summary>
    SharedWorld,
    /// <summary>Une seule partie jouée à plusieurs : marche avec n'importe quelle ROM.</summary>
    SharedGame,
}

/// <summary>La version du jeu que chaque PC fabrique lui-même. Enabled : il y en a une.</summary>
/// <param name="SettingsJson">Réglages du mélange ; vide avec <paramref name="AllMons"/> : pas d'autre mélange. Un PokeCoop plus ancien s'arrête alors avant d'entrer.</param>
/// <param name="AllMons">Pokémon de tous les jeux et type Fée.</param>
public sealed record RandomizerPlan(bool Enabled, bool SameForEveryone, long Seed, string SettingsJson, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AllMons = false)
{ public static readonly RandomizerPlan Off = new(false, true, 0, ""); }

/// <summary>Règles du salon, fixées par l'hôte et envoyées à chaque arrivant.</summary>
public sealed record RoomInfo(
    string Name, RoomMode Mode, RoomAccess Access, string GameTitle, string GameCode, string BaseRomSha1, string System,
    RandomizerPlan Randomizer, ChallengeRules Challenge, string AppVersion = "0.1.0",
    /// <summary>Course suivie d'une séance à l'autre : chacun retrouve son tableau, et sa partie si OwnSave. Vide : rien à retrouver.</summary>
    string RunId = "",
    /// <summary>La course a sa propre partie, commencée de zéro : la sauvegarde habituelle de chacun n'est pas touchée.</summary>
    bool OwnSave = false,
    SpeedRule Speed = SpeedRule.Free, int TopSpeed = 4,
    /// <summary>Part d'XP des équipiers en réserve, la même pour tous. -1 : chacun règle la sienne.</summary>
    int MultiXp = -1,
    /// <summary>Joueurs dans l'ordre du tableau des liens (voir <see cref="Seats"/>). Absent dans les salons plus anciens.</summary>
    string[]? Seats = null,
    /// <summary>En vitesse commune, tout le monde avance au rythme du PC le plus lent.</summary>
    bool SameSpeed = false,
    /// <summary>Catégories modernes (physique ou spéciale selon l'attaque), les mêmes pour tous. Faux avec un hôte plus ancien.</summary>
    bool MoveSplit = false);

public sealed record Member(int Id, string PlayerId, string Name);
public sealed record PublicRoom(string Code, RoomInfo Info, int Players, int MaxPlayers);

public sealed record ControlMessage(
    [property: JsonPropertyName("t")] string Type, string? Room = null, int You = 0, int Host = 0, string? Token = null, string? Name = null,
    string? PlayerId = null, RoomInfo? Info = null, Member[]? Members = null, Member? Member = null, int Target = 0, string? Error = null, long Time = 0, bool Locked = false,
    /// <summary>Version du protocole de celui qui entre, et clé du relais pour créer un salon.</summary>
    int V = 0, string? Key = null,
    /// <summary>Annonce du relais (« notice »), et rythme en millisecondes auquel il demande de grouper les touches (« welcome »).</summary>
    string? Text = null, int Pace = 0);

public static class Wire
{
    /// <summary>2 : les touches d'une partie partagée peuvent arriver groupées.</summary>
    public const int Version = 2, MaxPlayers = 8, MaxMessage = 4 * 1024 * 1024;
    public const ushort Everyone = 0xFFFF;
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter() }, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
    public static byte[] Pack<T>(T v) => JsonSerializer.SerializeToUtf8Bytes(v, Json);
    public static T? Unpack<T>(ReadOnlySpan<byte> d) { try { return JsonSerializer.Deserialize<T>(d, Json); } catch (JsonException) { return default; } catch (NotSupportedException) { return default; } }
    /// <summary>Nom montré aux autres : court, sans caractères de contrôle.</summary>
    public static string CleanName(string? s, int max = 16, string fallback = "Joueur")
    {
        var t = new string((s ?? "").Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).ToArray()).Trim();
        return t.Length == 0 ? fallback : t.Length > max ? t[..max] : t;
    }
}
