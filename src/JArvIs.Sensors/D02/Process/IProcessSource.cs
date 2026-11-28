namespace JArvIs.Sensors.D02.Process;

public interface IProcessSource
{
    event Action<ProcessInfo> ProcessStarted;
    void Start();   // doit lever une exception si la source est inutilisable (ex. droits insuffisants)
    void Stop();
}
