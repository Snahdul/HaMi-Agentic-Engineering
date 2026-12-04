using Microsoft.Agents.AI;
using Microsoft.Extensions.DependencyInjection;

namespace HaMi.Agentic.Application;

public static class ProcessingPreparation
{
    /// <summary>
    /// Determines whether the configuration contains an agent registration.
    /// </summary>
    /// <remarks>
    /// Requires a validated input and a stable service collection.
    /// Does not resolve services or establish agent availability or suitability.
    /// </remarks>
    public static ProcessingPreparationResult Prepare(ValidatedInput input, IServiceCollection services)
    {
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(AIAgent)))
        {
            return new NoAgentsConfigured();
        }

        return new AgentSelectionRequired(input);
    }
}
