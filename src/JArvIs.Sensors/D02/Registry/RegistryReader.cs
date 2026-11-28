using Microsoft.Win32;

namespace JArvIs.Sensors.D02.Registry;

/// <summary>Lit toutes les valeurs suivies (chapitre 16.6), dans la vue 64 bits.</summary>
public static class RegistryReader
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunOnce = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string RunWow = @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Winlogon = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
    private const string Ifeo = @"Software\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";

    public static RegistrySnapshot ReadAll()
    {
        var values = new Dictionary<RegistryValueId, string>();
        var sids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool complete = true;

        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            ReadAllValues(hklm, Run, "HKLM", values, ref complete);
            ReadAllValues(hklm, RunOnce, "HKLM", values, ref complete);
            ReadAllValues(hklm, RunWow, "HKLM", values, ref complete);
            ReadNamedValues(hklm, Winlogon, "HKLM", new[] { "Shell", "Userinit" }, values, ref complete);
            ReadIfeo(hklm, values, ref complete);
        }
        catch (Exception ex) when (IsAccessProblem(ex)) { complete = false; }

        // Le service tourne en SYSTEM : on parcourt les profils chargés dans HKEY_USERS.
        try
        {
            using var users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
            foreach (var sid in users.GetSubKeyNames())
            {
                if (sid.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase)) continue;
                sids.Add(sid);
                ReadAllValues(users, sid + @"\" + Run, "HKU", values, ref complete);
                ReadAllValues(users, sid + @"\" + RunOnce, "HKU", values, ref complete);
            }
        }
        catch (Exception ex) when (IsAccessProblem(ex)) { complete = false; }

        return new RegistrySnapshot(values, sids, complete);
    }

    private static bool IsAccessProblem(Exception ex) =>
        ex is System.Security.SecurityException or UnauthorizedAccessException or IOException;

    private static void ReadAllValues(RegistryKey root, string subKey, string hiveName,
        Dictionary<RegistryValueId, string> result, ref bool complete)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            if (key is null) return;
            foreach (var name in key.GetValueNames())
                if (name.Length > 0 && key.GetValue(name) is string s)
                    result[new RegistryValueId($@"{hiveName}\{subKey}", name)] = s;
        }
        catch (Exception ex) when (IsAccessProblem(ex))
        {
            complete = false;   // clé illisible : le relevé est marqué incomplet, le tour suivant réessaiera
        }
    }

    private static void ReadNamedValues(RegistryKey root, string subKey, string hiveName, string[] names,
        Dictionary<RegistryValueId, string> result, ref bool complete)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            if (key is null) return;
            foreach (var name in names)
                if (key.GetValue(name) is string s)
                    result[new RegistryValueId($@"{hiveName}\{subKey}", name)] = s;
        }
        catch (Exception ex) when (IsAccessProblem(ex)) { complete = false; }
    }

    private static void ReadIfeo(RegistryKey hklm, Dictionary<RegistryValueId, string> result, ref bool complete)
    {
        string[] programs;
        try
        {
            using var ifeo = hklm.OpenSubKey(Ifeo);
            if (ifeo is null) return;
            programs = ifeo.GetSubKeyNames();
        }
        catch (Exception ex) when (IsAccessProblem(ex)) { complete = false; return; }

        foreach (var program in programs)
        {
            // Une sous-clé illisible ne doit pas empêcher de lire les suivantes.
            try
            {
                using var sub = hklm.OpenSubKey(Ifeo + @"\" + program);
                if (sub?.GetValue("Debugger") is string debugger)
                    result[new RegistryValueId($@"HKLM\{Ifeo}\{program}", "Debugger")] = debugger;
            }
            catch (Exception ex) when (IsAccessProblem(ex)) { complete = false; }
        }
    }
}
