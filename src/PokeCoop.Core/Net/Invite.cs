using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
namespace PokeCoop.Core.Net;

/// <summary>
/// Code d'invitation à copier-coller. Formes : "mot-mot-mot-mot/ABC123" (tunnel automatique),
/// "192.168.1.20:41800/ABC123" (réseau local ou port ouvert), "relais.exemple.fr/ABC123" (relais dédié).
/// </summary>
public sealed partial record Invite(Uri Relay, string Room)
{
    const string TunnelSuffix = Dial.TunnelSuffix;
    [GeneratedRegex(@"^(?:pokecoop:(?://)?|https?://|wss?://)?(?<h>[A-Za-z0-9.\-]+|\[[0-9a-fA-F:]+\])(?::(?<p>\d{2,5}))?/(?<r>[A-Za-z0-9]{6})/?$")] private static partial Regex Pattern();

    public override string ToString()
    {
        var h = Relay.Host;
        if (h.EndsWith(TunnelSuffix)) return $"{h[..^TunnelSuffix.Length]}/{Room}";
        return Relay.IsDefaultPort ? $"{h}/{Room}" : $"{h}:{Relay.Port}/{Room}";
    }

    public static bool TryParse(string? text, out Invite invite)
    {
        invite = null!;
        var t = (text ?? "").Trim().Trim('"', '`', '<', '>'); var m = Pattern().Match(t); if (!m.Success) return false;
        var h = m.Groups["h"].Value; var port = m.Groups["p"].Success ? int.Parse(m.Groups["p"].Value) : 0; if (port > 65535) return false;
        var plain = t.StartsWith("ws://") || t.StartsWith("http://");
        if (!h.Contains('.') && !h.StartsWith('[') && port == 0 && h != "localhost") h += TunnelSuffix;
        else plain |= port != 0; // adresse directe : sans certificat
        if (!Uri.TryCreate($"{(plain ? "ws" : "wss")}://{h}{(port != 0 ? ":" + port : "")}/ws", UriKind.Absolute, out var u)) return false;
        invite = new(u, m.Groups["r"].Value.ToUpperInvariant()); return true;
    }

    public static string LocalAddress() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
        .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)?.ToString() ?? "127.0.0.1";
}
