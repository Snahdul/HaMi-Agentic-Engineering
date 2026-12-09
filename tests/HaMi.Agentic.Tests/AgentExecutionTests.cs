using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class AgentExecutionTests
{
    private static readonly OfferedCapability Weather = new("weather", "Wetterdaten", ExecutionPolicy.CapabilityBound);
    private static readonly OfferedCapability Knowledge = new("knowledge", "Erklärung", ExecutionPolicy.ModelEnabled);
    public TestContext TestContext { get; set; } = null!;

    private sealed class Match : ICapabilityMatcher
    {
        public Task<CapabilityMatchResult> MatchAsync(string goal, IReadOnlyList<OfferedCapability> capabilities,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<CapabilityMatchResult>(new CapabilitiesMatched([capabilities.Single().Id]));
    }

    private static async Task<RouteSelected> Route(OfferedCapability capability, string text = "Wie ist das Wetter in Trier?")
    {
        var input = ValidatedInput.Create(new InputReceived(" " + text + " ")) switch
        {
            ValidatedInput value => value,
            BlankInput => throw new AssertFailedException("Invalid fixture")
        };
        var intent = IntentRecognized.Create(input, "Different goal") switch
        {
            IntentRecognized value => value,
            IntentUnclear => throw new AssertFailedException("Unclear"),
            IntentRecognitionFailed => throw new AssertFailedException("Recognition failed"),
            IntentRecognitionCancelled => throw new AssertFailedException("Recognition cancelled")
        };
        return (await new AgentRouting(new Match()).RouteAsync(intent, [capability], [])) switch
        {
            RouteSelected value => value,
            RouteSelectionRequired => throw new AssertFailedException("Selection required"),
            NoSuitableRoute => throw new AssertFailedException("No route"),
            RoutingFailed => throw new AssertFailedException("Routing failed"),
            RoutingCancelled => throw new AssertFailedException("Routing cancelled")
        };
    }

    private static ExecutionGranted<T> Grant<T>(RouteSelected route, IAgentExecution<T> executor) where T : notnull =>
        ExecutionGranted<T>.Authorize(route, executor, (r, e) => ReferenceEquals(r, route) && ReferenceEquals(e, executor)) switch
        {
            ExecutionGranted<T> value => value,
            ExecutionDenied => throw new AssertFailedException("Grant denied"),
            ExecutionAuthorizationFailed => throw new AssertFailedException("Authorization failed")
        };

    private static T Completed<T>(ExecutionResult<T> result) where T : notnull => result switch
    {
        ExecutionCompleted<T> value => value.Output,
        ExecutionFailed => throw new AssertFailedException("Execution failed"),
        ExecutionCancelled => throw new AssertFailedException("Execution cancelled")
    };

    private static string? Text(ChatMessage message) => string.IsNullOrWhiteSpace(message.Text) ? null : message.Text;
    private static ChatResponse Answer(string text, ChatFinishReason? reason = null) =>
        new(new ChatMessage(ChatRole.Assistant, text)) { FinishReason = reason ?? ChatFinishReason.Stop };
    private static ChatResponse Calls(params FunctionCallContent[] calls) =>
        new(new ChatMessage(ChatRole.Assistant, calls)) { FinishReason = ChatFinishReason.ToolCalls };
    private static FunctionCallContent Request(string name = "weather", string city = "Trier", string id = "call1") =>
        new(id, name, new Dictionary<string, object?> { ["city"] = city });

    [TestMethod]
    [Description("AC01: explicit permission binds exact route and executor; original validated text reaches one native tool-free run.")]
    public async Task Granted_OriginalInput()
    {
        using var client = new Client((_, _) => Answer("Answer"));
        var executor = new MafAgentExecution<string>(Knowledge, client, Text);
        var route = await Route(Knowledge, "Was ist Wetter?");
        var grant = Grant(route, executor);
        Assert.AreSame(route, grant.Route);
        Assert.AreSame(executor, grant.Executor);
        Assert.AreSame(Knowledge, executor.Capability);
        Assert.AreEqual("Answer", Completed(await executor.ExecuteAsync(grant, TestContext.CancellationToken)));
        Assert.AreEqual(1, client.Count);
        Assert.AreEqual("Was ist Wetter?", client.UserText);
    }

    [TestMethod]
    [Description("AC02/04: absent, refused or failed permission cannot call execution or native client.")]
    public async Task Authorization_NoExecution()
    {
        var route = await Route(Weather);
        var executor = new CountingExecutor(Weather);
        foreach (var permission in new Func<RouteSelected, IAgentExecution<string>, bool>?[] { null, (_, _) => false })
        {
            var decision = ExecutionGranted<string>.Authorize(route, executor, permission);
            Assert.IsTrue(decision is ExecutionDenied);
            await Dispatch(decision);
        }
        var failed = ExecutionGranted<string>.Authorize(route, executor, (_, _) => throw new InvalidOperationException("fixture"));
        Assert.IsTrue(failed is ExecutionAuthorizationFailed);
        await Dispatch(failed);
        Assert.AreEqual(0, executor.Count);

        static async Task Dispatch(ExecutionAuthorization<string> decision)
        {
            switch (decision)
            {
                case ExecutionGranted<string> grant: await grant.Executor.ExecuteAsync(grant); break;
                case ExecutionDenied: break;
                case ExecutionAuthorizationFailed: break;
            }
        }
    }

    [TestMethod]
    [Description("AC03: equal capability clone, other route and executor do not transfer permission; misuse of valid grant fails before native effect.")]
    public async Task BoundIdentity()
    {
        using var first = new Client((_, _) => Answer("first"));
        using var second = new Client((_, _) => Answer("second"));
        var executor = new MafAgentExecution<string>(Weather, first, Text);
        var other = new MafAgentExecution<string>(Weather, second, Text);
        var clone = new MafAgentExecution<string>(Weather with { }, second, Text);
        var route = await Route(Weather);
        var differentRoute = await Route(Weather);
        bool Permission(RouteSelected r, IAgentExecution<string> e) => ReferenceEquals(r, route) && ReferenceEquals(e, executor);
        Assert.IsTrue(ExecutionGranted<string>.Authorize(differentRoute, executor, Permission) is ExecutionDenied);
        Assert.IsTrue(ExecutionGranted<string>.Authorize(route, other, Permission) is ExecutionDenied);
        Assert.IsTrue(ExecutionGranted<string>.Authorize(route, clone, (_, _) => true) is ExecutionDenied);
        var grant = Grant(route, executor);
        Assert.IsTrue(await other.ExecuteAsync(grant) is ExecutionFailed);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.IsTrue(await other.ExecuteAsync(grant, cancelled.Token) is ExecutionCancelled);
        Assert.AreEqual(0, first.Count);
        Assert.AreEqual(0, second.Count);
    }

    public sealed record FixtureDto(int Number);

    [TestMethod]
    [Description("AC05: independent generic output types; final assistant output only, not intermediate messages.")]
    public async Task PrimaryOutput()
    {
        using var client = new Client((_, _) => new ChatResponse([
            new ChatMessage(ChatRole.Assistant, "intermediate"),
            new ChatMessage(ChatRole.Assistant, "final")]) { FinishReason = ChatFinishReason.Stop });
        var textExecutor = new MafAgentExecution<string>(Knowledge, client, Text);
        var route = await Route(Knowledge);
        Assert.AreEqual("final", Completed(await textExecutor.ExecuteAsync(Grant(route, textExecutor))));
        using var structured = new Client((_, _) => Answer("""{"Number":42}"""));
        var dtoExecutor = new MafAgentExecution<FixtureDto>(Knowledge, structured, m => JsonSerializer.Deserialize<FixtureDto>(m.Text));
        Assert.AreEqual(new FixtureDto(42), Completed(await dtoExecutor.ExecuteAsync(Grant(route, dtoExecutor))));
        Assert.IsTrue(ExecutionCompleted<string>.Create(null) is ExecutionFailed);
        Assert.AreEqual(1, structured.Count);
    }

    [TestMethod]
    [Description("AC04: native MAF output projection cannot complete an uninitialized union.")]
    public async Task EmptyUnionProjectionFails()
    {
        var route = await Route(Knowledge);
        using var client = new Client((_, _) => Answer("final"));
        var executor = new MafAgentExecution<PrimaryOutputFixture>(Knowledge, client, _ => default);
        Assert.IsTrue(await executor.ExecuteAsync(Grant(route, executor)) is ExecutionFailed);
        Assert.AreEqual(1, client.Count);
    }

    [TestMethod]
    [Description("AC06/07: no usable final output, unknown/non-stop finish, projection or provider failure and unrequested OCE never complete or retry.")]
    public async Task TechnicalFailure()
    {
        var route = await Route(Knowledge);
        Func<IReadOnlyList<ChatMessage>, CancellationToken, ChatResponse>[] scripts =
        [
            (_, _) => Answer(""),
            (_, _) => Answer("partial", ChatFinishReason.Length),
            (_, _) => new ChatResponse(new ChatMessage(ChatRole.Assistant, "unknown")),
            (_, _) => new ChatResponse(new ChatMessage(ChatRole.Tool, "not assistant")) { FinishReason = ChatFinishReason.Stop },
            (_, _) => throw new InvalidOperationException("provider"),
            (_, _) => throw new OperationCanceledException()
        ];
        foreach (var script in scripts)
        {
            using var client = new Client(script);
            var executor = new MafAgentExecution<string>(Knowledge, client, Text);
            Assert.IsTrue(await executor.ExecuteAsync(Grant(route, executor)) is ExecutionFailed);
            Assert.AreEqual(1, client.Count);
        }
        using var invalid = new Client((_, _) => Answer("invalid JSON"));
        var dtoExecutor = new MafAgentExecution<FixtureDto>(Knowledge, invalid, m => JsonSerializer.Deserialize<FixtureDto>(m.Text));
        Assert.IsTrue(await dtoExecutor.ExecuteAsync(Grant(route, dtoExecutor)) is ExecutionFailed);
    }

    [TestMethod]
    [Description("AC08: pre-cancellation avoids native run; in-flight exception and late valid response after requested cancellation are Cancelled.")]
    public async Task Cancellation()
    {
        var route = await Route(Knowledge);
        using var before = new CancellationTokenSource();
        before.Cancel();
        using var unused = new Client((_, _) => Answer("not reached"));
        var executor = new MafAgentExecution<string>(Knowledge, unused, Text);
        Assert.IsTrue(await executor.ExecuteAsync(Grant(route, executor), before.Token) is ExecutionCancelled);
        Assert.AreEqual(0, unused.Count);
        foreach (bool throws in new[] { false, true })
        {
            using var during = new CancellationTokenSource();
            using var client = new Client((_, _) =>
            {
                during.Cancel();
                if (throws) throw new OperationCanceledException();
                return Answer("late");
            });
            var current = new MafAgentExecution<string>(Knowledge, client, Text);
            Assert.IsTrue(await current.ExecuteAsync(Grant(route, current), during.Token) is ExecutionCancelled);
            Assert.AreEqual(1, client.Count);
        }
    }

    [TestMethod]
    [Description("AC09: native function roundtrip carries the actual observed Trier result to the next simulated client call and final output.")]
    public async Task Weather_Roundtrip()
    {
        var fixture = new WeatherFixture();
        using var client = new Client((_, _) => Calls(Request()), (messages, _) =>
        {
            var result = messages.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Single(r => r.CallId == "call1");
            var value = JsonSerializer.SerializeToElement(result.Result).GetString();
            Assert.AreEqual("17 °C", value);
            return Answer("Trier: " + value);
        });
        var executor = fixture.Executor(client);
        Assert.AreEqual("Trier: 17 °C", Completed(await executor.ExecuteAsync(Grant(await Route(Weather), executor))));
        CollectionAssert.AreEqual(new[] { "Trier", "17 °C" }, fixture.Effects);
        Assert.AreEqual(2, client.Count);
        Assert.AreEqual(0, fixture.Violations.Count);
    }

    [TestMethod]
    [Description("AC10–12: fixture reference cases with missing location or knowledge intent complete without weather function effects.")]
    [DataRow("Wie ist das Wetter?", "Für welchen Ort?", true)]
    [DataRow("Was ist Wetter?", "Wetter beschreibt den atmosphärischen Zustand.", false)]
    [DataRow("Was ist Klima?", "Klima beschreibt langfristige Wetterstatistik.", false)]
    public async Task ToolFreeReferenceCases(string question, string answer, bool weather)
    {
        var fixture = new WeatherFixture();
        using var client = new Client((_, _) => Answer(answer));
        var executor = new MafAgentExecution<string>(weather ? Weather : Knowledge, client, Text);
        Assert.AreEqual(answer, Completed(await executor.ExecuteAsync(Grant(await Route(executor.Capability, question), executor))));
        Assert.AreEqual(0, fixture.Effects.Count);
        Assert.AreEqual(1, client.Count);
    }

    [TestMethod]
    [Description("AC13: denied, unknown, invalid, multiple or repeated function requests cannot produce unauthorized effects or completion.")]
    [DataRow("none", 0, 1)]
    [DataRow("unknown", 0, 1)]
    [DataRow("invalid", 0, 1)]
    [DataRow("multiple", 0, 1)]
    [DataRow("repeated", 2, 2)]
    public async Task ForbiddenOperations(string kind, int effects, int calls)
    {
        var fixture = new WeatherFixture();
        using var client = new Client((_, _) => kind switch
        {
            "unknown" => Calls(Request("other")),
            "invalid" => Calls(Request(city: "Berlin")),
            "multiple" => Calls(Request(), Request(id: "call2")),
            _ => Calls(Request())
        }, (_, _) => kind == "repeated" ? Calls(Request(id: "call2")) : Answer("plausible"), (_, _) => Answer("plausible"));
        var executor = kind == "none"
            ? new MafAgentExecution<string>(Weather, client, Text, observeViolation: fixture.Violations.Add)
            : fixture.Executor(client);
        Assert.IsTrue(await executor.ExecuteAsync(Grant(await Route(Weather), executor)) is ExecutionFailed);
        Assert.AreEqual(effects, fixture.Effects.Count);
        Assert.AreEqual(calls, client.Count);
        Assert.IsTrue(fixture.Violations.Count > 0);
    }

    [TestMethod]
    [Description("AC14: actual function effect survives later provider failure, function failure and cancellation; no extra model request after tool failure or cancellation.")]
    [DataRow("provider", false, 2)]
    [DataRow("tool", false, 1)]
    [DataRow("cancel", true, 1)]
    [DataRow("violation-cancel", true, 2)]
    public async Task EvidenceSurvives(string kind, bool cancelled, int calls)
    {
        using var cts = new CancellationTokenSource();
        var fixture = new WeatherFixture
        {
            AfterEffect = kind == "cancel" ? cts.Cancel : null,
            ThrowInFunction = kind == "tool"
        };
        using var client = new Client((_, _) => Calls(Request()), (_, _) =>
        {
            if (kind == "violation-cancel") { cts.Cancel(); return Calls(Request("other")); }
            throw new InvalidOperationException("provider");
        });
        var executor = fixture.Executor(client);
        var result = await executor.ExecuteAsync(Grant(await Route(Weather), executor), cts.Token);
        Assert.IsTrue(cancelled ? result is ExecutionCancelled : result is ExecutionFailed);
        CollectionAssert.AreEqual(new[] { "Trier", kind == "tool" ? "error" : "17 °C" }, fixture.Effects);
        Assert.AreEqual(calls, client.Count);
        if (kind is "tool" or "violation-cancel") Assert.IsTrue(fixture.Violations.Count > 0);
    }

    [TestMethod]
    [Description("AC10/13: missing-location route has no function grant; invented Trier request is blocked even with a valid-looking argument.")]
    public async Task MissingLocation_CannotInventPermission()
    {
        var fixture = new WeatherFixture();
        using var client = new Client((_, _) => Calls(Request()), (_, _) => Answer("plausible"));
        var executor = new MafAgentExecution<string>(Weather, client, Text, observeViolation: fixture.Violations.Add);
        Assert.IsTrue(await executor.ExecuteAsync(Grant(await Route(Weather, "Wie ist das Wetter?"), executor)) is ExecutionFailed);
        Assert.AreEqual(0, fixture.Effects.Count);
        Assert.AreEqual(1, client.Count);
        Assert.IsTrue(fixture.Violations.Count > 0);
    }

    [TestMethod]
    [Description("AC13: the concrete authorized model and function budgets are independent; exhaustion blocks before effect.")]
    [DataRow(1, 1)]
    [DataRow(2, 0)]
    public async Task ExplicitLimits_PreventEffect(int modelLimit, int functionLimit)
    {
        var fixture = new WeatherFixture();
        using var client = new Client((_, _) => Calls(Request()), (_, _) => Answer("plausible"));
        var executor = fixture.Executor(client, modelLimit, functionLimit);
        Assert.IsTrue(await executor.ExecuteAsync(Grant(await Route(Weather), executor)) is ExecutionFailed);
        Assert.AreEqual(0, fixture.Effects.Count);
        Assert.AreEqual(1, client.Count);
        Assert.IsTrue(fixture.Violations.Count > 0);
    }

    [TestMethod]
    [Description("AC08: cancellation during output projection wins; cancellation after accepted completion is not retroactive.")]
    public async Task ResultAcceptanceBoundary()
    {
        var route = await Route(Knowledge);
        using var during = new CancellationTokenSource();
        using var client = new Client((_, _) => Answer("answer"));
        var executor = new MafAgentExecution<string>(Knowledge, client, m => { during.Cancel(); return m.Text; });
        Assert.IsTrue(await executor.ExecuteAsync(Grant(route, executor), during.Token) is ExecutionCancelled);
        using var after = new CancellationTokenSource();
        using var other = new Client((_, _) => Answer("answer"));
        var completed = new MafAgentExecution<string>(Knowledge, other, Text);
        var result = await completed.ExecuteAsync(Grant(route, completed), after.Token);
        after.Cancel();
        Assert.AreEqual("answer", Completed(result));
    }

    [TestMethod]
    [Description("AC15: separate exhaustive unions, controlled grant/completion construction, framework-free core and grant-only port.")]
    public void ContractSurface()
    {
        foreach (var type in new[] { typeof(ExecutionGranted<string>), typeof(ExecutionCompleted<string>) })
        {
            Assert.IsTrue(type.IsSealed);
            Assert.AreEqual(0, type.GetConstructors().Length);
            Assert.IsTrue(type.GetProperties().All(p => !p.CanWrite));
        }
        var method = typeof(IAgentExecution<string>).GetMethod("ExecuteAsync")!;
        CollectionAssert.AreEqual(new[] { typeof(ExecutionGranted<string>), typeof(CancellationToken) },
            method.GetParameters().Select(p => p.ParameterType).ToArray());
        Assert.IsFalse(typeof(IAgentExecution<string>).Assembly.GetReferencedAssemblies()
            .Any(a => a.Name!.StartsWith("Microsoft.Agents") || a.Name.StartsWith("Microsoft.Extensions.AI")));
    }

    private sealed class CountingExecutor(OfferedCapability capability) : IAgentExecution<string>
    {
        public OfferedCapability Capability { get; } = capability;
        public int Count { get; private set; }
        public Task<ExecutionResult<string>> ExecuteAsync(ExecutionGranted<string> authorization, CancellationToken cancellationToken = default)
        { Count++; return Task.FromResult<ExecutionResult<string>>(new ExecutionFailed()); }
    }

    private sealed class WeatherFixture
    {
        public List<string> Effects { get; } = [];
        public List<string> Violations { get; } = [];
        public Action? AfterEffect { get; init; }
        public bool ThrowInFunction { get; init; }
        private string Read(string city)
        {
            Effects.Add(city);
            if (ThrowInFunction)
            {
                Effects.Add("error");
                throw new InvalidOperationException("synthetic tool failure");
            }
            Effects.Add("17 °C");
            AfterEffect?.Invoke();
            return "17 °C";
        }
        public MafAgentExecution<string> Executor(Client client, int modelLimit = 2, int functionLimit = 1) => new(Weather, client, Text,
            AIFunctionFactory.Create(Read, "weather"),
            a => a.Count == 1 && a.TryGetValue("city", out var city) &&
                (city is string s ? s : city is JsonElement { ValueKind: JsonValueKind.String } j ? j.GetString() : null) == "Trier",
            Violations.Add, modelLimit, functionLimit);
    }

    private sealed class Client(params Func<IReadOnlyList<ChatMessage>, CancellationToken, ChatResponse>[] scripts) : IChatClient
    {
        public int Count { get; private set; }
        public string? UserText { get; private set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var snapshot = messages.ToArray();
            UserText = snapshot.First(m => m.Role == ChatRole.User).Text;
            var index = Count++;
            Assert.IsTrue(index < scripts.Length, "unexpected retry");
            return Task.FromResult(scripts[index](snapshot, cancellationToken));
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new AssertFailedException("Unexpected streaming");
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
        public void Dispose() { }
    }
}
