using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface ICorrelator
{
    // Retourne l'incident créé ou mis à jour par ce finding (même Id si l'incident existe déjà).
    Incident? Correlate(Finding finding, SecurityEvent? triggeringEvent);
}