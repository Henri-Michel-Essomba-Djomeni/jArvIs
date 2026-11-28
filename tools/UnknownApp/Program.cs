// UnknownApp (T26) - programme INOFFENSIF pour le scenario S2 (application inconnue).
// A lancer dans la VM uniquement. Il : (1) ajoute la valeur JarvisDemo dans HKCU\...\Run,
// (2) lance "cmd.exe /c timeout /t 5", (3) attend 120 secondes puis se termine.
// Option --cleanup : supprime la valeur JarvisDemo.
using System.Diagnostics;
using Microsoft.Win32;

const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
const string ValueName = "JarvisDemo";
const int WaitSeconds = 120;

if (args.Contains("--cleanup"))
{
    using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
    key?.DeleteValue(ValueName, throwOnMissingValue: false);
    Console.WriteLine("Valeur JarvisDemo supprimee.");
    return 0;
}

var exe = Environment.ProcessPath;
if (string.IsNullOrEmpty(exe))
{
    Console.Error.WriteLine("Chemin du programme introuvable.");
    return 1;
}

Console.WriteLine("UnknownApp : programme de demonstration inoffensif (scenario S2). VM uniquement.");
Console.WriteLine($"PID : {Environment.ProcessId}");
Console.WriteLine($"Chemin : {exe}");

using (var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true))
{
    key.SetValue(ValueName, "\"" + exe + "\"");
}
Console.WriteLine($"Valeur {ValueName} ajoutee dans HKCU\\{RunKey}");

using (Process.Start(new ProcessStartInfo("cmd.exe", "/c timeout /t 5") { UseShellExecute = false }))
{
    Console.WriteLine("cmd.exe lance (timeout 5 s).");
}

Console.WriteLine($"Attente de {WaitSeconds} s : lance maintenant EventInjector connection --pid {Environment.ProcessId} ...");
for (var s = WaitSeconds; s > 0; s--)
{
    Console.Write($"\rFin dans {s,3} s ");
    Thread.Sleep(1000);
}
Console.WriteLine();
Console.WriteLine("Termine. Nettoyage : UnknownApp.exe --cleanup");
return 0;