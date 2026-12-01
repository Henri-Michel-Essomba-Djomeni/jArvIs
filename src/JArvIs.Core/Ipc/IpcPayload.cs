using System.Text.Json;

namespace JArvIs.Core.Ipc;

public static class IpcPayload
{
    /// <summary>Charge absente ou nulle : valeur par défaut. Charge illisible : erreur bad_request.</summary>
    public static T Read<T>(JsonElement payload, T whenMissing) where T : class
    {
        if (payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return whenMissing;
        try
        {
            return payload.Deserialize<T>(IpcJson.Options) ?? whenMissing;
        }
        catch (JsonException)
        {
            throw new IpcException("bad_request");
        }
    }

    /// <summary>Charge obligatoire : absente ou illisible, erreur bad_request.</summary>
    public static T Require<T>(JsonElement payload) where T : class
    {
        if (payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            throw new IpcException("bad_request");
        try
        {
            return payload.Deserialize<T>(IpcJson.Options) ?? throw new IpcException("bad_request");
        }
        catch (JsonException)
        {
            throw new IpcException("bad_request");
        }
    }
}