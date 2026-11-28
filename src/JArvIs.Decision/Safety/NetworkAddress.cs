using System.Net;
using System.Net.Sockets;

namespace JArvIs.Decision.Safety;

public static class NetworkAddress
{
    /// <summary>Vrai pour une adresse publique. Loopback, privées, lien-local, multicast et réservées sont refusées.</summary>
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.Broadcast))
            return false;

        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return !(bytes[0] == 0
                     || bytes[0] == 10
                     || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                     || (bytes[0] == 192 && bytes[1] == 168)
                     || (bytes[0] == 169 && bytes[1] == 254)
                     || bytes[0] >= 224);   // multicast et réservé
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast
                     || (bytes[0] & 0xFE) == 0xFC);   // adresses locales uniques fc00::/7
        }

        return false;
    }
}