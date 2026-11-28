using System.Net;
using System.Runtime.InteropServices;

namespace JArvIs.Sensors.D03;

public sealed record TcpConnection(int ProcessId, int State, IPAddress LocalAddress,
    int LocalPort, IPAddress RemoteAddress, int RemotePort);

/// <summary>Lecture de la table TCP IPv4 avec le processus propriétaire (chapitre 17.3).</summary>
public static class TcpTable
{
    public const int Listen = 2;
    public const int Established = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRowOwnerPid
    {
        public uint State, LocalAddr, LocalPort, RemoteAddr, RemotePort, OwningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort,
        int addressFamily, int tableClass, uint reserved);

    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;
    private const uint ErrorInsufficientBuffer = 122;

    /// <summary>Lève une exception en cas d'échec (jamais une liste vide : un tour vide ferait passer
    /// toutes les connexions suivantes pour nouvelles).</summary>
    public static List<TcpConnection> Read()
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            int size = 0;
            uint rc = GetExtendedTcpTable(IntPtr.Zero, ref size, true, AfInet, TcpTableOwnerPidAll, 0);
            if (rc != 0 && rc != ErrorInsufficientBuffer)
                throw new InvalidOperationException($"GetExtendedTcpTable a échoué (code {rc}).");

            size += 4096;   // la table peut grossir entre les deux appels
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                rc = GetExtendedTcpTable(buffer, ref size, true, AfInet, TcpTableOwnerPidAll, 0);
                if (rc == ErrorInsufficientBuffer) continue;
                if (rc != 0)
                    throw new InvalidOperationException($"GetExtendedTcpTable a échoué (code {rc}).");
                return Parse(buffer);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        throw new InvalidOperationException("GetExtendedTcpTable : la table change trop vite.");
    }

    private static List<TcpConnection> Parse(IntPtr buffer)
    {
        var result = new List<TcpConnection>();
        int count = Marshal.ReadInt32(buffer);
        IntPtr row = buffer + 4;
        int rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();

        for (int i = 0; i < count; i++, row += rowSize)
        {
            var r = Marshal.PtrToStructure<MibTcpRowOwnerPid>(row);
            result.Add(new TcpConnection((int)r.OwningPid, (int)r.State,
                new IPAddress((long)r.LocalAddr), ToPort(r.LocalPort),
                new IPAddress((long)r.RemoteAddr), ToPort(r.RemotePort)));
        }
        return result;
    }

    /// <summary>Les ports arrivent en ordre réseau dans les 16 bits de poids faible.</summary>
    public static int ToPort(uint raw) => (int)(((raw & 0xFF) << 8) | ((raw & 0xFF00) >> 8));
}
