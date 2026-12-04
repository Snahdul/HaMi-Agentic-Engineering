using Microsoft.Extensions.DependencyInjection;

namespace HaMi.Agentic.Application;

public static class AgenticApplicationRegistration
{
    /// <summary>
    /// Registers the application services. The composition boundary supplies a trusted
    /// IChatClient; callers independently supply offered and authorized agents.
    /// </summary>
    public static IServiceCollection AddAgenticApplication(this IServiceCollection services)
    {
        services.AddSingleton<IntentRecognition>();
        services.AddSingleton<AgentRouting>();
        services.AddSingleton<AgenticApplication>();
        services.AddSingleton<AgentExecution>();
        services.AddSingleton<AgenticProcessing>();
        return services;
    }
}
