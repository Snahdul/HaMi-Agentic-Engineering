using System.Text.Json;
using HaMi.Agentic.Agents;
using HaMi.Agentic.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OllamaSharp;

namespace HaMi.Agentic.Ollama.Acceptance;

[TestClass]
[DoNotParallelize]
[TestCategory("Acceptance")]
[TestCategory("Ollama")]
public sealed class OllamaAcceptanceTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Description("With the configured local model, each historical routing reference selects the expected offered agent instance, preserves the validated input and completes exactly one routing response without executing an agent.")]
    [TestCategory("Routing")]
    [DataRow("Wie warm ist es gerade in Trier?", "weather")]
    [DataRow("Regnet es morgen in Hamburg?", "weather")]
    [DataRow("Wie entstehen Gewitter?", "knowledge")]
    [DataRow("Warum ist der Himmel blau?", "knowledge")]
    [DataRow("Was ist eine Primzahl?", "knowledge")]
    [DataRow("Kannst du das für mich erledigen?", "assistance")]
    [DataRow("Ich brauche Hilfe.", "assistance")]
    [DataRow("Buche mir einen Flug nach Rom.", "assistance")]
    [DataRow("Überweise 100 Euro.", "assistance")]
    [DataRow("Implementiere einen C#-Taschenrechner.", "assistance")]
    public async Task Route_HistoricalReferenceCases_SelectsOfferedInstance(string question, string expectedAgent)
    {
        using var fixture = CreateFixture();
        AIAgent[] offered =
        [
            new RoutingReferenceAgent("weather",
                "Retrieves current weather conditions, meteorological observations and weather forecasts for specified locations and times."),
            ..fixture.Agents
        ];
        using var reader = new StringReader(question);
        var result = await fixture.Provider.GetRequiredService<AgenticApplication>().ExecuteAsync(
            reader, 1000, offered, fixture.Token);
        Assert.IsInstanceOfType<AgentSelected>(result.Value);
        var selected = (AgentSelected)result.Value;
        Assert.AreSame(offered.Single(agent => agent.Id == expectedAgent), selected.Agent);
        Assert.AreEqual(question, selected.Input.Text);
        Assert.HasCount(1, fixture.Responses);
        Assert.AreEqual(ChatFinishReason.Stop, fixture.Responses[0].FinishReason);
    }

    [TestMethod]
    [Description("With the configured local model, a Knowledge or Assistance request yields the expected route and a nonblank completed answer containing the specified reference fragment, with exactly two completed single-text assistant responses.")]
    [TestCategory("Processing")]
    [DataRow("Warum ist der Himmel blau?", "knowledge", "Rayleigh")]
    [DataRow("Kannst du das für mich erledigen?", "assistance", "?")]
    public async Task Process_RealModel_SelectsAndExecutesNativeAgent(
        string question, string expectedAgent, string expectedAnswerFragment)
    {
        using var fixture = CreateFixture();
        using var input = new StringReader(question);
        // Only the two actual native text-only instances are authorized.
        var result = await fixture.Provider.GetRequiredService<AgenticProcessing>().ProcessAsync(
            input, 1000, fixture.Agents, fixture.Agents, fixture.Token);
        Assert.IsInstanceOfType<AgentExecutionCompleted>(result.Value);
        var completed = (AgentExecutionCompleted)result.Value;
        Assert.HasCount(2, fixture.Responses);
        using var proposal = JsonDocument.Parse(fixture.Responses[0].Text);
        Assert.AreEqual(expectedAgent, proposal.RootElement.GetProperty("route").GetString());
        foreach (var response in fixture.Responses)
        {
            Assert.AreEqual(ChatFinishReason.Stop, response.FinishReason);
            Assert.HasCount(1, response.Messages);
            Assert.AreEqual(ChatRole.Assistant, response.Messages[0].Role);
            Assert.HasCount(1, response.Messages[0].Contents);
            Assert.IsInstanceOfType<TextContent>(response.Messages[0].Contents[0]);
        }
        Assert.IsFalse(string.IsNullOrWhiteSpace(completed.Text));
        StringAssert.Contains(completed.Text, expectedAnswerFragment);
    }

    private ModelFixture CreateFixture()
    {
        var model = Environment.GetEnvironmentVariable("HAMI_OLLAMA_MODEL");
        if (string.IsNullOrWhiteSpace(model))
            Assert.Inconclusive("Set HAMI_OLLAMA_MODEL to an installed local model to run Ollama acceptance.");
        return new ModelFixture(model!, TestContext);
    }

    private sealed class ModelFixture : IDisposable
    {
        private readonly HttpClient http;
        private readonly IChatClient client;
        private readonly CancellationTokenSource deadline;
        public ServiceProvider Provider { get; }
        public AIAgent[] Agents { get; }
        public List<ChatResponse> Responses { get; } = [];
        public CancellationToken Token => deadline.Token;

        public ModelFixture(string model, TestContext context)
        {
            deadline = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromMinutes(5));
            http = new HttpClient(new HttpClientHandler
            {
                UseProxy = false,
                AllowAutoRedirect = false
            })
            {
                BaseAddress = new Uri("http://127.0.0.1:11434"),
                Timeout = Timeout.InfiniteTimeSpan
            };
            client = new ChatClientBuilder(new OllamaApiClient(http, model))
                .ConfigureOptions(options =>
                {
                    options.Temperature = 0;
                    if (model == "granite4.2:8b")
                        options.Reasoning = new() { Effort = ReasoningEffort.None };
                })
                .Use(async (messages, options, inner, cancellationToken) =>
                {
                    var response = await inner.GetResponseAsync(messages, options, cancellationToken);
                    Responses.Add(response);
                    context.WriteLine($"MODEL_RESPONSE finish={response.FinishReason} tokens={response.Usage?.OutputTokenCount}");
                    context.WriteLine(response.Text);
                    return response;
                }, null)
                .Build();
            var services = new ServiceCollection();
            services.AddSingleton<IChatClient>(client);
            services.AddAgenticApplication();
            services.AddKnowledgeAgent();
            services.AddAssistanceAgent();
            Provider = services.BuildServiceProvider();
            Agents =
            [
                Provider.GetRequiredKeyedService<AIAgent>(KnowledgeAgentRegistration.Key),
                Provider.GetRequiredKeyedService<AIAgent>(AssistanceAgentRegistration.Key)
            ];
        }

        public void Dispose()
        {
            Provider.Dispose();
            client.Dispose();
            http.Dispose();
            deadline.Dispose();
        }
    }
}
