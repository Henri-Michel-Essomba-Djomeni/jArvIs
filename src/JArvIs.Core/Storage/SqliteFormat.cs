using System.Globalization;

namespace JArvIs.Core.Storage;

/// <summary>Conventions du 12.2 : dates en texte ISO 8601 UTC, GUID en texte, null SQL explicite.</summary>
internal static class SqliteFormat
{
    public static string Iso(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    public static DateTimeOffset ParseIso(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    public static object OrNull(string? value) => value is null ? DBNull.Value : value;
}