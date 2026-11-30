namespace JArvIs.Sensors.D06;

/// <summary>Entropie de Shannon (bits par octet) des 64 premiers Ko d'un fichier (chapitre 20.3).</summary>
public static class EntropySampler
{
    public const int SampleBytes = 65536;

    public static double Compute(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return 0;
        Span<int> counts = stackalloc int[256];
        foreach (byte b in data) counts[b]++;

        double h = 0;
        foreach (int c in counts)
        {
            if (c == 0) continue;
            double p = (double)c / data.Length;
            h -= p * Math.Log2(p);
        }
        return h;
    }

    /// <summary>Null si le fichier est illisible ou vide (il est alors ignoré par le détecteur).</summary>
    public static double? Sample(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
            var buffer = new byte[SampleBytes];
            int total = 0;
            while (total < buffer.Length)
            {
                int n = fs.Read(buffer, total, buffer.Length - total);
                if (n == 0) break;
                total += n;
            }
            return total == 0 ? null : Compute(buffer.AsSpan(0, total));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                      or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }
}
