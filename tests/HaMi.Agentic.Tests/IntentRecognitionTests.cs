using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class IntentRecognitionTests
{
    [TestMethod]
    [Description("IR-AC01–04: Native structured-output transport preserves the supplied canonical goal and original input; fixtures do not evaluate model semantics.")]
    [DataRow("Wie ist das Wetter in Trier?", "Aktuelle Wetterinformation für Trier erhalten")]
    [DataRow("Was ist Klima?", "Den Begriff Klima erklären lassen")]
    [DataRow("Was ist Wetter?", "Den Begriff Wetter erklären lassen")]
    [DataRow("Wie ist das Wetter?", "Aktuelle Wetterinformation erhalten")]
    [DataRow("Schreibe einen C#-Test", "Einen C#-Test erstellen lassen")]
    [DataRow("Erkläre Klima und Wetter und vergleiche beide", "Klima und Wetter erklären und vergleichen lassen")]
    public async Task Recognized_PreservesGoalAndInput(string text, string goal)
    {
        var input = Validate(text);
        using var client = new FixtureClient(JsonSerializer.Serialize(new { recognized = true, goal }));
        IIntentRecognition recognition = new MafIntentRecognition(client);
        var result = await recognition.RecognizeAsync(input, TestContext.CancellationToken);
        var value = result switch
        {
            IntentRecognized recognized => recognized,
            IntentUnclear => throw new AssertFailedException("Unexpected unclear"),
            IntentRecognitionFailed => throw new AssertFailedException("Unexpected failure"),
            IntentRecognitionCancelled => throw new AssertFailedException("Unexpected cancellation")
        };
        Assert.AreSame(input, value.Input);
        Assert.AreEqual(goal, value.Goal);
        Assert.AreEqual(text, input.Text);
        Assert.AreEqual(1, client.Calls);
        Assert.AreEqual(text, client.UserText);
        Assert.IsFalse(string.IsNullOrWhiteSpace(client.SystemText));
        Assert.IsTrue(client.Structured);
        Assert.IsFalse(client.HasTools);
    }

    [TestMethod]
    [Description("IR-AC05: Explicitly unclear structured result is not a technical failure.")]
    public async Task Unclear_IsDistinct()
    {
        using var client = new FixtureClient("""{"recognized":false,"goal":""}""");
        IntentRecognitionResult result = await new MafIntentRecognition(client).RecognizeAsync(Validate("Mach das"), TestContext.CancellationToken);
        Assert.IsTrue(result is IntentUnclear);
        Assert.AreEqual(1, client.Calls);
    }

    [TestMethod]
    [Description("IR-AC06: Malformed, incomplete or contradictory structured outputs cannot become recognized or unclear.")]
    [DataRow("not JSON")]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("""{"goal":"A"}""")]
    [DataRow("""{"recognized":true}""")]
    [DataRow("""{"recognized":true,"goal":null}""")]
    [DataRow("""{"recognized":true,"goal":"  "}""")]
    [DataRow("""{"recognized":false,"goal":"A"}""")]
    [DataRow("""{"recognized":true,"goal":"A","extra":1}""")]
    [DataRow("""{"recognized":true,"recognized":false,"goal":""}""")]
    [DataRow("""{"recognized":"true","goal":"A"}""")]
    public async Task InvalidOutput_Fails(string json)
    {
        using var client = new FixtureClient(json);
        IntentRecognitionResult result = await new MafIntentRecognition(client).RecognizeAsync(Validate("Auftrag"), TestContext.CancellationToken);
        Assert.IsTrue(result is IntentRecognitionFailed);
    }

    [TestMethod]
    [Description("IR-AC07: Non-success finish reason and provider exception are technical failures.")]
    public async Task TechnicalFailure_IsDistinct()
    {
        using var incomplete = new FixtureClient("""{"recognized":true,"goal":"A"}""") { FinishReason = ChatFinishReason.Length };
        using var faulty = new FixtureClient("") { Error = new InvalidOperationException("fixture") };
        foreach (var client in new[] { incomplete, faulty })
        {
            IntentRecognitionResult result = await new MafIntentRecognition(client).RecognizeAsync(Validate("Auftrag"), TestContext.CancellationToken);
            Assert.IsTrue(result is IntentRecognitionFailed);
        }
    }

    [TestMethod]
    [Description("IR-AC08: Pre-cancellation prevents invocation; cancellation during execution and a late response are never success.")]
    public async Task Cancellation_IsDistinct()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        using var client = new FixtureClient("""{"recognized":true,"goal":"A"}""");
        var recognition = new MafIntentRecognition(client);
        IntentRecognitionResult result = await recognition.RecognizeAsync(Validate("Auftrag"), source.Token);
        Assert.IsTrue(result is IntentRecognitionCancelled);
        Assert.AreEqual(0, client.Calls);
        using var during = new CancellationTokenSource();
        client.OnCall = () => during.Cancel();
        result = await recognition.RecognizeAsync(Validate("Auftrag"), during.Token);
        Assert.IsTrue(result is IntentRecognitionCancelled);
        Assert.AreEqual(1, client.Calls);
        using var aborted = new FixtureClient("") { Error = new OperationCanceledException() };
        result = await new MafIntentRecognition(aborted).RecognizeAsync(Validate("Auftrag"), TestContext.CancellationToken);
        Assert.IsTrue(result is IntentRecognitionCancelled);
    }

    [TestMethod]
    [Description("IR-AC09: Recognized value is sealed, read-only and cannot be constructed with a blank goal.")]
    public void Recognized_ConstructionIsControlled()
    {
        var input = Validate("Auftrag");
        Assert.IsTrue(typeof(IntentRecognized).IsSealed);
        Assert.AreEqual(0, typeof(IntentRecognized).GetConstructors().Length);
        Assert.IsTrue(typeof(IntentRecognized).GetProperties().All(p => !p.CanWrite));
        Assert.IsTrue(IntentRecognized.Create(input, " \t ") is IntentRecognitionFailed);
        Assert.IsTrue(IntentRecognized.Create(input, null) is IntentRecognitionFailed);
        Assert.IsTrue(IntentRecognized.Create(input, "Ziel") is IntentRecognized);
    }

    public TestContext TestContext { get; set; } = null!;

    private static ValidatedInput Validate(string text) => ValidatedInput.Create(new InputReceived(text)) switch
    {
        ValidatedInput input => input,
        BlankInput => throw new AssertFailedException("Invalid fixture")
    };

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
