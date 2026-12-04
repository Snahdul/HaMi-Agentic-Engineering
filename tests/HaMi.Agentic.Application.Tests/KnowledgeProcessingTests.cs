using HaMi.Agentic.Agents;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Integration")]
[TestCategory("Acceptance")]
public sealed class KnowledgeProcessingTests
{
    [TestMethod]
    [Description("The shared application registration routes unchanged input to the native Knowledge or Assistance agent with the correct instructions and no tools; success, denied authorization, cancellation, provider failure and invalid responses retain their distinct results and expected call counts.")]
    [DataRow("success")]
    [DataRow("denied")]
    [DataRow("pre-cancelled")]
    [DataRow("failure")]
    [DataRow("invalid")]
    [DataRow("cancel")]
    [DataRow("assistance")]
    [DataRow("assistance-denied")]
    public async Task Process_RoutesBetweenNativeAgentsAndPreservesExecutionContract(string scenario)
    {
        var isAssistance = scenario.StartsWith("assistance", StringComparison.Ordinal);
        var denied = scenario is "denied" or "assistance-denied";
        var question = isAssistance ? "Kannst du das für mich erledigen?" : "Was ist eine Primzahl?";
        var answer = isAssistance ? "Was möchtest du erledigen?" : "Eine Primzahl ist eine natürliche Zahl größer als 1 mit genau zwei positiven Teilern.";
        using var cts = new CancellationTokenSource();
        using var client = new ScriptedClient(answer, scenario, cts, isAssistance ? "assistance" : "knowledge");
        var services = new ServiceCollection();
        services.AddSingleton<IChatClient>(client);
        services.AddAgenticApplication();
        services.AddKnowledgeAgent();
        services.AddAssistanceAgent();
        using var provider = services.BuildServiceProvider();
        var agent = provider.GetRequiredKeyedService<AIAgent>(KnowledgeAgentRegistration.Key);
        Assert.IsInstanceOfType<ChatClientAgent>(agent);
        Assert.AreEqual("knowledge", agent.Id);
        var assistance = provider.GetRequiredKeyedService<AIAgent>(AssistanceAgentRegistration.Key);
        Assert.IsInstanceOfType<ChatClientAgent>(assistance);
        Assert.AreEqual("assistance", assistance.Id);
        AIAgent[] offered = [agent, assistance];
        AIAgent[] authorized = denied ? (isAssistance ? [agent] : [assistance]) : offered;
        if (scenario == "pre-cancelled") cts.Cancel();
        using var input = new StringReader(question);
        var result = await provider.GetRequiredService<AgenticProcessing>().ProcessAsync(
            input, 1000, offered, authorized, cts.Token);

        object actual = result switch
        {
            InvalidInput x => x, ReadFailed x => x, InputLimitExceeded x => x, InputCancelled x => x,
            MissingInput x => x, BlankInput x => x, NoAgentsConfigured x => x,
            InvalidAgentCandidates x => x, InvalidIntentPrompt x => x, InvalidIntentResponse x => x,
            IntentRecognitionFailed x => x, IntentRecognitionCancelled x => x,
            AgentExecutionCompleted x => x, AgentExecutionNotAuthorized x => x,
            InvalidAgentExecutionResponse x => x, AgentExecutionFailed x => x, AgentExecutionCancelled x => x
        };
        object expected = scenario switch
        {
            "success" or "assistance" => new AgentExecutionCompleted(answer),
            "denied" or "assistance-denied" => new AgentExecutionNotAuthorized(),
            "pre-cancelled" => new InputCancelled(),
            "failure" => new AgentExecutionFailed(),
            "invalid" => new InvalidAgentExecutionResponse(),
            _ => new AgentExecutionCancelled()
        };
        Assert.AreEqual(expected, actual);
        Assert.AreEqual(scenario == "pre-cancelled" ? 0 : denied ? 1 : 2, client.Requests.Count);
        foreach (var request in client.Requests)
        {
            Assert.AreEqual(question, request.Messages.Single(m => m.Role == ChatRole.User).Text);
            Assert.AreEqual(ChatToolMode.None, request.Options?.ToolMode);
            Assert.IsTrue(request.Options?.Tools is null or { Count: 0 });
        }
        if (client.Requests.Count > 0)
        {
            var routingPrompt = client.Requests[0].Messages.Single(m => m.Role == ChatRole.System).Text;
            StringAssert.Contains(routingPrompt, agent.Description!);
            StringAssert.Contains(routingPrompt, assistance.Description!);
        }
        if (client.Requests.Count == 2)
        {
            Assert.IsInstanceOfType<ChatResponseFormatJson>(client.Requests[0].Options?.ResponseFormat);
            Assert.IsFalse(client.Requests[1].Options?.ResponseFormat is ChatResponseFormatJson);
            var expectedResource = isAssistance ? "Assistance.instructions.txt" : "Knowledge.instructions.txt";
            using var stream = typeof(KnowledgeAgentRegistration).Assembly.GetManifestResourceStream(expectedResource)!;
            using var reader = new StreamReader(stream);
            Assert.AreEqual(reader.ReadToEnd(), client.Requests[1].Options?.Instructions);
        }
    }

    private sealed class ScriptedClient(string answer, string scenario, CancellationTokenSource cts, string route) : IChatClient
    {
        public List<(ChatMessage[] Messages, ChatOptions? Options)> Requests { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Requests.Add((messages.ToArray(), options));
            if (Requests.Count == 1)
                return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, System.Text.Json.JsonSerializer.Serialize(new { route })))
                    { FinishReason = ChatFinishReason.Stop });
            if (Requests.Count != 2) throw new AssertFailedException("Unexpected additional model request.");
            if (scenario == "failure") throw new InvalidOperationException("Provider failure.");
            if (scenario == "cancel")
            {
                cts.Cancel();
                return Task.FromCanceled<ChatResponse>(cancellationToken);
            }
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer))
                { FinishReason = scenario == "invalid" ? ChatFinishReason.Length : ChatFinishReason.Stop });
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new AssertFailedException("Unexpected streaming request.");
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
