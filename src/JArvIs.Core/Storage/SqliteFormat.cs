using System.Data.Common;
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

    public static object OrNull(int? value) => value is null ? DBNull.Value : (object)value.Value;

    public static object OrNull(DateTimeOffset? value) => value is null ? DBNull.Value : Iso(value.Value);

    public static DateTimeOffset GetDate(this DbDataReader reader, int index) => ParseIso(reader.GetString(index));

    public static DateTimeOffset? GetNullableDate(this DbDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : ParseIso(reader.GetString(index));

    public static string? GetNullableString(this DbDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : reader.GetString(index);

    public static int? GetNullableInt(this DbDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : reader.GetInt32(index);

    public static Guid GetGuidText(this DbDataReader reader, int index) => Guid.Parse(reader.GetString(index));

    public static Guid? GetNullableGuid(this DbDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : Guid.Parse(reader.GetString(index));
}