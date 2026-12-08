using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using System.Text.Json;

Console.WriteLine("AgenticStarter - OFFLINE DUMMY SMOKE (no real model)");
var knowledge = new DummyAgent("knowledge", "Explains concepts", "KNOWLEDGE_DUMMY");
var weather = new DummyAgent("weather", "Weather information", "WEATHER_DUMMY");
DummyAgent[] agents = [knowledge, weather];
(string Input, string Goal, string[] Candidates, string? Output)[] cases =
[
    ("Wie ist das Wetter in Trier?", "Wetter in Trier", ["weather"], "WEATHER_DUMMY"),
    ("Wie ist das Wetter?", "Wetter erfahren", ["weather"], "WEATHER_DUMMY"),
    ("Was ist Wetter?", "Wetter erklären", ["knowledge"], "KNOWLEDGE_DUMMY"),
    ("Was ist Klima?", "Klima erklären", ["knowledge"], "KNOWLEDGE_DUMMY"),
    ("Schreibe einen C#-Test.", "C#-Test schreiben", [], null)
];
var responses = cases.SelectMany(c => new[]
{
    JsonSerializer.Serialize(new { recognized = true, goal = c.Goal }),
    JsonSerializer.Serialize(new { suitableCandidates = c.Candidates })
});
using var client = new OfflineClient(responses);
var processing = new AgentProcessing<DummyAgentOutput>(
    new MafIntentRecognition(client),
    new AgentRouting(new MafCapabilityMatcher(client)),
    agents,
    (route, executor) => agents.Any(a => ReferenceEquals(a, executor) &&
        ReferenceEquals(a.Capability, route.Capability)),
    []);
var ticks = new HashSet<long>();
foreach (var (input, _, candidates, expected) in cases)
{
    var before = agents.Select(a => a.Invocations).ToArray();
    var start = DateTime.UtcNow.Ticks;
    var result = await processing.ProcessAsync(input);
    var success = result switch
    {
        ExecutionCompleted<DummyAgentOutput> completed =>
            expected is not null && completed.Output.Value == expected &&
            completed.Output.UtcTicks >= start && completed.Output.UtcTicks <= DateTime.UtcNow.Ticks &&
            ticks.Add(completed.Output.UtcTicks),
        NoSuitableRoute => expected is null,
        InputMissing => false, BlankInput => false, IntentUnclear => false,
        IntentRecognitionFailed => false, RouteSelectionRequired => false, RoutingFailed => false,
        ExecutionDenied => false, ExecutionAuthorizationFailed => false, ExecutionFailed => false,
        ProcessingCancelled => false, ProcessingCoordinationFailed => false, null => false
    };
    if (!success || agents.Where((a, i) => a.Invocations != before[i] +
            (candidates.Contains(a.Capability.Id) ? 1 : 0)).Any()) return 1;
    Console.WriteLine($"PASS: {input}");
}
if (client.Calls != 10 || knowledge.Invocations != 2 || weather.Invocations != 2 || ticks.Count != 4) return 1;
Console.WriteLine("M3_TEMPLATE_SMOKE_PASS");
return 0;

sealed record DummyAgentOutput(string Value, long UtcTicks);

sealed class DummyAgent(string id, string description, string value) : IAgentExecution<DummyAgentOutput>
{
    public OfferedCapability Capability { get; } = new(id, description, ExecutionPolicy.CapabilityBound);
    public int Invocations { get; private set; }
    public Task<ExecutionResult<DummyAgentOutput>> ExecuteAsync(ExecutionGranted<DummyAgentOutput> authorization,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult<ExecutionResult<DummyAgentOutput>>(new ExecutionCancelled());
        if (!ReferenceEquals(authorization.Executor, this) || !ReferenceEquals(authorization.Route.Capability, Capability))
            return Task.FromResult<ExecutionResult<DummyAgentOutput>>(new ExecutionFailed());
        Invocations++;
        var output = new DummyAgentOutput(value, DateTime.UtcNow.Ticks);
        ExecutionResult<DummyAgentOutput> result = cancellationToken.IsCancellationRequested
            ? new ExecutionCancelled() : ExecutionCompleted<DummyAgentOutput>.Create(output);
        return Task.FromResult(result);
    }
}

// Deterministic test double. Not a real provider and not a semantic oracle.
sealed class OfflineClient(IEnumerable<string> responses) : IChatClient
{
    private readonly Queue<string> pending = new(responses);
    public int Calls { get; private set; }
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        if (options?.ResponseFormat is not ChatResponseFormatJson { Schema: not null } ||
            options.Tools?.Count > 0 || !messages.Any(m => m.Role == ChatRole.System && !string.IsNullOrWhiteSpace(m.Text)) ||
            !pending.TryDequeue(out var response))
            return Task.FromException<ChatResponse>(new InvalidOperationException("Unexpected smoke-test request"));
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, response))
            { FinishReason = ChatFinishReason.Stop });
    }
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Unexpected smoke-test streaming");
    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    public void Dispose() { }
}
