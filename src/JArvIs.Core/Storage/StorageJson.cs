using System.Text.Json;
using System.Text.Json.Serialization;

namespace JArvIs.Core.Storage;

/// <summary>JSON stocké en base (decision_json, data_json, undo_data_json) : camelCase, énumérations en texte.</summary>
public static class StorageJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}