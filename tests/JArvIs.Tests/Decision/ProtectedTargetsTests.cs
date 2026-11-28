using JArvIs.Decision.Safety;

namespace JArvIs.Tests.Decision;

public class ProtectedTargetsTests
{
    private static readonly ProtectedTargets Targets = new(
        @"C:\Windows",
        new[] { @"C:\ProgramData\jArvIs", @"C:\Program Files\jArvIs" },
        new[] { @"C:\ProgramData\Microsoft\Windows Defender" },
        ownProcessId: -1);

    [Theory]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts", true)]
    [InlineData(@"C:\Windows\explorer.exe", true)]
    [InlineData(@"C:\Windows\Temp\payload.exe", false)]
    [InlineData(@"C:\WindowsOther\app.exe", false)]
    [InlineData(@"C:\ProgramData\jArvIs\quarantine\a.jqr", true)]
    [InlineData(@"C:\Users\bob\Downloads\evil.exe", false)]
    public void IsProtectedFile_FollowsRule105(string path, bool expected) =>
        Assert.Equal(expected, Targets.IsProtectedFile(path));

    [Fact]
    public void SvchostOutsideSystem32_IsNotProtected() =>
        Assert.False(Targets.IsProtectedProcess(1234, "svchost.exe", @"C:\Users\bob\Downloads\svchost.exe"));

    [Theory]
    [InlineData("svchost", @"C:\Windows\System32\svchost.exe")]
    [InlineData("svchost.exe", @"C:\Windows\SysWOW64\svchost.exe")]
    [InlineData("explorer", @"C:\Windows\explorer.exe")]
    [InlineData("MsMpEng", @"C:\ProgramData\Microsoft\Windows Defender\Platform\4.18\MsMpEng.exe")]
    [InlineData("JArvIs.Service", @"C:\Program Files\jArvIs\JArvIs.Service.exe")]
    public void SystemProcessAtItsRealLocation_IsProtected(string name, string imagePath) =>
        Assert.True(Targets.IsProtectedProcess(1234, name, imagePath));

    [Fact]
    public void ProtectedName_WithUnknownLocation_IsProtectedByPrudence() =>
        Assert.True(Targets.IsProtectedProcess(1234, "lsass", null));

    [Fact]
    public void ProcessWithUnprotectedName_IsNotProtected() =>
        Assert.False(Targets.IsProtectedProcess(1234, "notepad", @"C:\Windows\System32\notepad.exe"));

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void SystemPids_AreAlwaysProtected(int pid) =>
        Assert.True(Targets.IsProtectedProcess(pid, null, null));

    [Fact]
    public void OwnProcess_IsAlwaysProtected()
    {
        var targets = new ProtectedTargets(@"C:\Windows", Array.Empty<string>(), ownProcessId: 999);

        Assert.True(targets.IsProtectedProcess(999, "anything", @"C:\x\anything.exe"));
    }
}