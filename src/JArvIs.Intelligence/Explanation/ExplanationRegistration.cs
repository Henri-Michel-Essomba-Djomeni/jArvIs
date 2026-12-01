using JArvIs.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;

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

        // Les fournisseurs sont essayés dans l'ordre de ILlmProvider.Order. T37 ajoutera OllamaProvider ici.
        services.AddSingleton<ILlmProvider, OnlineProvider>();
        services.AddSingleton<LlmClient>();

        services.AddSingleton<Explainer>();
        services.AddSingleton<IExplainer>(sp => sp.GetRequiredService<Explainer>());
        services.AddSingleton<AssistantIpcHandler>();
        services.AddSingleton<IIpcHandler>(sp => sp.GetRequiredService<AssistantIpcHandler>());
        return services;
    }
}
