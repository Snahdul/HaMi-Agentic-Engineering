using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class AgentRoutingTests
{
    private static readonly OfferedCapability Weather = new("weather", "Aktuelle Wetterdaten und Prognosen", ExecutionPolicy.CapabilityBound);
    private static readonly OfferedCapability Education = new("education", "Wissen vermitteln und Sachverhalte erklären", ExecutionPolicy.ModelEnabled);
    private static readonly OfferedCapability Local = new("local", "Lokale Wetterdaten", ExecutionPolicy.CapabilityBound);

    public TestContext TestContext { get; set; } = null!;

    private static IntentRecognized Intent(string goal) => IntentRecognized.Create(
        ValidatedInput.Create(new InputReceived("Original: " + goal)) switch
        {
            ValidatedInput value => value,
            BlankInput => throw new AssertFailedException("Invalid fixture")
        }, goal) switch
    {
        IntentRecognized value => value,
        IntentUnclear => throw new AssertFailedException("Unclear"),
        IntentRecognitionFailed => throw new AssertFailedException("Failed"),
        IntentRecognitionCancelled => throw new AssertFailedException("Cancelled")
    };

    [TestMethod]
    [Description("R01–R03/R07: native structured-output transport and binding to original intent and offered instance; fixture does not establish semantic quality.")]
    [DataRow("Aktuelle Wetterinformation für Trier erhalten", "weather")]
    [DataRow("Begriff Wetter erklären", "education")]
    [DataRow("Begriff Klima erklären", "education")]
    [DataRow("Aktuelle Wetterinformation erhalten", "weather")]
    [DataRow("Wetter und Klima erklären und vergleichen", "education")]
    public async Task Selected_PreservesIdentity(string goal, string id)
    {
        var intent = Intent(goal);
        using var client = new FixtureClient(JsonSerializer.Serialize(new { suitableCandidates = new[] { id } }));
        var result = await new AgentRouting(new MafCapabilityMatcher(client)).RouteAsync(intent, [Weather, Education], [], TestContext.CancellationToken);
        var selected = result switch
        {
            RouteSelected value => value,
            RouteSelectionRequired => throw new AssertFailedException("Selection required"),
            NoSuitableRoute => throw new AssertFailedException("No route"),
            RoutingFailed => throw new AssertFailedException("Failed"),
            RoutingCancelled => throw new AssertFailedException("Cancelled")
        };
        Assert.AreSame(intent, selected.Intent);
        Assert.AreSame(id == "weather" ? Weather : Education, selected.Capability);
        Assert.AreEqual(1, client.Calls);
        Assert.IsTrue(client.Structured);
        Assert.IsFalse(client.HasTools);
        using var input = JsonDocument.Parse(client.UserText!);
        Assert.AreEqual(goal, input.RootElement.GetProperty("goal").GetString());
        var offers = input.RootElement.GetProperty("capabilities");
        Assert.AreEqual(2, offers.GetArrayLength());
        Assert.AreEqual("CapabilityBound", offers[0].GetProperty("executionPolicy").GetString());
        Assert.AreEqual("ModelEnabled", offers[1].GetProperty("executionPolicy").GetString());
        Assert.IsFalse(string.IsNullOrWhiteSpace(client.SystemText));
    }

    [TestMethod]
    [Description("R04/R05: valid empty match is distinct from failure; one offered candidate is not automatically suitable.")]
    [DataRow("C#-Test erstellen")]
    [DataRow("Klima erklären")]
    [DataRow("Wetter abrufen und C#-Test erstellen")]
    public async Task NoMatch_IsDistinct(string goal)
    {
        var intent = Intent(goal);
        using var client = new FixtureClient("""{"suitableCandidates":[]}""");
        var result = await new AgentRouting(new MafCapabilityMatcher(client)).RouteAsync(intent, [Weather], [], TestContext.CancellationToken);
        Assert.IsTrue(result is NoSuitableRoute);
        if (result is NoSuitableRoute noRoute) Assert.AreSame(intent, noRoute.Intent);
        Assert.AreEqual(1, client.Calls);
    }

    [TestMethod]
    [Description("R06: valid empty offer avoids matching; cancellation takes precedence.")]
    public async Task EmptyOffer()
    {
        using var client = new FixtureClient("{}");
        var router = new AgentRouting(new MafCapabilityMatcher(client));
        var intent = Intent("Wetter");
        Assert.IsTrue(await router.RouteAsync(intent, [], [], TestContext.CancellationToken) is NoSuitableRoute);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.IsTrue(await router.RouteAsync(intent, [], [], cts.Token) is RoutingCancelled);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("R08: explicit ordered preferences only among suitable candidates; offer and model ordering irrelevant.")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Preference_OnlyAmongMatches(bool reverse)
    {
        using var client = new FixtureClient(reverse ? """{"suitableCandidates":["local","weather"]}""" : """{"suitableCandidates":["weather","local"]}""");
        OfferedCapability[] offers = reverse ? [Local, Education, Weather] : [Weather, Education, Local];
        var result = await new AgentRouting(new MafCapabilityMatcher(client)).RouteAsync(Intent("Wetter"), offers, ["absent","education","local","weather"], TestContext.CancellationToken);
        Assert.IsTrue(result is RouteSelected);
        if (result is RouteSelected selected) Assert.AreSame(Local, selected.Capability);
    }

    [TestMethod]
    [Description("R09: unresolved matching alternatives retain distinct original instances and cannot be mutated through the input list.")]
    public async Task ChoiceRequired_SnapshotsAlternatives()
    {
        var intent = Intent("Wetter");
        var offers = new List<OfferedCapability> { Weather, Education, Local };
        using var client = new FixtureClient("""{"suitableCandidates":["local","weather"]}""") { OnCall = () => offers.Clear() };
        var result = await new AgentRouting(new MafCapabilityMatcher(client)).RouteAsync(intent, offers, ["education"], TestContext.CancellationToken);
        Assert.IsTrue(result is RouteSelectionRequired);
        if (result is RouteSelectionRequired choice)
        {
            Assert.AreSame(intent, choice.Intent);
            Assert.AreEqual(2, choice.Capabilities.Count);
            Assert.IsTrue(choice.Capabilities.Any(c => ReferenceEquals(c, Weather)));
            Assert.IsTrue(choice.Capabilities.Any(c => ReferenceEquals(c, Local)));
            if (choice.Capabilities is IList<OfferedCapability> list)
                Assert.ThrowsExactly<NotSupportedException>(() => list.Clear());
        }
    }

    [TestMethod]
    [Description("R10: malformed, incomplete or unbound candidate output cannot authorize a route.")]
    [DataRow("not JSON")]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("""{"suitableCandidates":null}""")]
    [DataRow("""{"suitableCandidates":[null]}""")]
    [DataRow("""{"suitableCandidates":[""]}""")]
    [DataRow("""{"suitableCandidates":["weather","unknown"]}""")]
    [DataRow("""{"suitableCandidates":["weather","weather"]}""")]
    [DataRow("""{"suitableCandidates":["Weather"]}""")]
    [DataRow("""{"suitableCandidates":"weather"}""")]
    [DataRow("""{"suitableCandidates":["weather"],"extra":1}""")]
    [DataRow("""{"suitableCandidates":["weather"],"suitableCandidates":[]}""")]
    public async Task InvalidOutput_Fails(string json)
    {
        using var client = new FixtureClient(json);
        Assert.IsTrue(await new AgentRouting(new MafCapabilityMatcher(client)).RouteAsync(Intent("Wetter"), [Weather], [], TestContext.CancellationToken) is RoutingFailed);
        Assert.AreEqual(1, client.Calls);
    }

    [TestMethod]
    [Description("Invalid offers and preferences fail without a matcher call.")]
    public async Task InvalidOffers_FailWithoutCall()
    {
        using var client = new FixtureClient("{}");
        var router = new AgentRouting(new MafCapabilityMatcher(client));
        var intent = Intent("Wetter");
        OfferedCapability[][] invalid = [
            [Weather, Weather with { Description = "different" }],
            [Weather with { Id = "" }], [Weather with { Id = " weather" }],
            [Weather with { Description = " " }], [Weather with { ExecutionPolicy = (ExecutionPolicy)42 }],
            [null!]
        ];
        foreach (var offers in invalid)
            Assert.IsTrue(await router.RouteAsync(intent, offers, [], TestContext.CancellationToken) is RoutingFailed);
        foreach (string[] prefs in new string[][] { ["weather","weather"], [""], [" weather"], [null!] })
            Assert.IsTrue(await router.RouteAsync(intent, [Weather], prefs, TestContext.CancellationToken) is RoutingFailed);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("R11: incomplete finish reason and provider exception are technical failures.")]
    public async Task TechnicalFailure()
    {
        using var incomplete = new FixtureClient("""{"suitableCandidates":["weather"]}""") { FinishReason = ChatFinishReason.Length };
        using var faulty = new FixtureClient("") { Error = new InvalidOperationException("fixture") };
        foreach (var client in new[] { incomplete, faulty })
            Assert.IsTrue(await new AgentRouting(new MafCapabilityMatcher(client)).RouteAsync(Intent("Wetter"), [Weather], [], TestContext.CancellationToken) is RoutingFailed);
    }

    [TestMethod]
    [Description("R12: pre-cancellation and cancellation during matching never yield a route.")]
    public async Task Cancellation()
    {
        using var client = new FixtureClient("""{"suitableCandidates":["weather"]}""");
        var router = new AgentRouting(new MafCapabilityMatcher(client));
        using var before = new CancellationTokenSource();
        before.Cancel();
        Assert.IsTrue(await router.RouteAsync(Intent("Wetter"), [Weather], [], before.Token) is RoutingCancelled);
        Assert.AreEqual(0, client.Calls);
        using var during = new CancellationTokenSource();
        client.OnCall = during.Cancel;
        Assert.IsTrue(await router.RouteAsync(Intent("Wetter"), [Weather], [], during.Token) is RoutingCancelled);
        Assert.AreEqual(1, client.Calls);
        using var aborted = new FixtureClient("") { Error = new OperationCanceledException() };
        Assert.IsTrue(await new AgentRouting(new MafCapabilityMatcher(aborted)).RouteAsync(Intent("Wetter"), [Weather], [], TestContext.CancellationToken) is RoutingCancelled);
    }

    [TestMethod]
    [Description("Result construction and properties protect the public routing outcome boundary.")]
    public void Results_ConstructionControlled()
    {
        foreach (var type in new[] { typeof(RouteSelected), typeof(RouteSelectionRequired), typeof(NoSuitableRoute) })
        {
            Assert.IsTrue(type.IsSealed);
            Assert.AreEqual(0, type.GetConstructors().Length);
            Assert.IsTrue(type.GetProperties().All(p => !p.CanWrite));
        }
    }

    private sealed class FixtureClient(string json) : IChatClient
    {
        public int Calls { get; private set; }
        public string? UserText { get; private set; }
        public string? SystemText { get; private set; }
        public bool Structured { get; private set; }
        public bool HasTools { get; private set; }
        public ChatFinishReason FinishReason { get; init; } = ChatFinishReason.Stop;
        public Exception? Error { get; init; }
        public Action? OnCall { get; set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            UserText = messages.Single(m => m.Role == ChatRole.User).Text;
            SystemText = messages.Single(m => m.Role == ChatRole.System).Text;
            Structured = options?.ResponseFormat is ChatResponseFormatJson { Schema: not null };
            HasTools = options?.Tools?.Count > 0;
            OnCall?.Invoke();
            if (Error is not null)
                return Task.FromException<ChatResponse>(Error);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, json)) { FinishReason = FinishReason });
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new AssertFailedException("Unexpected streaming call");
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
        public void Dispose() { }
    }
}
