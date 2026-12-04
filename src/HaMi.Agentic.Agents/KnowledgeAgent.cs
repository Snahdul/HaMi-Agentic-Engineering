using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace HaMi.Agentic.Agents;

/// <summary>Native composition of the text-only Knowledge specialization.</summary>
public static class KnowledgeAgent
{
    public static ChatClientAgent Create(IChatClient client, AgentDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(definition);
        if (definition.Kind != "Prompt" || definition.Name != "knowledge" ||
            string.IsNullOrWhiteSpace(definition.Description) ||
            string.IsNullOrWhiteSpace(definition.Instructions))
            throw new InvalidDataException("Invalid Knowledge definition.");

        return client.AsAIAgent(new ChatClientAgentOptions
        {
            Id = definition.Name,
            Name = definition.Name,
            Description = definition.Description,
            UseProvidedChatClientAsIs = true,
            ChatOptions = new()
            {
                Instructions = definition.Instructions,
                ToolMode = ChatToolMode.None,
                ResponseFormat = ChatResponseFormat.Text,
                MaxOutputTokens = 512
            }
        });
    }
}
