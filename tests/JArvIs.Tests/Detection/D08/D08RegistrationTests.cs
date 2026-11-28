using JArvIs.Core;
using JArvIs.Core.Contracts;
using JArvIs.Detection;
using JArvIs.Detection.D08;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Tests.Detection.D08;

public sealed class D08RegistrationTests
{
    [Fact]
    public void AddJArvIsDetection_ResolvesAuditDetectorAndIpcHandlerAndAll12Checks()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsDetection();

        using var provider = services.BuildServiceProvider();

        var detectors = provider.GetServices<IDetector>().ToList();
        Assert.Contains(detectors, d => d is AuditDetector && d.ModuleCode == "D08");

        var handlers = provider.GetServices<IIpcHandler>().ToList();
        var auditHandler = Assert.Single(handlers, h => h is AuditIpcHandler);
        Assert.Contains("RunAudit", auditHandler.MessageTypes);

        var checks = provider.GetServices<IAuditCheck>().ToList();
        Assert.Equal(12, checks.Count);

        var expectedIds = new[]
        {
            "D08-FIREWALL", "D08-DEFENDER", "D08-UAC", "D08-SMB1",
            "D08-RDP", "D08-GUEST", "D08-UPDATES", "D08-BITLOCKER",
            "D08-AUTOLOGON", "D08-ADMINS", "D08-OUTDATED-SOFTWARE", "D08-RUN-RISKY"
        };
        foreach (var id in expectedIds)
            Assert.Contains(checks, c => c.Id == id);
    }
}
