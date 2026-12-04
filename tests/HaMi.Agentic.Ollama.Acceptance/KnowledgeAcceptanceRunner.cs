using System.Diagnostics;
using HaMi.Agentic.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace HaMi.Agentic.Ollama.Acceptance;

internal static class KnowledgeAcceptanceRunner
{
    internal static async Task<int> RunAsync(
        IChatClient client, TimeSpan timeout, CancellationToken cancellationToken,
        int? caseNumber = null, string? definitionDirectory = null)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine("STOP: cancellation requested; no call.");
            return 1;
        }

        AIAgent[] agents;
        ChatClientAgent knowledge;
        try
        {
            var directory = definitionDirectory ?? Path.Combine(AppContext.BaseDirectory, "Agents");
            var deserializer = new YamlDotNet.Serialization.DeserializerBuilder()
                .WithDuplicateKeyChecking()
                .Build();
            Dictionary<string, string> Load(string name)
            {
                var definition = deserializer.Deserialize<Dictionary<string, string>>(
                    File.ReadAllText(Path.Combine(directory, name + ".yaml")));
                if (definition["name"] != name.ToLowerInvariant() ||
                    string.IsNullOrWhiteSpace(definition["description"]))
                {
                    throw new InvalidDataException("Invalid agent definition.");
                }
                return definition;
            }

            var weather = Load("Weather");
            var definition = Load("Knowledge");
            var assistance = Load("Assistance");
            var instructions = definition["instructions"];
            if (string.IsNullOrWhiteSpace(instructions))
            {
                throw new InvalidDataException("Missing knowledge instructions.");
            }

            knowledge = new ChatClientAgent(client, new ChatClientAgentOptions
            {
                Id = definition["name"],
                Name = definition["name"],
                Description = definition["description"],
                UseProvidedChatClientAsIs = true,
                ChatOptions = new ChatOptions
                {
                    Instructions = instructions,
                    MaxOutputTokens = 512,
                    ToolMode = ChatToolMode.None,
                    ResponseFormat = ChatResponseFormat.Text
                }
            });
            agents =
            [
                new AcceptanceRunner.AcceptanceAgent(weather["name"], weather["description"]),
                knowledge,
                new AcceptanceRunner.AcceptanceAgent(assistance["name"], assistance["description"])
            ];
        }
        catch (Exception)
        {
            Console.Error.WriteLine("STOP: invalid or missing agent definition; no model call.");
            return 2;
        }

        string[] cases = ["Was ist eine Primzahl?", "Warum ist der Himmel blau?"];
        if (caseNumber is int selectedCase)
        {
            cases = [cases[selectedCase - 1]];
        }

        var application = new AgenticApplication(new AgentRouting(new IntentRecognition(client)));
        var execution = new AgentExecution();
        foreach (var text in cases)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                Console.WriteLine("STOP: cancellation requested; no retry.");
                return 1;
            }

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(timeout);
            using var reader = new StringReader(text);
            var clock = Stopwatch.StartNew();
            Console.WriteLine($"START KNOWLEDGE: {text}");
            var routed = await application.ExecuteAsync(reader, 1000, agents, deadline.Token)
                .ConfigureAwait(false);
            if (routed is not AgentSelected selected)
            {
                Console.WriteLine("STOP: routing did not select an agent; no execution.");
                return 1;
            }

            var result = await execution.ExecuteAsync(selected, [knowledge], deadline.Token)
                .ConfigureAwait(false);
            clock.Stop();
            if (result is AgentExecutionCompleted completed && !deadline.IsCancellationRequested)
            {
                Console.WriteLine($"KNOWLEDGE_ANSWER ({clock.Elapsed.TotalSeconds:F2}s): {completed.Text}");
                continue;
            }

            var failure = result switch
            {
                AgentExecutionCompleted => "cancelled",
                AgentExecutionNotAuthorized => "not authorized",
                InvalidAgentExecutionResponse => "invalid response",
                AgentExecutionFailed => "execution failed",
                AgentExecutionCancelled => "cancelled"
            };
            Console.WriteLine($"STOP: {failure}; no retry.");
            return 1;
        }

        Console.WriteLine($"SUMMARY knowledge={cases.Length}/{cases.Length} technically completed; semantic review required.");
        return 0;
    }
}
