using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Unit")]
[TestCategory("Contract")]
public sealed class IntentRecognitionTests
{
    private static readonly AgentCandidate Weather = new("weather", "Provides current weather and forecasts for a specified location.");
    private static readonly AgentCandidate Education = new("education", "Explains concepts and supports learning.");
    private static readonly AgentCandidate[] Candidates = [Weather, Education];

    [TestMethod]
    [Description("A valid model proposal selects the existing offered candidate and preserves the recognized intent.")]
    [DataRow("Wie ist das Wetter in Trier?", "weather", "Retrieve current weather in Trier")]
    [DataRow("Wie wird das Wetter morgen in Berlin?", "weather", "Retrieve tomorrow's forecast for Berlin")]
    [DataRow("Wie funktioniert eine Wettervorhersage?", "education", "Understand weather forecasting")]
    [DataRow("Wo kommt das Wetter her?", "education", "Understand how weather forms")]
    [DataRow("Wie ist das Wetter?", "weather", "Retrieve current weather; location not provided")]
    [DataRow("Analyze this contract", "legal", "Analyze a contract")]
    public async Task Recognize_ValidProposal_ReturnsOfferedCandidate(string input, string id, string intent)
    {
        AgentCandidate[] offered = id == "legal" ? [new("legal", "Analyzes contracts")] : Candidates;
        var client = Responding(System.Text.Json.JsonSerializer.Serialize(new
        {
            status = "selected", intent, candidateId = id, question = ""
        }));

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate(input), offered, CancellationToken.None));

        Assert.IsInstanceOfType<IntentRecognized>(result);
        var recognized = (IntentRecognized)result;
        Assert.AreSame(offered.Single(candidate => candidate.Id == id), recognized.Candidate);
        Assert.AreEqual(intent, recognized.Intent);
        Assert.AreEqual(1, client.Calls);
    }

    [TestMethod]
    [Description("The recognizer submits unchanged user text separately from candidate descriptions and requests structured output without tools.")]
    public async Task Recognize_ValidRequest_UsesStructuredSingleChatCall()
    {
        var client = Responding("""{"status":"selected","intent":"Weather information","candidateId":"weather","question":""}""");
        using var cts = new CancellationTokenSource();
        var input = Validate("Wie ist das Wetter in Trier?");

        await new IntentRecognition(client).RecognizeAsync(input, Candidates, cts.Token);

        Assert.AreEqual(1, client.Calls);
        Assert.HasCount(2, client.Messages);
        Assert.AreEqual(ChatRole.System, client.Messages[0].Role);
        StringAssert.Contains(client.Messages[0].Text, Weather.Description);
        StringAssert.Contains(client.Messages[0].Text, Education.Description);
        Assert.AreEqual(ChatRole.User, client.Messages[1].Role);
        Assert.AreEqual(input.Text, client.Messages[1].Text);
        Assert.IsNotNull(client.Options);
        Assert.IsInstanceOfType<ChatResponseFormatJson>(client.Options.ResponseFormat);
        Assert.AreEqual(ChatToolMode.None, client.Options.ToolMode);
        Assert.IsTrue(client.Options.Tools is null or { Count: 0 });
        Assert.AreEqual(cts.Token, client.Token);
        Assert.IsFalse(client.Disposed);
    }

    [TestMethod]
    [Description("A clarification proposal is distinct from a proposal for a supported or unsupported intent.")]
    public async Task Recognize_AmbiguousIntent_ReturnsClarification()
    {
        var client = Responding("""{"status":"clarification","intent":"","candidateId":"","question":"Do you need current data or an explanation?"}""");

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("Kannst du mir beim Wetter helfen?"), Candidates, CancellationToken.None));

        Assert.AreEqual(new IntentClarificationRequired("Do you need current data or an explanation?"), result);
    }

    [TestMethod]
    [Description("A valid unsupported-intent proposal does not select an agent.")]
    public async Task Recognize_UnsupportedIntent_ReturnsUnsupportedIntent()
    {
        var client = Responding("""{"status":"unsupported","intent":"Implement software","candidateId":"","question":""}""");

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("Implementiere einen C#-Taschenrechner."), Candidates, CancellationToken.None));

        Assert.AreEqual(new UnsupportedIntent("Implement software"), result);
    }

    [TestMethod]
    [Description("Malformed, incomplete, conflicting, duplicated or unauthorized model proposals cannot select a candidate.")]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("""{"status":"selected","intent":"\uD800","candidateId":"weather","question":""}""")]
    [DataRow("""{"status":"selected","intent":"weather","candidateId":"weather","\uD800":""}""")]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("""{"status":"selected","intent":"weather","candidateId":"unknown","question":""}""")]
    [DataRow("""{"status":"selected","intent":"weather","candidateId":"Weather","question":""}""")]
    [DataRow("""{"status":"selected","intent":"","candidateId":"weather","question":""}""")]
    [DataRow("""{"status":"selected","intent":"weather","candidateId":"weather","question":"why?"}""")]
    [DataRow("""{"status":"selected","intent":"weather","candidateId":"weather"}""")]
    [DataRow("""{"status":"selected","intent":"weather","candidateId":null,"question":""}""")]
    [DataRow("""{"status":"selected","intent":"weather","candidateId":"weather","question":"","extra":"x"}""")]
    [DataRow("""{"status":"selected","status":"selected","intent":"weather","candidateId":"weather","question":""}""")]
    [DataRow("""{"status":"clarification","intent":"","candidateId":"weather","question":"Which?"}""")]
    [DataRow("""{"status":"clarification","intent":"","candidateId":"","question":" "}""")]
    [DataRow("""{"status":"unsupported","intent":"weather","candidateId":"weather","question":""}""")]
    [DataRow("""{"status":"other","intent":"weather","candidateId":"","question":""}""")]
    public async Task Recognize_InvalidProposal_ReturnsInvalidIntentResponse(string json)
    {
        var client = Responding(json);

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("weather"), Candidates, CancellationToken.None));

        Assert.AreEqual(new InvalidIntentResponse(), result);
        Assert.AreEqual(1, client.Calls);
    }

    [TestMethod]
    [Description("An incomplete response or tool-call response is rejected even when its text is a valid proposal.")]
    [DataRow("length")]
    [DataRow("tool_calls")]
    [DataRow("content_filter")]
    public async Task Recognize_NonStopResponse_ReturnsInvalidIntentResponse(string reason)
    {
        var client = new StubClient(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            """{"status":"selected","intent":"weather","candidateId":"weather","question":""}"""))
        { FinishReason = new ChatFinishReason(reason) }));

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("weather"), Candidates, CancellationToken.None));

        Assert.AreEqual(new InvalidIntentResponse(), result);
    }

    [TestMethod]
    [Description("A response containing tool content is rejected without executing any tool.")]
    public async Task Recognize_ToolContent_ReturnsInvalidIntentResponse()
    {
        var client = new StubClient(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new TextContent("""{"status":"selected","intent":"weather","candidateId":"weather","question":""}"""),
             new FunctionCallContent("call-1", "weather")])) { FinishReason = ChatFinishReason.Stop }));

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("weather"), Candidates, CancellationToken.None));

        Assert.AreEqual(new InvalidIntentResponse(), result);
    }

    [TestMethod]
    [Description("No offered candidates produces an explicit outcome without contacting the model.")]
    public async Task Recognize_EmptyCandidates_ReturnsNoAgentCandidates()
    {
        var client = Responding("");

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("weather"), [], CancellationToken.None));

        Assert.AreEqual(new NoAgentCandidates(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("Invalid candidate configuration is rejected before contacting the model.")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public async Task Recognize_InvalidCandidates_ReturnsInvalidAgentCandidates(int scenario)
    {
        AgentCandidate[] offered = scenario switch
        {
            0 => [Weather, Weather],
            1 => [new("", "description")],
            2 => [new("id", " ")],
            3 => [new(null!, "description")],
            _ => [null!]
        };
        var client = Responding("");

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("weather"), offered, CancellationToken.None));

        Assert.AreEqual(new InvalidAgentCandidates(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("A client failure is represented by a closed failure result without retrying.")]
    public async Task Recognize_ClientFailure_ReturnsIntentRecognitionFailed()
    {
        var client = new StubClient(_ => throw new InvalidOperationException("test provider failure"));

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("weather"), Candidates, CancellationToken.None));

        Assert.AreEqual(new IntentRecognitionFailed(), result);
        Assert.AreEqual(1, client.Calls);
    }

    [TestMethod]
    [Description("Cancellation before a request prevents any model call.")]
    public async Task Recognize_PreCancelled_ReturnsIntentRecognitionCancelled()
    {
        var client = Responding("");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("weather"), Candidates, cts.Token));

        Assert.AreEqual(new IntentRecognitionCancelled(), result);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("Cancellation observed during a model call is represented without retries or a successful selection.")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Recognize_CancelledDuringCall_ReturnsIntentRecognitionCancelled(bool throws)
    {
        using var cts = new CancellationTokenSource();
        var client = new StubClient(token =>
        {
            cts.Cancel();
            return throws
                ? Task.FromCanceled<ChatResponse>(token)
                : Task.FromResult(Response("""{"status":"selected","intent":"weather","candidateId":"weather","question":""}"""));
        });

        var result = Match(await new IntentRecognition(client).RecognizeAsync(Validate("weather"), Candidates, cts.Token));

        Assert.AreEqual(new IntentRecognitionCancelled(), result);
        Assert.AreEqual(1, client.Calls);
    }

    private static StubClient Responding(string json) => new(_ => Task.FromResult(Response(json)));
    private static ChatResponse Response(string json) => new(new ChatMessage(ChatRole.Assistant, json))
    { FinishReason = ChatFinishReason.Stop };
    private static ValidatedInput Validate(string input) => ValidatedInput.Create(new TextReceived(input)) switch
    {
        ValidatedInput valid => valid,
        MissingInput or BlankInput => throw new AssertFailedException("Expected valid test input.")
    };
    private static object Match(IntentRecognitionResult result) => result switch
    {
        IntentRecognized recognized => recognized,
        IntentClarificationRequired clarification => clarification,
        UnsupportedIntent unsupported => unsupported,
        NoAgentCandidates none => none,
        InvalidAgentCandidates invalid => invalid,
        InvalidIntentResponse invalid => invalid,
        IntentRecognitionFailed failed => failed,
        IntentRecognitionCancelled cancelled => cancelled
    };

    private sealed class StubClient(Func<CancellationToken, Task<ChatResponse>> respond) : IChatClient
    {
        public int Calls { get; private set; }
        public List<ChatMessage> Messages { get; private set; } = [];
        public ChatOptions? Options { get; private set; }
        public CancellationToken Token { get; private set; }
        public bool Disposed { get; private set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            Messages = messages.ToList();
            Options = options;
            Token = cancellationToken;
            return respond(cancellationToken);
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new AssertFailedException("Streaming is outside this contract.");
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() => Disposed = true;
    }
}
