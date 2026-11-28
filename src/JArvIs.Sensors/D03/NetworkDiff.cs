namespace JArvIs.Sensors.D03;

public sealed record NetworkChanges(IReadOnlyList<TcpConnection> NewConnections, IReadOnlyList<TcpConnection> NewListeners);

public static class NetworkDiff
{
    private static readonly NetworkChanges None = new(Array.Empty<TcpConnection>(), Array.Empty<TcpConnection>());

    /// <summary>
    /// Compare deux tours. Premier tour (previous = null) : référence, aucun événement.
    /// Une connexion établie nouvelle (état 5) donne un ConnectionOpened, un port en écoute nouveau (état 2)
    /// un PortListening ; une connexion disparue ne donne rien.
    /// </summary>
    public static NetworkChanges Compute(IReadOnlySet<TcpConnection>? previous, IReadOnlyList<TcpConnection> current)
    {
        if (previous is null) return None;

        var connections = new List<TcpConnection>();
        var listeners = new List<TcpConnection>();
        var seen = new HashSet<TcpConnection>();

        foreach (var c in current)
        {
            if (previous.Contains(c) || !seen.Add(c)) continue;
            if (c.State == TcpTable.Established) connections.Add(c);
            else if (c.State == TcpTable.Listen) listeners.Add(c);
        }
        return new NetworkChanges(connections, listeners);
    }
}
