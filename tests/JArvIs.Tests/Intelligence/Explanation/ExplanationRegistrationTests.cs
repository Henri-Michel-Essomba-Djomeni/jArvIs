using JArvIs.Core;
using JArvIs.Core.Contracts;
using JArvIs.Intelligence;
using JArvIs.Intelligence.Explanation;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Tests.Intelligence.Explanation;

public class ExplanationRegistrationTests
{
    [Fact]
    public void AddJArvIsIntelligence_RegistersAssistant()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsIntelligence();
        using var provider = services.BuildServiceProvider();

        Assert.IsType<Explainer>(provider.GetRequiredService<IExplainer>());
        Assert.Contains(provider.GetServices<IIpcHandler>(), h => h is AssistantIpcHandler);
        Assert.Contains(provider.GetServices<ILlmProvider>(), p => p is OnlineProvider);
    }

    [Fact]
    public void AddJArvIsIntelligence_RegistersOllamaAsTheFirstProvider_AndAsWarmup()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsIntelligence();
        using var provider = services.BuildServiceProvider();

        var ordered = provider.GetServices<ILlmProvider>().OrderBy(p => p.Order).ToList();

        Assert.IsType<OllamaProvider>(ordered[0]);
        Assert.IsType<OnlineProvider>(ordered[1]);
        Assert.Same(provider.GetRequiredService<OllamaProvider>(), ordered[0]);
        Assert.Same(ordered[0], Assert.Single(provider.GetServices<ILlmWarmup>()));
    }
}
