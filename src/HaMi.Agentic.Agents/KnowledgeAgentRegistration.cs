using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace HaMi.Agentic.Agents;

public static class KnowledgeAgentRegistration
{
    public const string Key = "knowledge";

    /// <summary>
    /// Registers the native text-only Knowledge agent. The caller supplies and owns
    /// a trusted chat client without automatic tool invocation.
    /// </summary>
    public static IServiceCollection AddKnowledgeAgent(this IServiceCollection services)
    {
        return services.AddKeyedSingleton<AIAgent>(Key, (provider, _) =>
        {
            // The instruction resource is part of this assembly's build contract.
            using var stream = typeof(KnowledgeAgentRegistration).Assembly
                .GetManifestResourceStream("Knowledge.instructions.txt")!;
            using var reader = new StreamReader(stream);
            return new ChatClientAgent(provider.GetRequiredService<IChatClient>(), new ChatClientAgentOptions
            {
                Id = Key,
                Name = "Knowledge",
                Description = "Answers general knowledge questions and explains facts, phenomena, concepts, causes and relationships.",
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
