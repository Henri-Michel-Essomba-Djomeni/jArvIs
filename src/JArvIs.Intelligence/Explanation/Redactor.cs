using System.Text.RegularExpressions;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Masque les données personnelles avant d'envoyer du texte à un modèle (24.4) :
/// C:\Users\&lt;nom&gt; devient %USERPROFILE%, les autres chemins complets deviennent le nom du fichier seul,
/// les adresses IP privées sont masquées, les lignes de commande sont tronquées à 200 caractères.
/// </summary>
public sealed class Redactor
{
    public const int MaxCommandLineLength = 200;

    private static readonly Regex UserProfilePath = new(
        @"[A-Za-z]:\\Users\\[^\\\s""'<>|*?]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex WindowsPath = new(
        @"[A-Za-z]:\\[^\s""'<>|*?]*", RegexOptions.Compiled);

    private static readonly Regex PrivateAddress = new(
        @"\b(?:10\.\d{1,3}|192\.168|172\.(?:1[6-9]|2\d|3[01])|127\.\d{1,3}|169\.254)\.\d{1,3}\.\d{1,3}\b",
        RegexOptions.Compiled);

    public string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        var result = UserProfilePath.Replace(text, "%USERPROFILE%");
        result = WindowsPath.Replace(result, m => FileNameOf(m.Value));
        result = PrivateAddress.Replace(result, "[adresse privée]");
        return result.Replace('\r', ' ').Replace('\n', ' ');
    }

    public string TruncateCommandLine(string? commandLine)
    {
        var clean = Redact(commandLine);
        return clean.Length <= MaxCommandLineLength ? clean : clean[..MaxCommandLineLength] + "…";
    }

    /// <summary>Le nom du fichier seul (Path.GetFileName), jamais le chemin.</summary>
    public string FileName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;

        var withoutProfile = UserProfilePath.Replace(path.Trim(), "%USERPROFILE%");
        return Redact(Path.GetFileName(withoutProfile));
    }

    private static string FileNameOf(string path)
    {
        var name = Path.GetFileName(path.TrimEnd('\\'));
        return string.IsNullOrEmpty(name) ? "[dossier]" : name;
    }
}
