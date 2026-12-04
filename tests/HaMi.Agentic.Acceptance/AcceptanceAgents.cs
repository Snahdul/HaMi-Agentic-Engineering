using System.Text.Json;
using HaMi.Agentic.Agents;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace HaMi.Agentic.Acceptance;

/// <summary>Routing fixtures for the two capabilities not yet implemented and the real Knowledge agent.</summary>
internal static class AcceptanceAgents
{
    internal static async Task<AIAgent[]> LoadAsync(
        IChatClient client, CancellationToken cancellationToken, string? definitionDirectory = null)
    {
        var directory = definitionDirectory ?? Path.Combine(AppContext.BaseDirectory, "Agents");

        async Task<AgentDefinition> LoadAsync(string name)
        {
            var definition = await AgentDefinition.LoadAsync(Path.Combine(directory, name + ".yaml"), cancellationToken)
                .ConfigureAwait(false);
            if (definition.Name != name.ToLowerInvariant())
                throw new InvalidDataException("Agent definition name does not match the requested capability.");
            return definition;
        }

        var weather = await LoadAsync("Weather").ConfigureAwait(false);
        var knowledge = await LoadAsync("Knowledge").ConfigureAwait(false);
        var assistance = await LoadAsync("Assistance").ConfigureAwait(false);
        return
        [
            new AcceptanceAgent(weather.Name, weather.Description),
            KnowledgeAgent.Create(client, knowledge),
            new AcceptanceAgent(assistance.Name, assistance.Description)
        ];
    }

    private sealed class AcceptanceAgent(string id, string description) : AIAgent
    {
        protected override string IdCore => id;
        public override string Name => id;
        public override string Description => description;

        protected override ValueTask<AgentSession> CreateSessionCoreAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
        protected override ValueTask<JsonElement> SerializeSessionCoreAsync(AgentSession session, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
        protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(JsonElement serializedSession, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
        protected override Task<AgentResponse> RunCoreAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
        protected override IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
    }
}
