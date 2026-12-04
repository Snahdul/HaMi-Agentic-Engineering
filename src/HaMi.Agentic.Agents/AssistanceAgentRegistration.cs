using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace HaMi.Agentic.Agents;

public static class AssistanceAgentRegistration
{
    public const string Key = "assistance";

    /// <summary>
    /// Registers the native text-only Assistance agent. The caller supplies and owns
    /// a trusted chat client without automatic tool invocation.
    /// </summary>
    public static IServiceCollection AddAssistanceAgent(this IServiceCollection services)
    {
        return services.AddKeyedSingleton<AIAgent>(Key, (provider, _) =>
        {
            // The instruction resource is part of this assembly's build contract.
            using var stream = typeof(AssistanceAgentRegistration).Assembly
                .GetManifestResourceStream("Assistance.instructions.txt")!;
            using var reader = new StreamReader(stream);
            return new ChatClientAgent(provider.GetRequiredService<IChatClient>(), new ChatClientAgentOptions
            {
                Id = Key,
                Name = "Assistance",
                Description = "Helps users clarify their goals, understand available capabilities and identify suitable ways to achieve their intended outcomes.",
                UseProvidedChatClientAsIs = true,
                ChatOptions = new ChatOptions
                {
                    Instructions = reader.ReadToEnd(),
                    ToolMode = ChatToolMode.None
                }
            });
        });
    }
}
