using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

// RansomSim : simulateur de ransomware INOFFENSIF (chapitre 20.6). À utiliser uniquement dans la VM, sous C:\jarvis-lab.
Console.OutputEncoding = Encoding.UTF8;

const string LabRoot = @"C:\jarvis-lab";
const string MarkerName = "JARVIS-LAB.marker";

string target = Path.Combine(LabRoot, "ransomsim");
int rate = 30;       // fichiers par seconde (20.6 : environ 30)
int sizeKb = 64;     // taille de chaque fichier
int fileCount = 150;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--rate" when i + 1 < args.Length && int.TryParse(args[i + 1], out int r) && r > 0:
            rate = r; i++; break;
        case "--size" when i + 1 < args.Length && int.TryParse(args[i + 1], out int s) && s > 0:
            sizeKb = s; i++; break;
        case "--files" when i + 1 < args.Length && int.TryParse(args[i + 1], out int c) && c > 0:
            fileCount = c; i++; break;
        default:
            if (args[i].StartsWith("--"))
            {
                Console.WriteLine($"Option inconnue ou invalide : {args[i]}");
                Console.WriteLine(@"Usage : RansomSim [dossier sous C:\jarvis-lab] [--rate N] [--size Ko] [--files N]");
                return 1;
            }
            target = args[i];
            break;
    }
}

// ---------- garde-fous : inoffensif par construction ----------
string lab = Path.GetFullPath(LabRoot).TrimEnd('\\');
string full = Path.GetFullPath(target).TrimEnd('\\');

if (!full.StartsWith(lab + "\\", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine($@"Refus : le dossier cible doit être sous {LabRoot}\ (reçu : {full}).");
    return 2;
}

bool marker = false;
for (string? d = full; d is not null && d.Length >= lab.Length; d = Path.GetDirectoryName(d))
{
    if (File.Exists(Path.Combine(d, MarkerName))) { marker = true; break; }
}
if (!marker)
{
    Console.WriteLine($"Refus : aucun fichier {MarkerName} trouvé dans le dossier cible ni au-dessus.");
    return 3;
}

// ---------- préparation : fichiers texte quelconques ----------
Directory.CreateDirectory(full);
foreach (var old in Directory.EnumerateFiles(full, "doc*", SearchOption.AllDirectories))
{
    string n = Path.GetFileName(old);
    if (n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".locked", StringComparison.OrdinalIgnoreCase))
        File.Delete(old);
}

int bytes = sizeKb * 1024;
const string Sentence = "Document de test jArvIs - contenu quelconque sans valeur. ";
byte[] text = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(Sentence, bytes / Sentence.Length + 1))[..bytes]);

var files = new List<string>();
for (int i = 1; i <= fileCount; i++)
{
    // doc001 dans sous1, doc002 dans sous2... : le parcours en ordre touche vite 3 dossiers différents
    string folder = Path.Combine(full, $"sous{(i - 1) % 5 + 1}");
    Directory.CreateDirectory(folder);
    string path = Path.Combine(folder, $"doc{i:000}.txt");
    File.WriteAllBytes(path, text);
    files.Add(path);
}

Console.WriteLine($"{fileCount} fichiers de {sizeKb} Ko créés dans {full} (5 sous-dossiers).");
Console.WriteLine($"Vitesse : {rate} fichiers/s. Appuie sur une touche pour lancer la simulation...");
Console.ReadKey(true);

// ---------- simulation : réécriture aléatoire puis renommage en .locked ----------
var clock = Stopwatch.StartNew();
int done = 0;
for (int i = 0; i < files.Count; i++)
{
    double due = i / (double)rate;
    while (clock.Elapsed.TotalSeconds < due) Thread.Sleep(1);

    try
    {
        File.WriteAllBytes(files[i], RandomNumberGenerator.GetBytes(bytes));
        File.Move(files[i], Path.ChangeExtension(files[i], ".locked"));
        done++;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.WriteLine($"\nFichier ignoré ({Path.GetFileName(files[i])}) : {ex.Message}");
    }
    Console.Write($"\rFichiers traités : {done} / {fileCount}   ");
}

Console.WriteLine();
Console.WriteLine($"Terminé : {done} fichiers traités sur {fileCount}.");
Console.WriteLine("Si jArvIs a suspendu le programme, le compteur s'est arrêté avant la fin : note le nombre atteint (mesure S3).");
return 0;
