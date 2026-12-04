using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Integration")]
[TestCategory("Contract")]
public sealed class AgenticApplicationTests
{
    private static readonly AIAgent Weather = new RoutingTestAgent("weather", "Provides current weather and forecasts.");
    private static readonly AIAgent Education = new RoutingTestAgent("education", "Explains concepts and supports learning.");
    private static readonly AIAgent[] Agents = [Weather, Education];
    private static AIAgent[] UnreadableAgents => [new RoutingTestAgent("unused", null, true)];

    [TestMethod]
    [TestCategory("Acceptance")]
    [Description("The complete application path preserves normalized text and selects the original DI-provided agent without executing it.")]
    [DataRow("Wie ist das Wetter in Trier?", "weather")]
    [DataRow("Wie wird das Wetter morgen in Berlin?", "weather")]
    [DataRow("Wie funktioniert eine Wettervorhersage?", "education")]
    [DataRow("Wo kommt das Wetter her?", "education")]
    [DataRow("Wie ist das Wetter?", "weather")]
    [DataRow("Wie ist das  Wetter in Trier?", "weather")]
    public async Task Execute_ValidInputWithAgents_ReturnsSelectedAgent(string text, string id)
    {
        using var reader = new StringReader("  " + text + "  ");
        using var client = new RoutingTestClient(Selected(id));
        var services = new ServiceCollection();
        services.AddSingleton<IChatClient>(client);
        services.AddSingleton<IntentRecognition>();
        services.AddSingleton<AgentRouting>();
        services.AddSingleton<AgenticApplication>();
        services.AddSingleton<AIAgent>(Weather);
        services.AddKeyedSingleton<AIAgent>("education-registration", Education);
        using var provider = services.BuildServiceProvider();
        AIAgent[] offered = [.. provider.GetServices<AIAgent>(), provider.GetRequiredKeyedService<AIAgent>("education-registration")];

        var result = Match(await provider.GetRequiredService<AgenticApplication>()
            .ExecuteAsync(reader, 100, offered, CancellationToken.None));

        Assert.IsInstanceOfType<AgentSelected>(result);
        Assert.AreSame(offered.Single(agent => agent.Id == id), ((AgentSelected)result).Agent);
        Assert.AreEqual("test intent", ((AgentSelected)result).Intent);
        Assert.AreEqual(1, client.Calls);
        Assert.HasCount(2, client.Messages);
        Assert.AreEqual(ChatRole.System, client.Messages[0].Role);
        StringAssert.Contains(client.Messages[0].Text, Weather.Description!);
        StringAssert.Contains(client.Messages[0].Text, Education.Description!);
        Assert.AreEqual(ChatRole.User, client.Messages[1].Role);
        Assert.AreEqual(text, client.Messages[1].Text);
        Assert.AreEqual(-1, reader.Peek());
    }

    [TestMethod]
    [TestCategory("Acceptance")]
    [Description("A received and validated input without offered agents produces NoAgentsConfigured without a model request.")]
    public async Task Execute_ValidInputWithoutAgents_ReturnsNoAgentsConfigured()
    {
        using var reader = new StringReader("  Hallo HaMi  ");
        using var client = new RoutingTestClient(Selected("weather"));
        var result = Match(await CreateApplication(client).ExecuteAsync(reader, 100, [], CancellationToken.None));

        Assert.AreEqual(new NoAgentsConfigured(), result);
        Assert.AreEqual(-1, reader.Peek());
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("A missing input reader produces InvalidInput before agent metadata or model access.")]
    public async Task Execute_NullReader_ReturnsInvalidInput()
    {
        using var client = new RoutingTestClient(Selected("weather"));
        var result = Match(await CreateApplication(client).ExecuteAsync(null, 100, UnreadableAgents, CancellationToken.None));

        Assert.AreEqual(new InvalidInput(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("A negative character limit produces InvalidInput without consuming the reader or accessing agents.")]
    public async Task Execute_NegativeLimit_ReturnsInvalidInput()
    {
        using var reader = new StringReader("Hallo");
        using var client = new RoutingTestClient(Selected("weather"));
        var result = Match(await CreateApplication(client).ExecuteAsync(reader, -1, UnreadableAgents, CancellationToken.None));

        Assert.AreEqual(new InvalidInput(), result);
        Assert.AreEqual((int)'H', reader.Peek());
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("Empty or whitespace-only text produces BlankInput before agent metadata or model access, including an empty configuration.")]
    [DataRow("", true)]
    [DataRow("  \t\r\n  ", true)]
    [DataRow("", false)]
    public async Task Execute_BlankInput_ReturnsBlankInput(string text, bool hasAgents)
    {
        using var reader = new StringReader(text);
        using var client = new RoutingTestClient(Selected("weather"));
        var result = Match(await CreateApplication(client).ExecuteAsync(reader, 100, hasAgents ? UnreadableAgents : [], CancellationToken.None));

        Assert.AreEqual(new BlankInput(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("Excess input produces InputLimitExceeded before agent metadata or model access.")]
    public async Task Execute_ExcessInput_ReturnsInputLimitExceeded()
    {
        using var reader = new StringReader("Hallo");
        using var client = new RoutingTestClient(Selected("weather"));
        var result = Match(await CreateApplication(client).ExecuteAsync(reader, 2, UnreadableAgents, CancellationToken.None));

        Assert.AreEqual(new InputLimitExceeded(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("Cancellation before reception preserves InputCancelled and does not consume input or access agents.")]
    public async Task Execute_Cancelled_ReturnsInputCancelled()
    {
        using var reader = new StringReader("Hallo");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var client = new RoutingTestClient(Selected("weather"));
        var result = Match(await CreateApplication(client).ExecuteAsync(reader, 100, UnreadableAgents, cancellation.Token));

        Assert.AreEqual(new InputCancelled(), result);
        Assert.AreEqual((int)'H', reader.Peek());
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("A reader failure is returned as ReadFailed without agent metadata or model access.")]
    public async Task Execute_DisposedReader_ReturnsReadFailed()
    {
        var reader = new StringReader("Hallo");
        reader.Dispose();
        using var client = new RoutingTestClient(Selected("weather"));
        var result = Match(await CreateApplication(client).ExecuteAsync(reader, 100, UnreadableAgents, CancellationToken.None));

        Assert.AreEqual(new ReadFailed(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("Invalid candidate configuration reaches the application boundary without a model request.")]
    public async Task Execute_InvalidCandidates_ReturnsInvalidAgentCandidates()
    {
        using var reader = new StringReader("weather");
        using var client = new RoutingTestClient(Selected("weather"));
        var result = Match(await CreateApplication(client).ExecuteAsync(reader, 100, [Weather, Weather], CancellationToken.None));

        Assert.AreEqual(new InvalidAgentCandidates(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("Clarification, unsupported intent, invalid response, prompt failure, client failure and model cancellation remain distinct application outcomes.")]
    [DataRow("clarification", "Kannst du mir beim Wetter helfen?")]
    [DataRow("unsupported", "Implementiere einen C#-Taschenrechner.")]
    [DataRow("unknown", "weather")]
    [DataRow("invalid", "weather")]
    [DataRow("client-failure", "weather")]
    [DataRow("cancel", "weather")]
    [DataRow("prompt", "weather")]
    public async Task Execute_Nonselection_PreservesRoutingOutcome(string scenario, string text)
    {
        using var reader = new StringReader(text);
        using var cts = new CancellationTokenSource();
        using var client = new RoutingTestClient(scenario switch
        {
            "clarification" => """{"status":"clarification","intent":"","candidateId":"","question":"Which?"}""",
            "unsupported" => """{"status":"unsupported","intent":"other","candidateId":"","question":""}""",
            "unknown" => Selected("unknown"),
            _ => "invalid"
        }, scenario, cts);
        var recognition = scenario == "prompt"
            ? new IntentRecognition(client, Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".prompty"))
            : new IntentRecognition(client);

        var result = Match(await new AgenticApplication(new AgentRouting(recognition))
            .ExecuteAsync(reader, 100, Agents, cts.Token));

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
        Assert.AreEqual(-1, reader.Peek());
    }

    private static AgenticApplication CreateApplication(IChatClient client)
        => new(new AgentRouting(new IntentRecognition(client)));

    private static string Selected(string id) => JsonSerializer.Serialize(new
    {
        status = "selected", intent = "test intent", candidateId = id, question = ""
    });

    private static object Match(ApplicationResult result) => result switch
    {
        InvalidInput invalid => invalid,
        ReadFailed failed => failed,
        InputLimitExceeded exceeded => exceeded,
        InputCancelled cancelled => cancelled,
        MissingInput missing => missing,
        BlankInput blank => blank,
        NoAgentsConfigured none => none,
        AgentSelected selected => selected,
        IntentClarificationRequired clarification => clarification,
        UnsupportedIntent unsupported => unsupported,
        InvalidAgentCandidates invalid => invalid,
        InvalidIntentPrompt invalid => invalid,
        InvalidIntentResponse invalid => invalid,
        IntentRecognitionFailed failed => failed,
        IntentRecognitionCancelled cancelled => cancelled
    };
}
