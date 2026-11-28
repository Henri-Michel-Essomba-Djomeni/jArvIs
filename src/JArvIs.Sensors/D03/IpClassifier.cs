using System.Net;
using System.Net.Sockets;

namespace JArvIs.Sensors.D03;

public static class IpClassifier
{
    /// <summary>
    /// Faux pour : loopback, 10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, lien-local 169.254.0.0/16,
    /// multicast, 0.0.0.0 (chapitre 17.4). Les adresses de documentation (203.0.113.0/24) sont publiques
    /// pour jArvIs : elles servent aux démonstrations. IPv4 uniquement (limite V1).
    /// </summary>
    public static bool IsPublic(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        if (IPAddress.IsLoopback(address)) return false;

        byte[] b = address.GetAddressBytes();
        if (b.All(x => x == 0)) return false;                       // 0.0.0.0
        if (b[0] == 10) return false;                               // 10.0.0.0/8
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return false;  // 172.16.0.0/12
        if (b[0] == 192 && b[1] == 168) return false;               // 192.168.0.0/16
        if (b[0] == 169 && b[1] == 254) return false;               // lien-local
        if (b[0] >= 224 && b[0] <= 239) return false;               // multicast
        return true;
    }

    public static bool IsPublic(string? text) =>
        IPAddress.TryParse(text, out var ip) && IsPublic(ip);
}
