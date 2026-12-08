using HaMi.Agentic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class AgentProcessingTests
{
    private sealed record DummyOutput(string Value, long UtcTicks);
    private sealed class Dummy(string id, string description, List<string> calls) : IAgentExecution<DummyOutput>
    {
        public OfferedCapability Capability { get; set; } = new(id, description, ExecutionPolicy.CapabilityBound);
        public ExecutionGranted<DummyOutput>? Grant { get; private set; }
        public CancellationToken Token { get; private set; }
        public int Count { get; private set; }
        public ExecutionResult<DummyOutput>? Returned { get; private set; }
        public Func<ExecutionResult<DummyOutput>>? Return { get; set; }
        public Task<ExecutionResult<DummyOutput>> ExecuteAsync(ExecutionGranted<DummyOutput> authorization, CancellationToken cancellationToken = default)
        {
            calls.Add("execute:" + id);
            Count++;
            Grant = authorization;
            Token = cancellationToken;
            Returned = Return is null ? ExecutionCompleted<DummyOutput>.Create(new(id.ToUpperInvariant() + "_DUMMY", DateTime.UtcNow.Ticks)) : Return();
            return Task.FromResult(Returned.Value);
        }
    }

    private sealed class Recognition(List<string> calls) : IIntentRecognition
    {
        public ValidatedInput? Input { get; private set; }
        public IntentRecognitionResult? Returned { get; private set; }
        public CancellationToken Token { get; private set; }
        public Func<ValidatedInput, IntentRecognitionResult> Return { get; set; } = input => IntentRecognized.Create(input, input.Text);
        public Task<IntentRecognitionResult> RecognizeAsync(ValidatedInput input, CancellationToken cancellationToken = default)
        {
            calls.Add("recognize");
            Input = input;
            Token = cancellationToken;
            Returned = Return(input);
            return Task.FromResult(Returned.Value);
        }
    }

    private sealed class Matcher(List<string> calls) : ICapabilityMatcher
    {
        public string? Goal { get; private set; }
        public IReadOnlyList<OfferedCapability>? Offer { get; private set; }
        public CancellationToken Token { get; private set; }
        public Func<CapabilityMatchResult> Return { get; set; } = () => new CapabilitiesMatched(["weather"]);
        public Task<CapabilityMatchResult> MatchAsync(string goal, IReadOnlyList<OfferedCapability> capabilities, CancellationToken cancellationToken = default)
        {
            calls.Add("route");
            Goal = goal;
            Offer = capabilities;
            Token = cancellationToken;
            return Task.FromResult(Return());
        }
    }

    private sealed class Fixture
    {
        public List<string> Calls { get; } = [];
        public Recognition Recognition { get; }
        public Matcher Matcher { get; }
        public Dummy Weather { get; }
        public Dummy Knowledge { get; }
        public RouteSelected? AuthorizedRoute { get; private set; }
        public IAgentExecution<DummyOutput>? AuthorizedExecutor { get; private set; }
        public Func<bool> Permit { get; set; } = () => true;
        public Fixture()
        {
            Recognition = new(Calls);
            Matcher = new(Calls);
            Weather = new("weather", "Current weather, including missing location", Calls);
            Knowledge = new("knowledge", "Explain concepts; no current weather or software creation", Calls);
        }
        public AgentProcessing<DummyOutput> Create(IReadOnlyList<IAgentExecution<DummyOutput>>? executors = null,
            IReadOnlyList<string>? preferences = null) =>
            new(Recognition, new AgentRouting(Matcher), executors ?? [Weather, Knowledge], (route, executor) =>
            {
                Calls.Add("authorize");
                AuthorizedRoute = route;
                AuthorizedExecutor = executor;
                return Permit();
            }, preferences ?? []);

        public void AssertCalls(params string[] expected) => CollectionAssert.AreEqual(expected, Calls.ToArray());
    }

    [TestMethod]
    [Description("PRE01/POST02/INV05: missing or blank input terminates before recognition, routing, authorization and execution.")]
    [DataRow(null, true)]
    [DataRow("", false)]
    [DataRow("  \t ", false)]
    public async Task InvalidInput_NoEffects(string? input, bool missing)
    {
        var f = new Fixture();
        var result = await f.Create().ProcessAsync(input);
        Assert.IsTrue(missing ? result is InputMissing : result is BlankInput);
        f.AssertCalls();
    }

    [TestMethod]
    [Description("PRE04/POST02/POST06/INV05: each non-continuing recognition result prevents all following calls.")]
    [DataRow("unclear")]
    [DataRow("failed")]
    [DataRow("cancelled")]
    public async Task RecognitionTerminal(string kind)
    {
        var f = new Fixture();
        f.Recognition.Return = _ => kind switch
        {
            "unclear" => new IntentUnclear(),
            "failed" => new IntentRecognitionFailed(),
            "cancelled" => new IntentRecognitionCancelled(),
            _ => throw new AssertFailedException("Invalid fixture")
        };
        var result = await f.Create().ProcessAsync("request");
        switch (kind)
        {
            case "unclear": Assert.IsTrue(result is IntentUnclear value && f.Recognition.Returned is IntentUnclear original && ReferenceEquals(value, original)); break;
            case "failed": Assert.IsTrue(result is IntentRecognitionFailed failure && f.Recognition.Returned is IntentRecognitionFailed originalFailure && ReferenceEquals(failure, originalFailure)); break;
            case "cancelled": Assert.IsTrue(result is ProcessingCancelled); break;
        }
        f.AssertCalls("recognize");
    }

    [TestMethod]
    [Description("POST03/POST06/INV01/INV05: terminal routing preserves intent and offered identities and prevents authorization.")]
    [DataRow("none")]
    [DataRow("multiple")]
    [DataRow("failed")]
    [DataRow("cancelled")]
    public async Task RoutingTerminal(string kind)
    {
        var f = new Fixture();
        f.Matcher.Return = () => kind switch
        {
            "none" => new CapabilitiesMatched([]),
            "multiple" => new CapabilitiesMatched(["weather", "knowledge"]),
            "failed" => new CapabilityMatchFailed(),
            "cancelled" => new CapabilityMatchCancelled(),
            _ => throw new AssertFailedException("Invalid fixture")
        };
        var result = await f.Create().ProcessAsync("request");
        if (kind == "none")
        {
            Assert.IsTrue(result is NoSuitableRoute);
            if (result is NoSuitableRoute none && f.Recognition.Returned is IntentRecognized intent) Assert.AreSame(intent, none.Intent);
        }
        if (kind == "multiple")
        {
            Assert.IsTrue(result is RouteSelectionRequired);
            if (result is RouteSelectionRequired selection && f.Recognition.Returned is IntentRecognized intent)
            {
                Assert.AreSame(intent, selection.Intent);
                Assert.AreSame(f.Knowledge.Capability, selection.Capabilities[0]);
                Assert.AreSame(f.Weather.Capability, selection.Capabilities[1]);
            }
        }
        if (kind == "failed") Assert.IsTrue(result is RoutingFailed);
        if (kind == "cancelled") Assert.IsTrue(result is ProcessingCancelled);
        f.AssertCalls("recognize", "route");
    }

    [TestMethod]
    [Description("PRE02/POST04/INV02/INV05: a denied or failed authorization never enters execution.")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AuthorizationTerminal(bool failure)
    {
        var f = new Fixture();
        f.Permit = () => failure ? throw new InvalidOperationException("fixture") : false;
        var result = await f.Create().ProcessAsync("request");
        Assert.IsTrue(failure ? result is ExecutionAuthorizationFailed : result is ExecutionDenied);
        f.AssertCalls("recognize", "route", "authorize");
        Assert.AreEqual(0, f.Weather.Count + f.Knowledge.Count);
    }

    [TestMethod]
    [Description("POST05/POST06/INV01/INV05: execution result identity is preserved or cancellation normalized; no retry.")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExecutionTerminal(bool cancelled)
    {
        var f = new Fixture();
        f.Weather.Return = () => cancelled ? new ExecutionCancelled() : new ExecutionFailed();
        var result = await f.Create().ProcessAsync("request");
        Assert.IsTrue(cancelled ? result is ProcessingCancelled :
            result is ExecutionFailed failed && f.Weather.Returned is ExecutionFailed original && ReferenceEquals(failed, original));
        f.AssertCalls("recognize", "route", "authorize", "execute:weather");
    }

    [TestMethod]
    [Description("PRE04/POST04/POST05/POST08/INV01/INV02: deterministic reference cases preserve validated text, intent, route, grant, output and exact executor identity.")]
    [DataRow("Wie ist das Wetter in Trier?", "weather")]
    [DataRow("Wie ist das Wetter?", "weather")]
    [DataRow("Was ist Wetter?", "knowledge")]
    [DataRow("Was ist Klima?", "knowledge")]
    [DataRow("Schreibe einen C#-Test.", "none")]
    public async Task DummyReferenceCases(string input, string id)
    {
        var f = new Fixture();
        f.Matcher.Return = () => new CapabilitiesMatched(id == "none" ? [] : [id]);
        using var cts = new CancellationTokenSource();
        var start = DateTime.UtcNow.Ticks;
        var result = await f.Create().ProcessAsync("  " + input + "  ", cts.Token);
        var end = DateTime.UtcNow.Ticks;
        Assert.AreEqual(input, f.Recognition.Input!.Text);
        Assert.AreEqual(cts.Token, f.Recognition.Token);
        Assert.AreEqual(cts.Token, f.Matcher.Token);
        Assert.AreSame(f.Weather.Capability, f.Matcher.Offer![0]);
        Assert.AreSame(f.Knowledge.Capability, f.Matcher.Offer[1]);
        if (id == "none")
        {
            Assert.IsTrue(result is NoSuitableRoute);
            f.AssertCalls("recognize", "route");
            return;
        }
        var agent = id == "weather" ? f.Weather : f.Knowledge;
        var other = id == "weather" ? f.Knowledge : f.Weather;
        Assert.IsTrue(result is ExecutionCompleted<DummyOutput>);
        if (result is ExecutionCompleted<DummyOutput> completed && agent.Returned is ExecutionCompleted<DummyOutput> original)
        {
            Assert.AreSame(original, completed);
            Assert.AreSame(original.Output, completed.Output);
            Assert.AreEqual(id.ToUpperInvariant() + "_DUMMY", completed.Output.Value);
            Assert.IsTrue(completed.Output.UtcTicks >= start && completed.Output.UtcTicks <= end);
        }
        Assert.AreSame(agent, f.AuthorizedExecutor);
        Assert.AreSame(f.AuthorizedRoute, agent.Grant!.Route);
        Assert.AreSame(agent, agent.Grant.Executor);
        Assert.AreSame(agent.Capability, agent.Grant.Route.Capability);
        Assert.AreSame(f.Recognition.Input, agent.Grant.Route.Intent.Input);
        if (f.Recognition.Returned is IntentRecognized recognized) Assert.AreSame(recognized, agent.Grant.Route.Intent);
        Assert.AreEqual(cts.Token, agent.Token);
        Assert.AreEqual(1, agent.Count);
        Assert.AreEqual(0, other.Count);
        f.AssertCalls("recognize", "route", "authorize", "execute:" + id);
    }

    [TestMethod]
    [Description("PRE03/POST03/INV02: empty offer is valid and needs no matcher, permission or execution.")]
    public async Task EmptyOffer()
    {
        var f = new Fixture();
        Assert.IsTrue(await f.Create([]).ProcessAsync("request") is NoSuitableRoute);
        f.AssertCalls("recognize");
    }

    [TestMethod]
    [Description("PRE03/POST04/INV02: only explicit preference resolves multiple suitable candidates.")]
    public async Task Preference()
    {
        var f = new Fixture();
        f.Matcher.Return = () => new CapabilitiesMatched(["weather", "knowledge"]);
        Assert.IsTrue(await f.Create(preferences: ["knowledge"]).ProcessAsync("request") is ExecutionCompleted<DummyOutput>);
        f.AssertCalls("recognize", "route", "authorize", "execute:knowledge");
    }

    [TestMethod]
    [Description("PRE02/PRE03/POST07/INV02: inconsistent composition is rejected before recognition or model effects.")]
    [DataRow("duplicate-id")]
    [DataRow("duplicate-instance")]
    [DataRow("null-executor")]
    [DataRow("null-capability")]
    [DataRow("blank-id")]
    [DataRow("blank-description")]
    [DataRow("invalid-policy")]
    [DataRow("duplicate-preference")]
    [DataRow("missing-permission")]
    [DataRow("missing-recognition")]
    [DataRow("missing-routing")]
    public async Task InvalidComposition(string kind)
    {
        var f = new Fixture();
        IReadOnlyList<IAgentExecution<DummyOutput>> executors = [f.Weather, f.Knowledge];
        IReadOnlyList<string> preferences = [];
        IIntentRecognition recognition = f.Recognition;
        AgentRouting routing = new(f.Matcher);
        Func<RouteSelected, IAgentExecution<DummyOutput>, bool> permits = (_, _) => { f.Calls.Add("authorize"); return true; };
        switch (kind)
        {
            case "duplicate-id": f.Knowledge.Capability = f.Knowledge.Capability with { Id = "weather" }; break;
            case "duplicate-instance": executors = [f.Weather, f.Weather]; break;
            case "null-executor": executors = [null!]; break;
            case "null-capability": f.Weather.Capability = null!; break;
            case "blank-id": f.Weather.Capability = f.Weather.Capability with { Id = " " }; break;
            case "blank-description": f.Weather.Capability = f.Weather.Capability with { Description = "" }; break;
            case "invalid-policy": f.Weather.Capability = f.Weather.Capability with { ExecutionPolicy = (ExecutionPolicy)999 }; break;
            case "duplicate-preference": preferences = ["weather", "weather"]; break;
            case "missing-permission": permits = null!; break;
            case "missing-recognition": recognition = null!; break;
            case "missing-routing": routing = null!; break;
        }
        var processing = new AgentProcessing<DummyOutput>(recognition, routing, executors, permits, preferences);
        Assert.IsTrue(await processing.ProcessAsync("request") is ProcessingCoordinationFailed);
        f.AssertCalls();
    }

    [TestMethod]
    [Description("POST06/INV05: cancellation at entry or a component boundary takes precedence over a not-yet-accepted outcome.")]
    [DataRow("entry")]
    [DataRow("recognize")]
    [DataRow("recognize-terminal")]
    [DataRow("route")]
    [DataRow("authorize")]
    [DataRow("authorize-denied")]
    [DataRow("execute")]
    public async Task CancellationBoundaries(string stage)
    {
        var f = new Fixture();
        using var cts = new CancellationTokenSource();
        switch (stage)
        {
            case "entry": cts.Cancel(); break;
            case "recognize": f.Recognition.Return = input => { cts.Cancel(); return IntentRecognized.Create(input, "goal"); }; break;
            case "recognize-terminal": f.Recognition.Return = _ => { cts.Cancel(); return new IntentUnclear(); }; break;
            case "route": f.Matcher.Return = () => { cts.Cancel(); return new CapabilitiesMatched(["weather"]); }; break;
            case "authorize": f.Permit = () => { cts.Cancel(); return true; }; break;
            case "authorize-denied": f.Permit = () => { cts.Cancel(); return false; }; break;
            case "execute": f.Weather.Return = () => { cts.Cancel(); return ExecutionCompleted<DummyOutput>.Create(new("late", 1)); }; break;
        }
        Assert.IsTrue(await f.Create().ProcessAsync("request", cts.Token) is ProcessingCancelled);
        string[] expected = stage switch
        {
            "entry" => [],
            "recognize" or "recognize-terminal" => ["recognize"],
            "route" => ["recognize", "route"],
            "authorize" or "authorize-denied" => ["recognize", "route", "authorize"],
            "execute" => ["recognize", "route", "authorize", "execute:weather"],
            _ => throw new AssertFailedException("Invalid fixture")
        };
        f.AssertCalls(expected);
    }

    [TestMethod]
    [Description("POST06: later cancellation does not retroactively alter an accepted result.")]
    public async Task CancellationAfterReturn()
    {
        var f = new Fixture();
        using var cts = new CancellationTokenSource();
        var result = await f.Create().ProcessAsync("request", cts.Token);
        cts.Cancel();
        Assert.IsTrue(result is ExecutionCompleted<DummyOutput>);
        f.AssertCalls("recognize", "route", "authorize", "execute:weather");
    }

    [TestMethod]
    [Description("POST07/INV01/INV05: unexpected dependency failure or wrong input identity is a coordination failure, without later calls.")]
    [DataRow("recognition-empty-union")]
    [DataRow("recognition-exception")]
    [DataRow("recognition-oce")]
    [DataRow("recognition-foreign-input")]
    [DataRow("execution-empty-union")]
    [DataRow("execution-exception")]
    [DataRow("execution-oce")]
    public async Task ContractViolations(string kind)
    {
        var f = new Fixture();
        switch (kind)
        {
            case "recognition-empty-union": f.Recognition.Return = _ => default; break;
            case "recognition-exception": f.Recognition.Return = _ => throw new InvalidOperationException("fixture"); break;
            case "recognition-oce": f.Recognition.Return = _ => throw new OperationCanceledException(); break;
            case "recognition-foreign-input":
                f.Recognition.Return = input => ValidatedInput.Create(new InputReceived(input.Text)) is ValidatedInput foreign
                    ? IntentRecognized.Create(foreign, "goal") : throw new AssertFailedException("Invalid fixture");
                break;
            case "execution-empty-union": f.Weather.Return = () => default; break;
            case "execution-exception": f.Weather.Return = () => throw new InvalidOperationException("fixture"); break;
            case "execution-oce": f.Weather.Return = () => throw new OperationCanceledException(); break;
        }
        Assert.IsTrue(await f.Create().ProcessAsync("request") is ProcessingCoordinationFailed);
        if (kind.StartsWith("recognition", StringComparison.Ordinal)) f.AssertCalls("recognize");
        else f.AssertCalls("recognize", "route", "authorize", "execute:weather");
    }

    [TestMethod]
    [Description("PRE03/POST07/INV02: capability changed after the offer was captured cannot authorize another instance.")]
    public async Task ChangedCapability()
    {
        var f = new Fixture();
        f.Matcher.Return = () =>
        {
            f.Weather.Capability = f.Weather.Capability with { };
            return new CapabilitiesMatched(["weather"]);
        };
        Assert.IsTrue(await f.Create().ProcessAsync("request") is ProcessingCoordinationFailed);
        f.AssertCalls("recognize", "route");
    }

    [TestMethod]
    [Description("POST04/POST07/INV02: changed capability during permission decision does not permit execution.")]
    public async Task ChangedCapabilityDuringAuthorization()
    {
        var f = new Fixture();
        f.Permit = () => { f.Weather.Capability = f.Weather.Capability with { }; return true; };
        Assert.IsTrue(await f.Create().ProcessAsync("request") is ProcessingCoordinationFailed);
        f.AssertCalls("recognize", "route", "authorize");
    }
}
