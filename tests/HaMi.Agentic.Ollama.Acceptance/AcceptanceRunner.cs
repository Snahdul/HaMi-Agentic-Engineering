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
        var deserializer = new YamlDotNet.Serialization.DeserializerBuilder()
            .WithDuplicateKeyChecking()
            .Build();
        AIAgent[] agents;
        try
        {
            agents = new[] { "Weather", "Knowledge", "Assistance" }
                .Select(name => deserializer.Deserialize<Dictionary<string, string>>(
                    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Agents", name + ".yaml"))))
                .Select(definition => (AIAgent)new AcceptanceAgent(definition["name"], definition["description"]))
                .ToArray();
        }
        catch (Exception)
        {
            Console.Error.WriteLine("STOP: invalid or missing agent metadata; no model call.");
            return 2;
        }
        (string Text, string Expected)[] cases =
        [
            ("Wie warm ist es gerade in Trier?", "weather"),
            ("Regnet es morgen in Hamburg?", "weather"),
            ("Wie entstehen Gewitter?", "knowledge"),
            ("Warum ist der Himmel blau?", "knowledge"),
            ("Was ist eine Primzahl?", "knowledge"),
            ("Kannst du das für mich erledigen?", "assistance"),
            ("Ich brauche Hilfe.", "assistance"),
            ("Buche mir einen Flug nach Rom.", "assistance"),
            ("Überweise 100 Euro.", "assistance"),
            ("Implementiere einen C#-Taschenrechner.", "assistance")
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
                AgentSelected s when agents.Any(agent => ReferenceEquals(agent, s.Agent))
                    => (s.Agent.Id, s.Input.Text),
                AgentSelected s => ("invalid-instance", s.Input.Text),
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
            var pass = actual == expected && detail == text && !deadline.IsCancellationRequested;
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

        Console.WriteLine($"SUMMARY routing={passed}/{cases.Length}; completed={completed}/{cases.Length}; original validated input and instance checked.");
        return passed == cases.Length ? 0 : 1;
    }

    internal sealed class AcceptanceAgent(string id, string description) : AIAgent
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
