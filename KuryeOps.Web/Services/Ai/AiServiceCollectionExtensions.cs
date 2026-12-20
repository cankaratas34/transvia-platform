using Microsoft.Extensions.Options;

namespace KuryeOps.Web.Services.Ai;

public static class AiServiceCollectionExtensions
{
    /// <summary>
    /// İki istemci kayıtlı; <see cref="ILlmClient"/> Ai:Provider'a göre seçilir: "AzureOpenAI" ise Azure AI Foundry,
    /// aksi halde (varsayılan) Anthropic. Zaman aşımını istemci kendisi uygular (Ai:TimeoutSeconds); HttpClient'ınki onu kesmesin.
    /// </summary>
    public static IServiceCollection AddKuryeOpsLlm(this IServiceCollection services)
    {
        services.AddHttpClient<AnthropicLlmClient>(c => c.Timeout = TimeSpan.FromSeconds(60));
        services.AddHttpClient<AzureOpenAiLlmClient>(c => c.Timeout = TimeSpan.FromSeconds(60));
        services.AddTransient<ILlmClient>(sp =>
            string.Equals(sp.GetRequiredService<IOptions<AiOptions>>().Value.Provider, AiOptions.AzureOpenAi, StringComparison.OrdinalIgnoreCase)
                ? sp.GetRequiredService<AzureOpenAiLlmClient>()
                : sp.GetRequiredService<AnthropicLlmClient>());
        return services;
    }
}
