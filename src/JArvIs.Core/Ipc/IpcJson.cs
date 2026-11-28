using System.Text.Json;
using System.Text.Json.Serialization;

namespace JArvIs.Core.Ipc;

/// <summary>Réglages JSON du protocole : camelCase, valeurs nulles omises.</summary>
public static class IpcJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}