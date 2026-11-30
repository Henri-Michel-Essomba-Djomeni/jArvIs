using System.Net;
using JArvIs.Detection.D09;

namespace JArvIs.Tests.Detection.D09;

public sealed class IpPrivacyFilterTests
{
    [Theory]
    [InlineData("10.0.0.1", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("192.168.1.1", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("169.254.10.20", true)]
    [InlineData("224.0.0.251", true)]
    [InlineData("0.0.0.0", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("ff02::1", true)]
    [InlineData("fd00::1", true)]
    [InlineData("203.0.113.50", false)] // Plage de documentation considérée comme publique pour jArvIs
    [InlineData("8.8.8.8", false)]
    [InlineData("172.32.0.1", false)]
    public void IsNonRoutable_FiltersOnlyPrivateLoopbackLinkLocalMulticastAndUnspecified(
        string ip, bool expectedNonRoutable)
    {
        Assert.Equal(expectedNonRoutable, IpPrivacyFilter.IsNonRoutable(IPAddress.Parse(ip)));
    }

    [Fact]
    public void IsSystemProcessPath_MatchesProgramFilesAndWindirCaseInsensitively()
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        Assert.True(IpPrivacyFilter.IsSystemProcessPath(Path.Combine(pf, "Vendor", "app.exe").ToLowerInvariant()));
        Assert.True(IpPrivacyFilter.IsSystemProcessPath(Path.Combine(pf86, "Vendor32", "app.exe")));
        Assert.True(IpPrivacyFilter.IsSystemProcessPath(Path.Combine(windir, "System32", "svchost.exe").ToUpperInvariant()));
        Assert.False(IpPrivacyFilter.IsSystemProcessPath(pf + "2\\app.exe"));
        Assert.False(IpPrivacyFilter.IsSystemProcessPath(@"C:\Users\Public\outil.exe"));
        Assert.False(IpPrivacyFilter.IsSystemProcessPath(null));
    }
}
