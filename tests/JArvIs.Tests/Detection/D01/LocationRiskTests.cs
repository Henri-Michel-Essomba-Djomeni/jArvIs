using JArvIs.Detection.D01.Heuristics;

namespace JArvIs.Tests.Detection.D01;

public sealed class LocationRiskTests
{
    [Theory]
    [InlineData(@"C:\Users\Alice\AppData\Local\Temp\malware.exe")]
    [InlineData(@"C:\Users\Bob\Downloads\setup.exe")]
    [InlineData(@"C:\Users\Charlie\AppData\Roaming\payload.exe")]
    public void Evaluate_RiskyLocations_ReturnsFinding(string path)
    {
        var finding = LocationRisk.Evaluate(path, Guid.NewGuid());

        Assert.NotNull(finding);
        Assert.Equal("D01-HEUR-RISKY-LOCATION", finding.RuleId);
    }

    [Theory]
    [InlineData(@"C:\Users\Alice\APPDATA\LOCAL\TEMP\malware.exe")]
    [InlineData(@"C:\Users\Bob\downloads\setup.exe")]
    [InlineData(@"c:\users\charlie\appdata\roaming\payload.exe")]
    public void Evaluate_CaseInsensitive_ReturnsFinding(string path)
    {
        var finding = LocationRisk.Evaluate(path, Guid.NewGuid());

        Assert.NotNull(finding);
        Assert.Equal("D01-HEUR-RISKY-LOCATION", finding.RuleId);
    }

    [Theory]
    [InlineData(@"C:\Program Files\MyApp\app.exe")]
    [InlineData(@"D:\Projects\build\output.exe")]
    [InlineData(@"C:\Users\Alice\Documents\report.exe")]
    public void Evaluate_SafeLocations_ReturnsNull(string path)
    {
        var finding = LocationRisk.Evaluate(path, Guid.NewGuid());

        Assert.Null(finding);
    }

    [Fact]
    public void Evaluate_NullPath_ReturnsNull()
    {
        Assert.Null(LocationRisk.Evaluate(null!, Guid.NewGuid()));
    }

    [Fact]
    public void Evaluate_EmptyPath_ReturnsNull()
    {
        Assert.Null(LocationRisk.Evaluate(string.Empty, Guid.NewGuid()));
    }
}
