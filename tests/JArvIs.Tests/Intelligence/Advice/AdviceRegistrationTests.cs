using JArvIs.Core;
using JArvIs.Core.Contracts;
using JArvIs.Intelligence;
using JArvIs.Intelligence.Advice;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Tests.Intelligence.Advice;

public sealed class AdviceRegistrationTests
{
    [Fact]
    public void AddJArvIsAdvice_ResolvesAdviceIpcHandlerAmongHandlersAndDependencies()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsAdvice();

        using var provider = services.BuildServiceProvider();

        var handlers = provider.GetServices<IIpcHandler>().ToList();
        var adviceHandler = Assert.Single(handlers, h => h is AdviceIpcHandler);
        Assert.Contains(AdviceMessages.GetAdvice, adviceHandler.MessageTypes);
        Assert.Contains(AdviceMessages.MarkAdvice, adviceHandler.MessageTypes);
        Assert.IsType<InMemoryAdviceLog>(provider.GetRequiredService<IAdviceLog>());
        Assert.IsType<FileAuditSource>(provider.GetRequiredService<IAuditSource>());
        Assert.IsType<PassthroughRephraser>(provider.GetRequiredService<IAdviceRephraser>());
        Assert.NotNull(provider.GetRequiredService<AdviceService>());
        Assert.NotNull(provider.GetRequiredService<AdviceWorker>());
    }

    [Fact]
    public void AddJArvIsIntelligence_RegistersAdviceIpcHandler()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsIntelligence();

        using var provider = services.BuildServiceProvider();

        var handlers = provider.GetServices<IIpcHandler>().ToList();
        Assert.Contains(handlers, h => h is AdviceIpcHandler);
    }
}
