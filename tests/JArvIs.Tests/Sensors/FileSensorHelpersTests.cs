using JArvIs.Sensors.D02.Files;
using Xunit;

namespace JArvIs.Tests.Sensors;

public class FileSensorHelpersTests
{
    private const string JarvisRoot = @"C:\ProgramData\jArvIs";

    [Fact]
    public void Plusieurs_Changed_rapproches_ne_donnent_qu_un_evenement()
    {
        var now = DateTimeOffset.UtcNow;
        var c = new FileChangeCoalescer(TimeSpan.FromMilliseconds(500), () => now);

        Assert.True(c.ShouldPublish(@"C:\Users\bob\Documents\a.docx"));
        now = now.AddMilliseconds(100);
        Assert.False(c.ShouldPublish(@"C:\Users\bob\Documents\a.docx"));
        now = now.AddMilliseconds(300);
        Assert.False(c.ShouldPublish(@"C:\Users\bob\Documents\a.docx"));
        now = now.AddMilliseconds(200);   // 600 ms après le premier
        Assert.True(c.ShouldPublish(@"C:\Users\bob\Documents\a.docx"));
    }

    [Fact]
    public void Le_regroupement_est_par_fichier()
    {
        var now = DateTimeOffset.UtcNow;
        var c = new FileChangeCoalescer(TimeSpan.FromMilliseconds(500), () => now);

        Assert.True(c.ShouldPublish(@"C:\a.txt"));
        Assert.True(c.ShouldPublish(@"C:\b.txt"));
        Assert.False(c.ShouldPublish(@"C:\A.TXT"));   // même fichier, casse différente
    }

    [Theory]
    [InlineData(@"C:\Users\bob\Documents\projet\.git\index", true)]
    [InlineData(@"C:\Users\bob\Documents\app\node_modules\x\y.js", true)]
    [InlineData(@"C:\Users\bob\Documents\app\bin\Debug\app.dll", true)]
    [InlineData(@"C:\Users\bob\Documents\app\obj\a.cs", true)]
    [InlineData(@"C:\$Recycle.Bin\S-1-5-21\x.txt", true)]
    [InlineData(@"C:\ProgramData\jArvIs\data\train.jsonl", true)]
    [InlineData(@"C:\Users\bob\Documents\rapport.docx", false)]
    [InlineData(@"C:\Users\bob\Downloads\setup.exe", false)]
    [InlineData(@"C:\Users\bob\Documents\binaire.txt", false)]
    public void Dossiers_exclus(string path, bool expected) =>
        Assert.Equal(expected, WatchedFolders.IsIgnored(path, JarvisRoot));

    [Fact]
    public void Enumerate_trouve_les_dossiers_de_chaque_profil()
    {
        string root = Path.Combine(Path.GetTempPath(), "jarvis-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string users = Path.Combine(root, "Users");
            string lab = Path.Combine(root, "jarvis-lab");
            Directory.CreateDirectory(Path.Combine(users, "bob", "Documents"));
            Directory.CreateDirectory(Path.Combine(users, "bob", "Desktop"));
            Directory.CreateDirectory(Path.Combine(users, "bob", "Videos"));
            Directory.CreateDirectory(Path.Combine(users, "alice", "Downloads"));
            Directory.CreateDirectory(Path.Combine(users, "Public", "Documents"));
            Directory.CreateDirectory(lab);

            var folders = WatchedFolders.Enumerate(users, lab);

            Assert.Contains(Path.Combine(users, "bob", "Documents"), folders);
            Assert.Contains(Path.Combine(users, "bob", "Desktop"), folders);
            Assert.Contains(Path.Combine(users, "alice", "Downloads"), folders);
            Assert.Contains(lab, folders);
            Assert.DoesNotContain(Path.Combine(users, "bob", "Videos"), folders);
            Assert.DoesNotContain(Path.Combine(users, "Public", "Documents"), folders);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Motw_Parse_lit_ZoneId_HostUrl_et_ReferrerUrl()
    {
        string text = "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://exemple.com/page\r\nHostUrl=https://cdn.exemple.com/setup.exe\r\n";
        var info = MotwReader.Parse(text);

        Assert.NotNull(info);
        Assert.Equal(3, info!.ZoneId);
        Assert.Equal("https://cdn.exemple.com/setup.exe", info.HostUrl);
        Assert.Equal("https://exemple.com/page", info.ReferrerUrl);
    }

    [Fact]
    public void Motw_Parse_sans_ZoneId_renvoie_null() =>
        Assert.Null(MotwReader.Parse("[ZoneTransfer]\r\nHostUrl=https://x.com/\r\n"));
}
