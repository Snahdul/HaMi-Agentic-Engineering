using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Runtime.CompilerServices;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class AgentCompositionTests
{
    private const string Definition = """
        kind: Prompt
        name: knowledge
        description: Explains concepts
        instructions: Answer with NATIVE_INSTRUCTION.
        """;
    private sealed class Folder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("hami-compose-").FullName;
        public void Add(string name, string yaml) => File.WriteAllText(System.IO.Path.Combine(Path, name), yaml);
        public void Dispose() => Directory.Delete(Path, true);
    }
    private sealed class ProbeClient : IChatClient
    {
        public int Calls { get; private set; }
        public string? Instructions { get; private set; }
        public string? Input { get; private set; }
        public bool ReturnTool { get; set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            Instructions = options?.Instructions;
            Input = messages.Last(m => m.Role == ChatRole.User).Text;
            return Task.FromResult(ReturnTool
                ? new ChatResponse(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("call", "unknown")])) { FinishReason = ChatFinishReason.ToolCalls }
                : new ChatResponse(new ChatMessage(ChatRole.Assistant, "NATIVE_DUMMY")) { FinishReason = ChatFinishReason.Stop });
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
            Task.FromResult<CapabilityMatchResult>(new CapabilitiesMatched(capabilities.Where(c => c.Id == goal).Select(c => c.Id).ToArray()));
    }
    private static AgentCompositionCompleted<string> Completed(AgentCompositionResult<string> result) => result switch
    {
        AgentCompositionCompleted<string> completed => completed,
        AgentCompositionFailed => throw new AssertFailedException("Expected successful composition."),
        AgentCompositionCancelled => throw new AssertFailedException("Unexpected cancellation.")
    };
    private static AgentProcessing<string> Processing(IReadOnlyList<IAgentExecution<string>> offer, bool permit = true) =>
        new(new Recognition(), new AgentRouting(new Matcher()), offer,
            (route, executor) => permit && ReferenceEquals(route.Capability, executor.Capability), []);
    private static IHost HostFor(ProbeClient client)
    {
        var builder = Host.CreateApplicationBuilder([]);
        builder.Services.AddSingleton<IChatClient>(client);
        builder.Services.AddSingleton("WEATHER_DUMMY");
        return builder.Build();
    }
    private static Task<AgentCompositionResult<string>> Compose(string path, IHost host, CancellationToken token = default, IReadOnlyList<string>? modules = null) =>
        MafAgentComposition.ComposeAsync<string>(path, modules ?? [], host.Services,
            host.Services.GetRequiredService<IChatClient>(), m => m.Text, token);

    [TestMethod]
    [Description("AC01: an empty existing definition source composes a valid empty offer, not a failure.")]
    public async Task EmptySource_ComposesEmptyOffer()
    {
        using var folder = new Folder();
        using var client = new ProbeClient();
        using var host = HostFor(client);
        var offer = Completed(await Compose(folder.Path, host)).Executors;
        Assert.IsEmpty(offer);
        Assert.IsInstanceOfType<NoSuitableRoute>((await Processing(offer).ProcessAsync("knowledge")).Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC02/06: native external prompt composition is effect-free, then exact authorization and guarded execution deliver the actual instructions.")]
    public async Task ExternalPrompt_UsesNativeAgentAndAuthorization()
    {
        using var folder = new Folder();
        folder.Add("knowledge.yaml", Definition);
        using var client = new ProbeClient();
        using var host = HostFor(client);
        var offer = Completed(await Compose(folder.Path, host)).Executors;
        Assert.HasCount(1, offer);
        Assert.AreEqual("knowledge", offer[0].Capability.Id);
        Assert.AreEqual(ExecutionPolicy.ModelEnabled, offer[0].Capability.ExecutionPolicy);
        Assert.AreEqual(0, client.Calls);
        Assert.IsInstanceOfType<ExecutionDenied>((await Processing(offer, false).ProcessAsync("knowledge")).Value);
        Assert.AreEqual(0, client.Calls);
        var completed = (await Processing(offer).ProcessAsync("knowledge")).Value;
        Assert.IsInstanceOfType<ExecutionCompleted<string>>(completed);
        Assert.AreEqual("NATIVE_DUMMY", ((ExecutionCompleted<string>)completed).Output);
        Assert.AreEqual("knowledge", client.Input);
        Assert.Contains("NATIVE_INSTRUCTION", client.Instructions ?? "");
        Assert.AreEqual(1, client.Calls);
        client.ReturnTool = true;
        Assert.IsInstanceOfType<ExecutionFailed>((await Processing(offer).ProcessAsync("knowledge")).Value);
        Assert.AreEqual(2, client.Calls, "Unexpected tool requests cannot cause a retry.");
    }

    [TestMethod]
    [Description("AC04: all definitions are required; invalid data never publishes a partial offer.")]
    [DataRow("kind: Prompt\nname: duplicate\nname: knowledge\ndescription: Test\ninstructions: Test")]
    [DataRow("kind: Prompt\nname: other\ndescription: Test\ninstructions: Test\nunknown: true")]
    [DataRow("kind: Prompt\nname: other\ndescription: Test\ninstructions: Test\nmodel: anything")]
    [DataRow("kind: Prompt\nname: other\ndescription: Test\ninstructions: Test\ntools: []")]
    [DataRow("kind: Prompt\nname: ' '\ndescription: Test\ninstructions: Test")]
    [DataRow("kind: Prompt\nname: other\ndescription: Test")]
    [DataRow("kind: Unknown\nname: other\ndescription: Test\ninstructions: Test")]
    [DataRow("kind: Prompt\nname: other\ndescription: [invalid\ninstructions: Test")]
    [DataRow(Definition)]
    public async Task InvalidDefinition_FailsClosed(string invalid)
    {
        using var folder = new Folder();
        folder.Add("a.yaml", Definition);
        folder.Add("b.yaml", invalid);
        using var client = new ProbeClient();
        using var host = HostFor(client);
        Assert.IsInstanceOfType<AgentCompositionFailed>((await Compose(folder.Path, host)).Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC04/05: missing configured source fails; pre-cancellation takes precedence.")]
    public async Task MissingSource_AndCancellation()
    {
        using var folder = new Folder();
        using var client = new ProbeClient();
        using var host = HostFor(client);
        var missing = System.IO.Path.Combine(folder.Path, "missing");
        Assert.IsInstanceOfType<AgentCompositionFailed>((await Compose(missing, host)).Value);
        Assert.IsInstanceOfType<AgentCompositionCancelled>((await Compose(missing, host, new CancellationToken(true))).Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC03/04: unknown or incompatible DLLs are not silently admitted.")]
    public async Task UnadmittedFile_IsIgnored_ExplicitInvalidModuleFails()
    {
        using var folder = new Folder();
        File.WriteAllText(System.IO.Path.Combine(folder.Path, "untrusted.dll"), "not an assembly");
        using var client = new ProbeClient();
        using var host = HostFor(client);
        Assert.IsEmpty(Completed(await Compose(folder.Path, host)).Executors);
        Assert.IsInstanceOfType<AgentCompositionFailed>((await Compose(folder.Path, host, modules: [System.IO.Path.Combine(folder.Path, "untrusted.dll")])).Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC03: one unchanged native host build composes, executes and removes a separately compiled module with DI-bound constructor and private data.")]
    public async Task TrustedExternalModule_IsComposedWithNativeDi()
    {
        using var folder = new Folder();
        using var client = new ProbeClient();
        using var host = HostFor(client);
        var module = System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", "HaMi.Agentic.ModuleFixture.dll");
        Assert.IsTrue(File.Exists(module));
        folder.Add("knowledge.yaml", Definition);
        var initial = Completed(await Compose(folder.Path, host)).Executors;
        Assert.HasCount(1, initial);
        Assert.IsInstanceOfType<NoSuitableRoute>((await Processing(initial).ProcessAsync("weather")).Value);
        var both = Completed(await Compose(folder.Path, host, modules: [module])).Executors;
        Assert.HasCount(2, both);
        var weather = both.Single(a => a.Capability.Id == "weather");
        Assert.AreEqual("HaMi.Agentic.ModuleFixture", weather.GetType().Assembly.GetName().Name);
        Assert.IsFalse(typeof(AgentCompositionTests).Assembly.GetReferencedAssemblies().Any(a => a.Name == "HaMi.Agentic.ModuleFixture"));
        Assert.AreEqual(0, client.Calls);
        Assert.IsInstanceOfType<ExecutionDenied>((await Processing(both, false).ProcessAsync("weather")).Value);
        var start = DateTime.UtcNow.Ticks;
        var first = (await Processing(both).ProcessAsync("weather")).Value;
        Assert.IsInstanceOfType<ExecutionCompleted<string>>(first);
        var fields = ((ExecutionCompleted<string>)first).Output.Split(':');
        Assert.AreEqual("WEATHER_DUMMY", fields[0]);
        Assert.AreEqual("1", fields[1]);
        Assert.IsTrue(long.TryParse(fields[2], out var ticks) && ticks >= start && ticks <= DateTime.UtcNow.Ticks);
        var second = (await Processing(both).ProcessAsync("weather")).Value;
        Assert.IsInstanceOfType<ExecutionCompleted<string>>(second);
        Assert.StartsWith("WEATHER_DUMMY:2:", ((ExecutionCompleted<string>)second).Output);
        Assert.AreEqual(0, client.Calls);
        Assert.IsInstanceOfType<NoSuitableRoute>((await Processing(both).ProcessAsync("unsupported")).Value);
        var removed = Completed(await Compose(folder.Path, host)).Executors;
        Assert.HasCount(1, removed);
        Assert.IsInstanceOfType<NoSuitableRoute>((await Processing(removed).ProcessAsync("weather")).Value);
        Assert.IsInstanceOfType<AgentCompositionFailed>((await Compose(folder.Path, host, modules: [module, module])).Value);
        folder.Add("duplicate.yaml", Definition.Replace("name: knowledge", "name: weather"));
        Assert.IsInstanceOfType<AgentCompositionFailed>((await Compose(folder.Path, host, modules: [module])).Value);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    [Description("AC01/04: successful snapshots are copied and invalid or duplicate capabilities cannot be published.")]
    public async Task Snapshot_IsReadOnlyAndRejectsDuplicateExecutors()
    {
        using var folder = new Folder();
        folder.Add("knowledge.yaml", Definition);
        using var client = new ProbeClient();
        using var host = HostFor(client);
        var executor = Completed(await Compose(folder.Path, host)).Executors.Single();
        var list = new List<IAgentExecution<string>> { executor };
        var snapshot = Completed(AgentCompositionCompleted<string>.Create(list)).Executors;
        list.Clear();
        Assert.HasCount(1, snapshot);
        Assert.AreSame(executor, snapshot[0]);
        Assert.IsTrue(snapshot is IList<IAgentExecution<string>> { IsReadOnly: true });
        Assert.IsInstanceOfType<AgentCompositionFailed>(AgentCompositionCompleted<string>.Create([executor, executor]).Value);
        Assert.AreEqual(0, client.Calls);
    }
}
