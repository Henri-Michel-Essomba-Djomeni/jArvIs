using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D01;

public sealed class AuthenticodeVerifierTests
{
    private readonly AuthenticodeVerifier _verifier = new(NullLogger<AuthenticodeVerifier>.Instance);

    [Fact]
    public void Verify_UnsignedTestDll_ReturnsInvalid()
    {
        // JArvIs.Tests.dll n'est pas signé Authenticode
        var testDll = typeof(AuthenticodeVerifierTests).Assembly.Location;
        Assert.True(File.Exists(testDll));

        var result = _verifier.Verify(testDll);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Verify_NonexistentFile_ReturnsFalse_NoException()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"jarvis_missing_{Guid.NewGuid():N}.exe");
        var result = _verifier.Verify(missingPath);

        Assert.False(result.IsValid);
        Assert.Null(result.Publisher);
    }

    [Fact]
    public void Verify_NullPath_ReturnsFalse_NoException()
    {
        var result = _verifier.Verify(null!);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Verify_EmptyPath_ReturnsFalse_NoException()
    {
        var result = _verifier.Verify(string.Empty);

        Assert.False(result.IsValid);
    }

    [FactIfMsEdgeExists]
    public void Verify_MsEdge_ValidAndMicrosoftPublisher()
    {
        var edgePath = FindMsEdgePath();
        Assert.NotNull(edgePath);

        var result = _verifier.Verify(edgePath);

        Assert.True(result.IsValid, "La signature de msedge.exe devrait être valide.");
        Assert.Equal("Microsoft", result.Publisher);
    }

    [FactIfMsEdgeExists]
    public void Verify_TamperedCopy_ReturnsInvalid()
    {
        var edgePath = FindMsEdgePath();
        Assert.NotNull(edgePath);

        var tempDir = Path.Combine(Path.GetTempPath(), $"jarvis_auth_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var copy = Path.Combine(tempDir, "msedge_tampered.exe");
            File.Copy(edgePath, copy);

            // Modifier un octet au milieu du fichier
            var info = new FileInfo(copy);
            var midPoint = info.Length / 2;

            using (var fs = new FileStream(copy, FileMode.Open, FileAccess.ReadWrite))
            {
                fs.Position = midPoint;
                var original = fs.ReadByte();
                fs.Position = midPoint;
                fs.WriteByte((byte)(original ^ 0xFF));
            }

            var result = _verifier.Verify(copy);

            Assert.False(result.IsValid, "Un fichier altéré ne devrait pas avoir une signature valide.");
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { /* nettoyage best-effort */ }
        }
    }

    private static string? FindMsEdgePath()
    {
        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        ];

        foreach (var root in roots)
        {
            if (string.IsNullOrEmpty(root))
                continue;

            var candidate = Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe");
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private sealed class FactIfMsEdgeExistsAttribute : FactAttribute
    {
        public FactIfMsEdgeExistsAttribute()
        {
            if (FindMsEdgePath() is null)
                Skip = "msedge.exe absent sur cette machine.";
        }
    }
}
