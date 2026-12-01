using System.Net;
using System.Net.Sockets;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Garde-fou réseau du fournisseur local (dossier v1.1, 24.4 bis) : l'adresse d'Ollama doit être une boucle locale
/// (localhost, 127.0.0.1, ::1) ou une adresse privée (réseau hôte de la VM). Toute adresse publique est refusée.
/// C'est le même principe que « aucune donnée ne sort de la machine ».
/// Les noms de domaine autres que localhost sont refusés : on ne les résout pas, pour éviter qu'un nom
/// ne pointe un jour vers une adresse publique.
/// </summary>
public static class LocalAddressGuard
{
    public static bool IsAllowed(string? endpoint) => TryCheck(endpoint, out _);

    public static bool TryCheck(string? endpoint, out string reason)
    {
        reason = string.Empty;

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            reason = "adresse illisible";
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            reason = "seuls http et https sont acceptés";
            return false;
        }

        if (string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        var host = uri.HostNameType == UriHostNameType.IPv6 ? uri.Host.Trim('[', ']') : uri.Host;
        if (!IPAddress.TryParse(host, out var ip))
        {
            reason = "nom de domaine : seuls localhost et les adresses IP locales ou privées sont acceptés";
            return false;
        }

        if (IsLoopbackOrPrivate(ip))
            return true;

        reason = "adresse publique";
        return false;
    }

    private static bool IsLoopbackOrPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        if (IPAddress.IsLoopback(ip))
            return true;

        var bytes = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || (bytes[0] & 0xFE) == 0xFC;   // fe80::/10 et fc00::/7

        return bytes[0] == 10                                          // 10.0.0.0/8
            || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)        // 172.16.0.0/12
            || (bytes[0] == 192 && bytes[1] == 168)                    // 192.168.0.0/16
            || (bytes[0] == 169 && bytes[1] == 254);                   // lien-local
    }
}
