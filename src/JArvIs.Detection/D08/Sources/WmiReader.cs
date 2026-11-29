using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D08.Sources;

/// <summary>Implémentation réelle de <see cref="IWmiReader"/> via <see cref="ManagementObjectSearcher"/>.</summary>
public sealed class WmiReader : IWmiReader
{
    private readonly ILogger<WmiReader> _logger;

    public WmiReader(ILogger<WmiReader> logger) => _logger = logger;

    public IReadOnlyList<IReadOnlyDictionary<string, object?>>? Query(string wmiNamespace, string wqlQuery)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                new ManagementScope(wmiNamespace),
                new ObjectQuery(wqlQuery));
            using var collection = searcher.Get();

            var results = new List<IReadOnlyDictionary<string, object?>>();
            foreach (ManagementBaseObject obj in collection)
            {
                using (obj)
                {
                    var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var prop in obj.Properties)
                        dict[prop.Name] = prop.Value;
                    results.Add(dict);
                }
            }
            return results;
        }
        catch (ManagementException ex) when (
            ex.ErrorCode is ManagementStatus.InvalidNamespace or ManagementStatus.InvalidClass or ManagementStatus.NotFound)
        {
            _logger.LogDebug(ex, "Espace de noms ou classe WMI absent : {Namespace} — {Query}.", wmiNamespace, wqlQuery);
            return null;
        }
        catch (ManagementException ex)
        {
            throw new InvalidOperationException($"Erreur WMI sur {wmiNamespace} ({ex.ErrorCode}) : {ex.Message}", ex);
        }
        catch (COMException ex)
        {
            throw new InvalidOperationException($"Erreur COM lors de l'interrogation WMI de {wmiNamespace} : {ex.Message}", ex);
        }
    }
}
