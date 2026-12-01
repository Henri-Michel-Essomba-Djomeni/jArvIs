using System.Text;

namespace JArvIs.Response.D12;

/// <summary>Base32 (RFC 4648), alphabet A-Z2-7, sans le caractère de remplissage « = ».</summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(ReadOnlySpan<byte> data)
    {
        var builder = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;

        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                builder.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
            buffer &= (1 << bits) - 1;
        }

        if (bits > 0) builder.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return builder.ToString();
    }

    /// <summary>Accepte les minuscules, les espaces et le remplissage « = ». Lève FormatException sinon.</summary>
    public static byte[] Decode(string text)
    {
        var output = new List<byte>();
        var buffer = 0;
        var bits = 0;

        foreach (var raw in text)
        {
            if (raw == '=' || char.IsWhiteSpace(raw)) continue;

            var index = Alphabet.IndexOf(char.ToUpperInvariant(raw));
            if (index < 0) throw new FormatException($"Caractère Base32 invalide : « {raw} ».");

            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
                buffer &= (1 << bits) - 1;
            }
        }
        return output.ToArray();
    }
}