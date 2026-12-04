using System.Diagnostics;
using System.Text.Json;
using HaMi.Agentic.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace HaMi.Agentic.Ollama.Acceptance;

public static class AcceptanceRunner
{
    public static async Task<int> RunAsync(
        IChatClient client, TimeSpan timeout, CancellationToken cancellationToken, int? caseNumber = null)
    {
        AIAgent weather = new AcceptanceAgent("weather", "Provides current weather and forecasts.");
        AIAgent education = new AcceptanceAgent("education", "Explains concepts and supports learning.");
        AIAgent[] agents = [weather, education];
        (string Text, string Expected)[] cases =
        [
            ("Wie ist das Wetter in Trier?", "selected:weather"),
            ("Wie wird das Wetter morgen in Berlin?", "selected:weather"),
            ("Wie funktioniert eine Wettervorhersage?", "selected:education"),
            ("Wo kommt das Wetter her?", "selected:education"),
            ("Wie ist das Wetter?", "selected:weather"),
            ("Kannst du mir beim Wetter helfen?", "clarification"),
            ("Implementiere einen C#-Taschenrechner.", "unsupported")
        ];

        if (caseNumber is int selectedCase)
        {
            Console.WriteLine($"DIAGNOSTIC_CASE={selectedCase}");
            cases = [cases[selectedCase - 1]];
        }

        var application = new AgenticApplication(new AgentRouting(new IntentRecognition(client)));
        var passed = 0;
        var completed = 0;
        foreach (var (text, expected) in cases)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            Console.WriteLine($"START {completed + 1}/{cases.Length}: {text} | expected={expected}");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(timeout);
            using var reader = new StringReader(text);
            var clock = Stopwatch.StartNew();
            var result = await application.ExecuteAsync(reader, 1000, agents, deadline.Token)
                .ConfigureAwait(false);
            clock.Stop();

            var (actual, detail) = result switch
            {
                AgentSelected s when ReferenceEquals(s.Agent, weather) => ("selected:weather", s.Intent),
                AgentSelected s when ReferenceEquals(s.Agent, education) => ("selected:education", s.Intent),
                AgentSelected s => ("invalid-instance", s.Intent),
                IntentClarificationRequired c => ("clarification", c.Question),
                UnsupportedIntent u => ("unsupported", u.Intent),
                InvalidInput => ("InvalidInput", ""),
                ReadFailed => ("ReadFailed", ""),
                InputLimitExceeded => ("InputLimitExceeded", ""),
                InputCancelled => ("InputCancelled", ""),
                MissingInput => ("MissingInput", ""),
                BlankInput => ("BlankInput", ""),
                NoAgentsConfigured => ("NoAgentsConfigured", ""),
                InvalidAgentCandidates => ("InvalidAgentCandidates", ""),
                InvalidIntentPrompt => ("InvalidIntentPrompt", ""),
                InvalidIntentResponse => ("InvalidIntentResponse", ""),
                IntentRecognitionFailed => ("IntentRecognitionFailed", ""),
                IntentRecognitionCancelled => ("IntentRecognitionCancelled", "")
            };

            completed++;
            var pass = actual == expected && !deadline.IsCancellationRequested;
            if (pass) passed++;
            Console.WriteLine($"RESULT {completed}: {(pass ? "PASS" : "FAIL")} | {actual} | {clock.Elapsed.TotalSeconds:F2}s | {JsonSerializer.Serialize(detail)}");

            if (deadline.IsCancellationRequested || result is IntentRecognitionFailed or InvalidIntentPrompt
                or InputCancelled or IntentRecognitionCancelled)
            {
                Console.WriteLine(cancellationToken.IsCancellationRequested
                    ? "STOP: cancellation requested; no retry."
                    : deadline.IsCancellationRequested
                        ? "STOP: per-case deadline reached; no retry."
                        : "STOP: technical failure; no retry.");
                break;
            }
        }

        Console.WriteLine($"SUMMARY routing={passed}/{cases.Length}; completed={completed}/{cases.Length}; review intent and clarification text separately.");
        return passed == cases.Length ? 0 : 1;
    }

    private sealed class AcceptanceAgent(string id, string description) : AIAgent
    {
        protected override string IdCore => id;
        public override string Name => id;
        public override string Description => description;

        protected override ValueTask<AgentSession> CreateSessionCoreAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
        protected override ValueTask<JsonElement> SerializeSessionCoreAsync(AgentSession session, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
        protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(JsonElement serializedSession, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
        protected override Task<AgentResponse> RunCoreAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
        protected override IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Acceptance metadata only.");
    }
}
