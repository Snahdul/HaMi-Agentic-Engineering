using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Runtime.CompilerServices;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class CompositionBoundaryTests
{
    private static string Module => Path.Combine(AppContext.BaseDirectory, "fixtures", "HaMi.Agentic.ModuleFixture.dll");
    private sealed class Folder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("hami-boundary-").FullName;
        public void Add(string name, string text) => File.WriteAllText(System.IO.Path.Combine(Path, name), text);
        public void Dispose() => Directory.Delete(Path, true);
    }
    private sealed class Client : IChatClient
    {
        public int Calls { get; private set; }
        public ChatOptions? Options { get; private set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            Options = options;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "TEST")) { FinishReason = ChatFinishReason.Stop });
        }
        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            throw new NotSupportedException();
#pragma warning disable CS0162
            yield break;
#pragma warning restore CS0162
        }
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
    [Description("AC04: a real DLL in the definition directory is ignored unless admitted by trusted host configuration; incompatible T is rejected.")]
    public async Task UnadmittedValidModule_AndIncompatibleOutput()
    {
        using var folder = new Folder();
        var copy = Path.Combine(folder.Path, Path.GetFileName(Module));
        File.Copy(Module, copy);
        using var client = new Client();
        var builder = Host.CreateApplicationBuilder([]);
        builder.Services.AddSingleton("WEATHER_DUMMY");
        using var host = builder.Build();
        var result = (await MafAgentComposition.ComposeAsync<string>(folder.Path, [], host.Services, client, m => m.Text)).Value;
        Assert.IsInstanceOfType<AgentCompositionCompleted<string>>(result);
        Assert.IsEmpty(((AgentCompositionCompleted<string>)result).Executors);
        Assert.IsInstanceOfType<AgentCompositionFailed>((await MafAgentComposition.ComposeAsync<int>(
            folder.Path, [Module], host.Services, client, _ => 1)).Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC04: missing constructor dependency produces failure and no partial snapshot.")]
    public async Task MissingNativeDiDependency_FailsClosed()
    {
        using var folder = new Folder();
        using var client = new Client();
        using var host = Host.CreateApplicationBuilder([]).Build();
        Assert.IsInstanceOfType<AgentCompositionFailed>((await MafAgentComposition.ComposeAsync<string>(
            folder.Path, [Module], host.Services, client, m => m.Text)).Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC05: cancellation during native DI resolution wins before the composed offer is accepted.")]
    public async Task CancellationDuringModuleConstruction_Wins()
    {
        using var folder = new Folder();
        using var client = new Client();
        using var cancellation = new CancellationTokenSource();
        var builder = Host.CreateApplicationBuilder([]);
        builder.Services.AddSingleton<string>(_ => { cancellation.Cancel(); return "WEATHER_DUMMY"; });
        using var host = builder.Build();
        Assert.IsInstanceOfType<AgentCompositionCancelled>((await MafAgentComposition.ComposeAsync<string>(
            folder.Path, [Module], host.Services, client, m => m.Text, cancellation.Token)).Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC06: tool-free declaration explicitly sends ToolMode.None rather than relying on a native default.")]
    public async Task NativePrompt_ExplicitlyDisablesToolsAtClientBoundary()
    {
        using var folder = new Folder();
        folder.Add("native.yaml", "kind: Prompt\nname: native\ndescription: Test\ninstructions: Literal instruction");
        using var client = new Client();
        using var host = Host.CreateApplicationBuilder([]).Build();
        var result = (await MafAgentComposition.ComposeAsync<string>(folder.Path, [], host.Services, client, m => m.Text)).Value;
        Assert.IsInstanceOfType<AgentCompositionCompleted<string>>(result);
        var executors = ((AgentCompositionCompleted<string>)result).Executors;
        var processing = new AgentProcessing<string>(new Recognition(), new AgentRouting(new Matcher()), executors, (_, _) => true, []);
        Assert.IsInstanceOfType<ExecutionCompleted<string>>((await processing.ProcessAsync("native")).Value);
        Assert.IsNotNull(client.Options);
        Assert.AreEqual(ChatToolMode.None, client.Options.ToolMode);
        Assert.IsTrue(client.Options.Tools is null || client.Options.Tools.Count == 0);
        Assert.AreEqual(1, client.Calls);
    }
}
