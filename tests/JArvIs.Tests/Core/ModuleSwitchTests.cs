using JArvIs.Core.Config;
using JArvIs.Core.Paths;

namespace JArvIs.Tests.Core;

public class ModuleSwitchTests
{
    [Fact]
    public void IsEnabled_ReadsFile_AndTreatsAbsentCodesAsEnabled()
    {
        var root = Directory.CreateTempSubdirectory("jarvis-modules-").FullName;
        try
        {
            var paths = new JArvIsPaths(root);
            paths.EnsureCreated(applyPermissions: false);
            File.WriteAllText(Path.Combine(paths.Config, "modules.json"), "{ \"D01\": false, \"D02\": true }");

            var modules = new ModuleSwitch(paths);

            Assert.False(modules.IsEnabled("D01"));
            Assert.True(modules.IsEnabled("D02"));
            Assert.True(modules.IsEnabled("INTEL"));   // code absent = activé
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void IsEnabled_WithoutFile_EnablesEverything()
    {
        var root = Directory.CreateTempSubdirectory("jarvis-modules-").FullName;
        try
        {
            var modules = new ModuleSwitch(new JArvIsPaths(root));

            Assert.True(modules.IsEnabled("D01"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}