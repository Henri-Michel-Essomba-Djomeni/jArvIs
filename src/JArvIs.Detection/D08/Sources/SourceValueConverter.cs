using System.Globalization;
using System.Management;

namespace JArvIs.Detection.D08.Sources;

/// <summary>Utilitaires internes de conversion des valeurs registre et WMI.</summary>
internal static class SourceValueConverter
{
    private static readonly string[] DateFormats =
    [
        "M/d/yyyy",
        "MM/dd/yyyy",
        "yyyy-MM-dd",
        "yyyy/MM/dd",
        "d/M/yyyy",
        "dd/MM/yyyy",
        "M/d/yyyy HH:mm:ss",
        "M/d/yyyy h:mm:ss tt",
        "MM/dd/yyyy HH:mm:ss",
        "dd/MM/yyyy HH:mm:ss",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-dd HH:mm:ss"
    ];

    public static bool TryToInt32(object? value, out int result)
    {
        switch (value)
        {
            case int i:
                result = i;
                return true;
            case uint u when u <= int.MaxValue:
                result = (int)u;
                return true;
            case short s:
                result = s;
                return true;
            case ushort us:
                result = us;
                return true;
            case byte b:
                result = b;
                return true;
            case long l when l is >= int.MinValue and <= int.MaxValue:
                result = (int)l;
                return true;
            case string str when int.TryParse(str, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                result = parsed;
                return true;
            default:
                result = 0;
                return false;
        }
    }

    public static bool TryToBoolean(object? value, out bool result)
    {
        if (value is bool b)
        {
            result = b;
            return true;
        }

        if (value is string s && bool.TryParse(s, out var parsed))
        {
            result = parsed;
            return true;
        }

        result = false;
        return false;
    }

    public static bool TryParseUtcDate(object? value, out DateTime utcDate)
    {
        switch (value)
        {
            case DateTime dt:
                utcDate = NormalizeUtc(dt);
                return true;
            case DateTimeOffset dto:
                utcDate = dto.UtcDateTime;
                return true;
            case string str when !string.IsNullOrWhiteSpace(str):
                return TryParseDateString(str.Trim(), out utcDate);
            default:
                utcDate = default;
                return false;
        }
    }

    private static bool TryParseDateString(string text, out DateTime utcDate)
    {
        // Format DMTF WMI (ex. "20261125120000.000000+000")
        if (text.Length >= 14 && text.Contains('.'))
        {
            try
            {
                utcDate = ManagementDateTimeConverter.ToDateTime(text).ToUniversalTime();
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                // Format non DMTF : poursuivre avec les analyseurs standard.
            }
            catch (FormatException)
            {
                // Format non DMTF : poursuivre avec les analyseurs standard.
            }
        }

        if (DateTime.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var exact))
        {
            utcDate = exact;
            return true;
        }

        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto))
        {
            utcDate = dto.UtcDateTime;
            return true;
        }

        if (DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
        {
            utcDate = parsed;
            return true;
        }

        utcDate = default;
        return false;
    }

    private static DateTime NormalizeUtc(DateTime dt) =>
        dt.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(dt, DateTimeKind.Utc)
            : dt.ToUniversalTime();
}
