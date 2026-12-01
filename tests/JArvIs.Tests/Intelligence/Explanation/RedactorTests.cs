using System.Text.RegularExpressions;
using JArvIs.Intelligence.Explanation;

namespace JArvIs.Tests.Intelligence.Explanation;

public class RedactorTests
{
    private readonly Redactor _redactor = new();

    [Fact]
    public void Redact_UserProfilePath_BecomesUserProfileVariable()
    {
        var result = _redactor.Redact(@"Lancé depuis C:\Users\Alice\Downloads\evil.exe");

        Assert.Contains("%USERPROFILE%", result);
        Assert.DoesNotContain("Alice", result);
    }

    [Fact]
    public void Redact_OtherFullPath_BecomesFileNameOnly()
    {
        var result = _redactor.Redact(@"Fichier D:\Data\secret\report.docx modifié");

        Assert.Contains("report.docx", result);
        Assert.DoesNotContain(@"D:\", result);
        Assert.DoesNotContain("secret", result);
    }

    [Theory]
    [InlineData("192.168.1.20")]
    [InlineData("10.0.0.5")]
    [InlineData("172.20.1.1")]
    [InlineData("127.0.0.1")]
    public void Redact_PrivateAddress_IsMasked(string address)
    {
        var result = _redactor.Redact($"Connexion vers {address} sur le port 445");

        Assert.DoesNotContain(address, result);
    }

    [Fact]
    public void Redact_PublicAddress_IsKept()
    {
        Assert.Contains("8.8.8.8", _redactor.Redact("Connexion vers 8.8.8.8"));
    }

    [Fact]
    public void TruncateCommandLine_LongLine_IsCutAt200Characters()
    {
        var result = _redactor.TruncateCommandLine(new string('a', 500));

        Assert.True(result.Length <= Redactor.MaxCommandLineLength + 1);
    }

    [Fact]
    public void FileName_FullPath_ReturnsFileNameOnly()
    {
        Assert.Equal("evil.exe", _redactor.FileName(@"C:\Users\Alice\Downloads\evil.exe"));
    }

    [Fact]
    public void FileName_UserFolderItself_DoesNotLeakUserName()
    {
        var result = _redactor.FileName(@"C:\Users\Alice");

        Assert.DoesNotContain("Alice", result);
        Assert.DoesNotMatch(@"[A-Za-z]:\\", result);
    }
}
