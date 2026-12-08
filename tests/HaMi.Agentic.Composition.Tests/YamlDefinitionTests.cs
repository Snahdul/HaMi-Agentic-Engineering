using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class YamlDefinitionTests
{
    private sealed class Folder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("hami-yaml-").FullName;
        public void Add(string instructions) =>
            File.WriteAllText(System.IO.Path.Combine(Path, "agent.yaml"),
                "kind: Prompt\nname: knowledge\ndescription: Explains concepts\ninstructions: " + instructions + "\n");
        public void Dispose() => Directory.Delete(Path, true);
    }

    private sealed class Client : IChatClient
    {
        public int Calls { get; private set; }
        public string? Instructions { get; private set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            Instructions = options?.Instructions;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "TEST")) { FinishReason = ChatFinishReason.Stop });
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
        public void Dispose() { }
    }

    private sealed class Recognition : IIntentRecognition
    {
        public Task<IntentRecognitionResult> RecognizeAsync(ValidatedInput input, CancellationToken cancellationToken = default) =>
            Task.FromResult(IntentRecognized.Create(input, input.Text));
    }

    private sealed class Matcher : ICapabilityMatcher
    {
        public Task<CapabilityMatchResult> MatchAsync(string goal, IReadOnlyList<OfferedCapability> capabilities, CancellationToken cancellationToken = default) =>
            Task.FromResult<CapabilityMatchResult>(new CapabilitiesMatched(capabilities.Select(c => c.Id).ToArray()));
    }

    [TestMethod]
    [Description("AC04: missing YAML scalar values are not valid prompt instructions.")]
    [DataRow("null")]
    [DataRow("Null")]
    [DataRow("NULL")]
    [DataRow("~")]
    [DataRow("!!null null")]
    [DataRow("''")]
    [DataRow(" ")]
    public async Task MissingInstructions_FailWithoutPublishedOffer(string scalar)
    {
        using var folder = new Folder();
        folder.Add(scalar);
        using var client = new Client();
        using var host = Host.CreateApplicationBuilder([]).Build();
        var result = await MafAgentComposition.ComposeAsync<string>(folder.Path, [], host.Services, client, m => m.Text);
        Assert.IsInstanceOfType<AgentCompositionFailed>(result.Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC02: valid YAML scalar styles are decoded once and the exact interpreted instruction reaches the native agent.")]
    [DataRow("'null'", "null")]
    [DataRow("|-\n  A\n  B", "A\nB")]
    [DataRow(">-\n  A\n  B", "A B")]
    [DataRow("'A\n  B'", "A B")]
    [DataRow("&instructions Answer", "Answer")]
    [DataRow("!!str Answer", "Answer")]
    [DataRow("Literal {{example}} text", "Literal {{example}} text")]
    public async Task NativeInstruction_PreservesYamlScalarValue(string scalar, string expected)
    {
        using var folder = new Folder();
        folder.Add(scalar);
        using var client = new Client();
        using var host = Host.CreateApplicationBuilder([]).Build();
        var result = await MafAgentComposition.ComposeAsync<string>(folder.Path, [], host.Services, client, m => m.Text);
        Assert.IsInstanceOfType<AgentCompositionCompleted<string>>(result.Value);
        Assert.AreEqual(0, client.Calls);
        var executors = ((AgentCompositionCompleted<string>)result.Value).Executors;
        var processing = new AgentProcessing<string>(new Recognition(), new AgentRouting(new Matcher()), executors, (_, _) => true, []);
        Assert.IsInstanceOfType<ExecutionCompleted<string>>((await processing.ProcessAsync("knowledge")).Value);
        Assert.AreEqual(expected, client.Instructions);
        Assert.AreEqual(1, client.Calls);
    }
}
