using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Contract")]
public sealed class AgentRoutingTests
{
    private static readonly AIAgent Weather = new StubAgent("weather", "Provides current weather and forecasts.");
    private static readonly AIAgent Education = new StubAgent("education", "Explains concepts and supports learning.");
    private static readonly AIAgent[] Agents = [Weather, Education];

    [TestMethod]
    [TestCategory("Integration")]
    [TestCategory("Acceptance")]
    [Description("A native DI-provided agent with the proposed instance ID is returned unchanged, independently of display names and registration order.")]
    [DataRow("Wie ist das Wetter in Trier?", "weather")]
    [DataRow("Wie funktioniert eine Wettervorhersage?", "education")]
    [DataRow("Explain this contract", "legal")]
    public async Task Route_DiProvidedAgents_ReturnsExactSelectedInstance(string text, string id)
    {
        AIAgent legal = new StubAgent("legal", "Analyzes contracts.");
        var services = new ServiceCollection();
        services.AddSingleton<AIAgent>(Education);
        services.AddSingleton<AIAgent>(Weather);
        services.AddKeyedSingleton<AIAgent>("legal-registration", legal);
        using var provider = services.BuildServiceProvider();
        AIAgent[] offered = [.. provider.GetServices<AIAgent>(), provider.GetRequiredKeyedService<AIAgent>("legal-registration")];
        using var client = new StubClient(Selected(id));
        var router = new AgentRouting(new IntentRecognition(client));

        var result = Match(await router.RouteAsync(Validate(text), offered, CancellationToken.None));

        Assert.IsInstanceOfType<AgentSelected>(result);
        Assert.AreSame(offered.Single(agent => agent.Id == id), ((AgentSelected)result).Agent);
        Assert.AreEqual("test intent", ((AgentSelected)result).Intent);
        Assert.AreEqual(1, client.Calls);
        Assert.HasCount(2, client.Messages);
        foreach (var agent in offered)
        {
            StringAssert.Contains(client.Messages[0].Text, agent.Id);
            StringAssert.Contains(client.Messages[0].Text, agent.Description!);
        }
        Assert.AreEqual(text, client.Messages[1].Text);
    }

    [TestMethod]
    [TestCategory("Unit")]
    [Description("An empty snapshot produces NoAgentCandidates without contacting a model.")]
    public async Task Route_NoAgents_ReturnsNoAgentCandidates()
    {
        using var client = new StubClient(Selected("weather"));
        var result = Match(await new AgentRouting(new IntentRecognition(client)).RouteAsync(Validate("weather"), [], CancellationToken.None));
        Assert.AreEqual(new NoAgentCandidates(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [TestCategory("Integration")]
    [Description("Duplicate instance identifiers and absent or blank descriptions are rejected by the existing candidate validation boundary.")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public async Task Route_InvalidAgentMetadata_ReturnsInvalidAgentCandidates(int scenario)
    {
        AIAgent[] offered = scenario switch
        {
            0 => [Weather, new StubAgent("weather", "Other")],
            1 => [new StubAgent("missing", null)],
            _ => [new StubAgent("blank", " ")]
        };
        using var client = new StubClient(Selected("weather"));
        var result = Match(await new AgentRouting(new IntentRecognition(client)).RouteAsync(Validate("weather"), offered, CancellationToken.None));
        Assert.AreEqual(new InvalidAgentCandidates(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [TestCategory("Unit")]
    [Description("Cancellation before routing prevents metadata access and model calls.")]
    public async Task Route_PreCancelled_DoesNotAccessMetadata()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var client = new StubClient(Selected("weather"));
        AIAgent[] offered = [new StubAgent("weather", null, true)];
        var result = Match(await new AgentRouting(new IntentRecognition(client)).RouteAsync(Validate("weather"), offered, cts.Token));
        Assert.AreEqual(new IntentRecognitionCancelled(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [TestCategory("Integration")]
    [Description("Nonselection outcomes from intent recognition remain distinct and never produce an agent.")]
    [DataRow("unknown")]
    [DataRow("clarification")]
    [DataRow("unsupported")]
    [DataRow("invalid")]
    [DataRow("client-failure")]
    [DataRow("cancel")]
    [DataRow("prompt")]
    public async Task Route_Nonselection_PreservesResult(string scenario)
    {
        using var cts = new CancellationTokenSource();
        using var client = new StubClient(scenario switch
        {
            "unknown" => Selected("other"),
            "clarification" => """{"status":"clarification","intent":"","candidateId":"","question":"Which?"}""",
            "unsupported" => """{"status":"unsupported","intent":"other","candidateId":"","question":""}""",
            _ => "invalid"
        }, scenario, cts);
        var recognition = scenario == "prompt"
            ? new IntentRecognition(client, Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".prompty"))
            : new IntentRecognition(client);

        var result = Match(await new AgentRouting(recognition).RouteAsync(Validate("weather"), Agents, cts.Token));

        object expected = scenario switch
        {
            "clarification" => new IntentClarificationRequired("Which?"),
            "unsupported" => new UnsupportedIntent("other"),
            "client-failure" => new IntentRecognitionFailed(),
            "cancel" => new IntentRecognitionCancelled(),
            "prompt" => new InvalidIntentPrompt(),
            _ => new InvalidIntentResponse()
        };
        Assert.AreEqual(expected, result);
        Assert.AreEqual(scenario == "prompt" ? 0 : 1, client.Calls);
    }

    private static string Selected(string id) => JsonSerializer.Serialize(new
    {
        status = "selected", intent = "test intent", candidateId = id, question = ""
    });

    private static ValidatedInput Validate(string text) => ValidatedInput.Create(new TextReceived(text)) switch
    {
        ValidatedInput input => input,
        MissingInput or BlankInput => throw new AssertFailedException("Expected valid test input.")
    };

    private static object Match(AgentRoutingResult result) => result switch
    {
        AgentSelected selected => selected,
        IntentClarificationRequired clarification => clarification,
        UnsupportedIntent unsupported => unsupported,
        NoAgentCandidates none => none,
        InvalidAgentCandidates invalid => invalid,
        InvalidIntentPrompt invalid => invalid,
        InvalidIntentResponse invalid => invalid,
        IntentRecognitionFailed failed => failed,
        IntentRecognitionCancelled cancelled => cancelled
    };

    private sealed class StubAgent(string id, string? description, bool rejectMetadata = false) : AIAgent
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

    private sealed class StubClient(string response, string scenario = "", CancellationTokenSource? cts = null) : IChatClient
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
}
