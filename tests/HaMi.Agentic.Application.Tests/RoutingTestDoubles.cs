using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

internal sealed class RoutingTestAgent(string id, string? description, bool rejectMetadata = false) : AIAgent
{
    protected override string IdCore => rejectMetadata ? throw new AssertFailedException("Metadata must not be accessed.") : id;
    public override string Name => "Same display name";
    public override string? Description => rejectMetadata ? throw new AssertFailedException("Metadata must not be accessed.") : description;
    protected override ValueTask<AgentSession> CreateSessionCoreAsync(CancellationToken cancellationToken = default)
        => throw new AssertFailedException("Session creation is outside routing.");
    protected override ValueTask<JsonElement> SerializeSessionCoreAsync(AgentSession session, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default)
        => throw new AssertFailedException("Session serialization is outside routing.");
    protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(JsonElement serializedSession, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default)
        => throw new AssertFailedException("Session deserialization is outside routing.");
    protected override Task<AgentResponse> RunCoreAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
        => throw new AssertFailedException("Agent execution is outside routing.");
    protected override IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
        => throw new AssertFailedException("Agent execution is outside routing.");
}

internal sealed class RoutingTestClient(string response, string scenario = "", CancellationTokenSource? cts = null) : IChatClient
{
    public int Calls { get; private set; }
    public List<ChatMessage> Messages { get; private set; } = [];
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Calls++;
        Messages = messages.ToList();
        if (scenario == "client-failure") throw new InvalidOperationException("test failure");
        if (scenario == "cancel")
        {
            cts!.Cancel();
            return Task.FromCanceled<ChatResponse>(cancellationToken);
        }
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, response)) { FinishReason = ChatFinishReason.Stop });
    }
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => throw new AssertFailedException("Streaming is outside routing.");
    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}
