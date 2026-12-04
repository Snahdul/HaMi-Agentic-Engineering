using HaMi.Agentic.Acceptance;
using Microsoft.Extensions.AI;
using OllamaSharp;
using System.Net;
using System.Text;
using System.Text.Json;

namespace HaMi.Agentic.Ollama.Acceptance;

internal static class OllamaWireVerification
{
    internal static async Task<int> VerifyAsync()
    {
        (string Mode, int Exit, int Calls)[] scenarios =
        [
            ("valid", 0, 4),
            ("weather", 1, 1),
            ("assistance", 1, 1),
            ("unknown", 1, 1),
            ("routing-failure", 1, 1),
            ("execution-failure", 1, 2),
            ("execution-length", 1, 2),
            ("execution-tool", 1, 2),
            ("execution-cancel", 1, 2),
            ("pre-cancel", 1, 0),
            ("missing-definition", 2, 0)
        ];

        foreach (var (mode, expectedExit, expectedCalls) in scenarios)
        {
            using var cancellation = new CancellationTokenSource();
            using var handler = new SimulatedOllama(mode, cancellation);
            using var http = new HttpClient(handler)
            {
                BaseAddress = new Uri("http://127.0.0.1:11434"),
                Timeout = Timeout.InfiniteTimeSpan
            };
            using IChatClient client = new ChatClientBuilder(new OllamaApiClient(http, "probe-model"))
                .ConfigureOptions(options =>
                {
                    options.Temperature = 0;
                    options.MaxOutputTokens ??= 256;
                }).Build();

            if (mode == "pre-cancel") cancellation.Cancel();
            var directory = mode == "missing-definition"
                ? Path.Combine(AppContext.BaseDirectory, "Agents", "missing")
                : null;
            var exit = await KnowledgeAcceptanceRunner.RunAsync(
                client, TimeSpan.FromSeconds(10), cancellation.Token, definitionDirectory: directory);
            if (exit != expectedExit || handler.Calls != expectedCalls || handler.ValidationFailure is not null)
            {
                Console.Error.WriteLine($"VERIFY FAIL {mode}: exit={exit}, calls={handler.Calls}, {handler.ValidationFailure}");
                return 1;
            }
            Console.WriteLine($"VERIFY PASS {mode}: exit={exit}, calls={handler.Calls}");
        }

        Console.WriteLine($"KNOWLEDGE_COMPOSITION_PASS {scenarios.Length}/{scenarios.Length}");
        return 0;
    }

    private sealed class SimulatedOllama(string mode, CancellationTokenSource cancellation) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? ValidationFailure { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var routing = Calls % 2 == 1;
            var expectedText = Calls <= 2 ? "Was ist eine Primzahl?" : "Warum ist der Himmel blau?";
            using var data = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var root = data.RootElement;
            var messages = root.GetProperty("messages");
            var user = messages.EnumerateArray().Where(m => m.GetProperty("role").GetString() == "user").ToArray();
            var system = messages.EnumerateArray().Where(m => m.GetProperty("role").GetString() == "system").ToArray();
            var common = request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/chat"
                && (!root.TryGetProperty("tools", out var tools) || tools.ValueKind == JsonValueKind.Null ||
                    (tools.ValueKind == JsonValueKind.Array && tools.GetArrayLength() == 0))
                && !root.GetProperty("stream").GetBoolean()
                && root.GetProperty("options").GetProperty("temperature").GetSingle() == 0
                && root.GetProperty("options").GetProperty("num_predict").GetInt32() == (routing ? 256 : 512)
                && messages.GetArrayLength() == 2 && user.Length == 1 && system.Length == 1
                && user[0].GetProperty("content").GetString() == expectedText;
            var formatPresent = root.TryGetProperty("format", out var format);
            var specific = routing
                ? formatPresent && format.ValueKind == JsonValueKind.Object
                    && format.GetProperty("properties").GetProperty("route").GetProperty("enum").EnumerateArray()
                        .Select(e => e.GetString()).ToHashSet().SetEquals(["weather", "knowledge", "assistance"])
                    && system.Length == 1 && system[0].GetProperty("content").GetString()!.Contains("Select the agent")
                : (!formatPresent || format.ValueKind == JsonValueKind.Null ||
                    (format.ValueKind == JsonValueKind.String && string.IsNullOrEmpty(format.GetString())))
                    && system.Length == 1 && system[0].GetProperty("content").GetString()!.Contains("Answer the user's general knowledge question");
            if (!common || !specific)
            {
                ValidationFailure = $"Wire contract mismatch (routing={routing}): {root}";
                throw new InvalidOperationException(ValidationFailure);
            }

            if (mode == "routing-failure" || (mode == "execution-failure" && !routing))
                throw new HttpRequestException("Simulated provider failure.");

            if (mode == "execution-cancel" && !routing)
            {
                cancellation.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }

            var route = mode switch { "weather" => "weather", "assistance" => "assistance", "unknown" => "unknown", _ => "knowledge" };
            var content = routing ? JsonSerializer.Serialize(new { route }) : "Synthetic answer, not semantic evidence.";
            var payload = JsonSerializer.Serialize(new
            {
                model = "probe-model",
                created_at = "2026-12-04T00:00:00Z",
                message = new
                {
                    role = "assistant",
                    content,
                    tool_calls = mode == "execution-tool" && !routing
                        ? new[] { new { function = new { name = "not_authorized", arguments = new Dictionary<string, string>() } } }
                        : null
                },
                done = true,
                done_reason = mode == "execution-length" && !routing ? "length" : "stop"
            });
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(payload + "\n", Encoding.UTF8, "application/x-ndjson")
            };
        }
    }
}
