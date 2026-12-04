using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Contract")]
public sealed class AgentExecutionTests
{
    [TestMethod]
    [Description("Only the authorized selected instance is invoked once with the unchanged validated input and supplied cancellation token, without run options, and returns the exact answer.")]
    public async Task Execute_AuthorizedSelection_PassesOriginalTextAndReturnsExactAnswer()
    {
        const string input = "Was ist eine Primzahl?\nBitte mit Beispiel.";
        const string output = "  Eine Primzahl hat genau zwei positive Teiler.\nBeispiel: 7.  ";
        using var cts = new CancellationTokenSource();
        var agent = new ExecutionTestAgent((_, _) => Task.FromResult(Answer(output)));
        var other = new ExecutionTestAgent((_, _) => throw new AssertFailedException("Wrong agent."));
        var result = Match(await new AgentExecution().ExecuteAsync(
            Select(input, agent), [other, agent], cts.Token));

        Assert.AreEqual(new AgentExecutionCompleted(output), result);
        Assert.AreEqual(1, agent.Calls);
        Assert.AreEqual(0, other.Calls);
        Assert.HasCount(1, agent.Messages);
        Assert.AreEqual(ChatRole.User, agent.Messages[0].Role);
        Assert.AreEqual(input, agent.Messages[0].Text);
        Assert.AreEqual(cts.Token, agent.Token);
        Assert.IsNull(agent.Options);
    }

    [TestMethod]
    [Description("An empty authorization set or a different instance with the same ID produces AgentExecutionNotAuthorized without executing any agent.")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Execute_NoAuthorizedInstance_NeverRunsEvenWithSameId(bool sameId)
    {
        var agent = new ExecutionTestAgent((_, _) => throw new AssertFailedException("Unauthorized run."));
        var other = new ExecutionTestAgent((_, _) => throw new AssertFailedException("Unexpected run."));
        var result = Match(await new AgentExecution().ExecuteAsync(
            Select("Input", agent), sameId ? [other] : [], CancellationToken.None));
        Assert.AreEqual(new AgentExecutionNotAuthorized(), result);
        Assert.AreEqual(0, agent.Calls);
        Assert.AreEqual(0, other.Calls);
    }

    [TestMethod]
    [Description("A previously cancelled request produces AgentExecutionCancelled without executing an agent, regardless of authorization.")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Execute_PreCancelled_DoesNotRun(bool authorized)
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var agent = new ExecutionTestAgent((_, _) => throw new AssertFailedException("Cancelled run."));
        var result = Match(await new AgentExecution().ExecuteAsync(
            Select("Input", agent), authorized ? [agent] : [], cts.Token));
        Assert.AreEqual(new AgentExecutionCancelled(), result);
        Assert.AreEqual(0, agent.Calls);
    }

    [TestMethod]
    [Description("Missing, incomplete, empty, blank, incorrectly structured, tool-containing or reasoning-only agent responses produce InvalidAgentExecutionResponse after one invocation.")]
    [DataRow("null")]
    [DataRow("no-finish")]
    [DataRow("length")]
    [DataRow("empty")]
    [DataRow("blank")]
    [DataRow("no-messages")]
    [DataRow("wrong-role")]
    [DataRow("multiple")]
    [DataRow("tool")]
    [DataRow("reasoning-only")]
    public async Task Execute_InvalidResponse_IsNotSuccess(string scenario)
    {
        var response = scenario switch
        {
            "null" => null!,
            "no-finish" => new AgentResponse(new ChatMessage(ChatRole.Assistant, "Answer")),
            "length" => new AgentResponse(new ChatMessage(ChatRole.Assistant, "Partial")) { FinishReason = ChatFinishReason.Length },
            "empty" => Answer(""),
            "blank" => Answer("  "),
            "no-messages" => new AgentResponse { FinishReason = ChatFinishReason.Stop },
            "wrong-role" => new AgentResponse(new ChatMessage(ChatRole.User, "Answer")) { FinishReason = ChatFinishReason.Stop },
            "multiple" => new AgentResponse(new List<ChatMessage> { new(ChatRole.Assistant, "One"), new(ChatRole.Assistant, "Two") }) { FinishReason = ChatFinishReason.Stop },
            "tool" => new AgentResponse(new ChatMessage(ChatRole.Assistant, [new TextContent("Answer"), new FunctionCallContent("call", "tool")])) { FinishReason = ChatFinishReason.Stop },
            _ => new AgentResponse(new ChatMessage(ChatRole.Assistant, [new TextReasoningContent("Reason")])) { FinishReason = ChatFinishReason.Stop }
        };
        var agent = new ExecutionTestAgent((_, _) => Task.FromResult(response));
        var result = Match(await new AgentExecution().ExecuteAsync(Select("Input", agent), [agent], CancellationToken.None));
        Assert.AreEqual(new InvalidAgentExecutionResponse(), result);
        Assert.AreEqual(1, agent.Calls);
    }

    [TestMethod]
    [Description("Reasoning content is excluded from the returned answer; text fragments are concatenated in their original order after exactly one invocation.")]
    public async Task Execute_ReasoningIsNotReturnedAsAnswer()
    {
        var response = new AgentResponse(new ChatMessage(ChatRole.Assistant,
            [new TextReasoningContent("Private reasoning"), new TextContent("A"), new TextContent("B")]))
            { FinishReason = ChatFinishReason.Stop };
        var agent = new ExecutionTestAgent((_, _) => Task.FromResult(response));
        var result = Match(await new AgentExecution().ExecuteAsync(Select("Input", agent), [agent], CancellationToken.None));
        Assert.AreEqual(new AgentExecutionCompleted("AB"), result);
        Assert.AreEqual(1, agent.Calls);
    }

    [TestMethod]
    [Description("An execution failure or cancellation unrelated to the supplied token produces AgentExecutionFailed after one invocation, without retry.")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Execute_FailureOrUnrequestedCancellation_NoRetry(bool cancellation)
    {
        var agent = new ExecutionTestAgent((_, _) => throw (cancellation
            ? new OperationCanceledException()
            : new InvalidOperationException("Provider failure.")));
        var result = Match(await new AgentExecution().ExecuteAsync(Select("Input", agent), [agent], CancellationToken.None));
        Assert.AreEqual(new AgentExecutionFailed(), result);
        Assert.AreEqual(1, agent.Calls);
    }

    [TestMethod]
    [Description("Cancellation during execution produces AgentExecutionCancelled whether the agent signals cancellation or returns a late answer, without retry.")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Execute_CancellationDuringRun_WinsOverReturnedAnswer(bool throws)
    {
        using var cts = new CancellationTokenSource();
        var agent = new ExecutionTestAgent((_, token) =>
        {
            cts.Cancel();
            return throws ? Task.FromCanceled<AgentResponse>(token) : Task.FromResult(Answer("Late answer"));
        });
        var result = Match(await new AgentExecution().ExecuteAsync(Select("Input", agent), [agent], cts.Token));
        Assert.AreEqual(new AgentExecutionCancelled(), result);
        Assert.AreEqual(1, agent.Calls);
    }

    private static AgentResponse Answer(string text) => new(new ChatMessage(ChatRole.Assistant, text))
        { FinishReason = ChatFinishReason.Stop };

    private static AgentSelected Select(string text, AIAgent agent) => ValidatedInput.Create(new TextReceived(text)) switch
    {
        ValidatedInput input => new AgentSelected(input, agent),
        MissingInput or BlankInput => throw new AssertFailedException("Expected valid test input.")
    };

    private static object Match(AgentExecutionResult result) => result switch
    {
        AgentExecutionCompleted completed => completed,
        AgentExecutionNotAuthorized denied => denied,
        InvalidAgentExecutionResponse invalid => invalid,
        AgentExecutionFailed failed => failed,
        AgentExecutionCancelled cancelled => cancelled
    };

    private sealed class ExecutionTestAgent(
        Func<IEnumerable<ChatMessage>, CancellationToken, Task<AgentResponse>> run) : AIAgent
    {
        protected override string IdCore => "same-id";
        public int Calls { get; private set; }
        public List<ChatMessage> Messages { get; private set; } = [];
        public CancellationToken Token { get; private set; }
        public AgentRunOptions? Options { get; private set; }

        protected override ValueTask<AgentSession> CreateSessionCoreAsync(CancellationToken cancellationToken = default)
            => ValueTask.FromResult<AgentSession>(new TestSession());
        protected override ValueTask<JsonElement> SerializeSessionCoreAsync(AgentSession session, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default)
            => throw new AssertFailedException("Persistence is outside this scope.");
        protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(JsonElement serializedSession, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default)
            => throw new AssertFailedException("Persistence is outside this scope.");
        protected override Task<AgentResponse> RunCoreAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            Messages = messages.ToList();
            Token = cancellationToken;
            Options = options;
            return run(Messages, cancellationToken);
        }
        protected override IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
            => throw new AssertFailedException("Streaming is outside this scope.");

        private sealed class TestSession : AgentSession;
    }
}
