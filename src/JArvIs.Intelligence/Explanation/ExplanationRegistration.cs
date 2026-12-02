using JArvIs.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Explanation;

/// <summary>Enregistrement DI du module D11 — assistant (explications et questions).</summary>
public static class ExplanationRegistration
{
    public static IServiceCollection AddJArvIsExplanation(this IServiceCollection services)
    {
        services.AddSingleton<LlmConfigProvider>();
        services.AddSingleton<ExplanationCatalog>();
        services.AddSingleton<Redactor>();
        services.AddSingleton<PromptBuilder>();
        services.AddSingleton<TemplateExplainer>();

        // Les fournisseurs sont essayés dans l'ordre de ILlmProvider.Order : Ollama local (0), puis en ligne (1).
        services.AddSingleton(sp => new OllamaProvider(
            sp.GetRequiredService<LlmConfigProvider>(),
            sp.GetRequiredService<ILogger<OllamaProvider>>(),
            OllamaProvider.CreateHttpClient()));
        services.AddSingleton<ILlmProvider>(sp => sp.GetRequiredService<OllamaProvider>());
        services.AddSingleton<ILlmWarmup>(sp => sp.GetRequiredService<OllamaProvider>());
        services.AddSingleton<ILlmProvider, OnlineProvider>();
        services.AddSingleton<LlmClient>();

        services.AddSingleton<Explainer>();
        services.AddSingleton<IExplainer>(sp => sp.GetRequiredService<Explainer>());
        services.AddSingleton<AssistantIpcHandler>();
        services.AddSingleton<IIpcHandler>(sp => sp.GetRequiredService<AssistantIpcHandler>());
        return services;
    }
}
