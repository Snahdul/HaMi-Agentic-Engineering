using System.Reflection;
using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Microsoft.Extensions.AI;

var root = Path.GetFullPath(args[0]);
var module = Path.GetFullPath(args[1]);
Directory.CreateDirectory(root);
var empty = Path.Combine(root, "empty"); Directory.CreateDirectory(empty);
var yaml = Path.Combine(root, "yaml"); Directory.CreateDirectory(yaml);
File.WriteAllText(Path.Combine(yaml, "knowledge.yaml"),
    "kind: Prompt\nname: knowledge\ndescription: Synthetic concept.\ninstructions: Answer with NATIVE_INSTRUCTION.\n");
// Fixture control uses the already released native composition and processing.
// It establishes gate/ALC/DI correctness, not a substitute host acceptance.
{
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var counts = new int[5];
    AppContext.SetData("HaMi85.Counts", counts);
    AppContext.SetData("HaMi85.Entered", gate);
    AppContext.SetData("HaMi85.Release", release);
    AppContext.SetData("HaMi85.Stop", null);
    using var client = new Client("context", 0, false, gate, release);
    var builder = Host.CreateApplicationBuilder([]);
    builder.Configuration["CancellationFixtureMode"] = "host-stop";
    using var host = builder.Build();
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(
        host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
    await host.StartAsync();
    try
    {
        var offer = await MafAgentComposition.ComposeAsync<string>(empty, [module], host.Services, client,
            m => m.Text, linked.Token);
        if (offer.Value is not AgentCompositionCompleted<string> completed)
            throw new InvalidOperationException("Fixture module composition failed");
        try
        {
            var processing = new AgentProcessing<string>(new MafIntentRecognition(client),
                new AgentRouting(new MafCapabilityMatcher(client)), completed.Executors,
                (route, executor) => completed.Executors.Any(x => ReferenceEquals(x,executor) &&
                    ReferenceEquals(x.Capability,route.Capability)), []);
            var task = processing.ProcessAsync("Explain a concept.", linked.Token);
            if (await Task.WhenAny(gate.Task,task).WaitAsync(TimeSpan.FromSeconds(15)) != gate.Task)
                throw new InvalidOperationException("Fixture context gate not entered");
            ((Action)AppContext.GetData("HaMi85.Stop")!)();
            if ((await task.WaitAsync(TimeSpan.FromSeconds(15))).Value is not ProcessingCancelled)
                throw new InvalidOperationException("Native fixture cancellation not propagated");
        }
        finally
        {
            release.TrySetResult();
            foreach (var executor in completed.Executors)
                if (executor is IAsyncDisposable owned) await owned.DisposeAsync();
        }
    }
    finally { await host.StopAsync(); }
    if (!counts.SequenceEqual(new[]{1,1,1,0,1}) || client.Calls != 2 || client.Streams != 0 || client.Disposals != 0)
        throw new InvalidOperationException("Fixture gate or ownership invariant failed");
    Console.WriteLine("C-FIXTURE-NATIVE-HOSTSTOP=PASS");
}

var assembly = Assembly.Load("Generated");
var entry = assembly.GetType("AgenticApplicationHost")?.GetMethod("RunAsync",
    BindingFlags.Public | BindingFlags.Static, null,
    [typeof(string[]), typeof(IChatClient), typeof(CancellationToken)], null);
if (entry?.ReturnType != typeof(Task<int>))
{
    Console.WriteLine("C00_PUBLIC_CALLER_TOKEN=RED");
    return 3;
}
Console.WriteLine("C00_PUBLIC_CALLER_TOKEN=PASS");
var run = entry.CreateDelegate<Func<string[], IChatClient, CancellationToken, Task<int>>>();
var failures = 0;
async Task Check(string name, bool useModule, string mode, int pauseAt, bool preCancel,
    int expectedExit, int expectedCalls, int[] expectedCounts, string? expectedOutput, bool foreignModel = false)
{
    using var cts = new CancellationTokenSource();
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var counts = new int[5];
    AppContext.SetData("HaMi85.Counts", counts);
    AppContext.SetData("HaMi85.Entered", entered);
    AppContext.SetData("HaMi85.Release", release);
    AppContext.SetData("HaMi85.Stop", null);
    using var client = new Client(useModule ? "context" : "knowledge", pauseAt, foreignModel, entered, release);
    var command = new List<string> {
        "--DefinitionsDirectory", useModule ? empty : yaml,
        "--Input", "Explain a concept.", "--AllowedCapabilities:0", useModule ? "context" : "knowledge"
    };
    if (useModule) command.AddRange(["--TrustedModulePaths:0", module, "--CancellationFixtureMode", mode]);
    if (preCancel) cts.Cancel();
    var previousOut = Console.Out; var previousError = Console.Error;
    using var output = new StringWriter(); using var error = new StringWriter();
    Console.SetOut(output); Console.SetError(error);
    string? failure = null; int exit = -1;
    Task<int>? pending = null;
    try
    {
        pending = Task.Run(() => run(command.ToArray(), client, cts.Token));
        if (pauseAt > 0 || mode is "composition" or "acquisition" or "host-stop" or "late")
        {
            if (await Task.WhenAny(entered.Task, pending).WaitAsync(TimeSpan.FromSeconds(15)) != entered.Task)
                throw new InvalidOperationException("Expected boundary was not reached");
            if (mode == "host-stop") ((Action)AppContext.GetData("HaMi85.Stop")!)();
            else cts.Cancel();
            // The context/model fixtures must observe their passed token without release.
            // Only constructor and late cleanup are deliberately non-cancellable gates.
            if (mode is "composition" or "late") release.TrySetResult();
        }
        exit = await pending.WaitAsync(TimeSpan.FromSeconds(15));
        var lines = output.ToString().Replace("\r\n","\n").Split('\n');
        if (exit != expectedExit || client.Calls != expectedCalls || client.Streams != 0 ||
            client.Disposals != 0 || !counts.SequenceEqual(expectedCounts) ||
            (expectedOutput is null ? lines.Any(x => x.StartsWith("OUTPUT=", StringComparison.Ordinal))
                : !lines.Contains("OUTPUT=" + expectedOutput)) ||
            ((pauseAt > 0 || mode is "acquisition" or "host-stop") && !lines.Contains("RESULT=ProcessingCancelled")) ||
            (mode == "composition" && !lines.Contains("COMPOSITION=AgentCompositionCancelled")) ||
            (mode == "late" && !lines.Contains("RESULT=ExecutionCompleted")))
            throw new InvalidOperationException($"exit={exit}; calls={client.Calls}; streams={client.Streams}; disposals={client.Disposals}; counts={string.Join(",",counts)}");
    }
    catch (Exception ex) { failure = ex.ToString(); }
    finally
    {
        release.TrySetResult();
        if (pending is not null && !pending.IsCompleted) { cts.Cancel(); try { await pending.WaitAsync(TimeSpan.FromSeconds(15)); } catch { } }
        Console.SetOut(previousOut); Console.SetError(previousError);
    }
    File.WriteAllText(Path.Combine(root,name+".log"), output.ToString() + "\nSTDERR:\n" + error.ToString());
    if (failure is not null) { failures++; Console.WriteLine(name+"=FAIL "+failure); }
    else Console.WriteLine($"{name}=PASS exit={exit} calls={client.Calls} counts={string.Join(",",counts)}");
}
await Check("C01-pre-cancel",true,"regular",0,true,130,0,[0,0,0,0,0],null);
await Check("C02-normal",false,"regular",0,false,0,3,[0,0,0,0,0],"NATIVE_DUMMY");
await Check("C03-recognition",false,"regular",1,false,130,1,[0,0,0,0,0],null);
await Check("C04-routing",false,"regular",2,false,130,2,[0,0,0,0,0],null);
await Check("C05-native-execution",false,"regular",3,false,130,3,[0,0,0,0,0],null);
await Check("C06-composition",true,"composition",0,false,130,0,[1,0,0,0,1],null);
await Check("C07-acquisition",true,"acquisition",0,false,130,2,[1,1,1,0,1],null);
await Check("C08-host-stop",true,"host-stop",0,false,130,2,[1,1,1,0,1],null);
await Check("C09-late-cancel",true,"late",0,false,0,2,[1,1,0,0,1],"CONTEXT_FIXTURE");
await Check("C10-foreign-model-oce",false,"regular",0,false,1,3,[0,0,0,0,0],null,true);
await Check("C11-foreign-dispose-oce",true,"foreign-dispose",0,false,2,2,[1,1,0,0,1],"CONTEXT_FIXTURE");
Console.WriteLine($"FAILURES={failures}");
return failures == 0 ? 0 : 1;

sealed class Client(string capability, int pauseAt, bool foreignModel, TaskCompletionSource entered,
    TaskCompletionSource release) : IChatClient
{
    public int Calls, Streams, Disposals;
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var call = Interlocked.Increment(ref Calls);
        if (call == pauseAt) { entered.SetResult(); await release.Task.WaitAsync(cancellationToken); }
        if (foreignModel && call == 3) throw new OperationCanceledException("Unrelated model fault");
        var text = call switch
        {
            1 => JsonSerializer.Serialize(new { recognized = true, goal = "Explain a concept." }),
            2 => JsonSerializer.Serialize(new { suitableCandidates = new[] { capability } }),
            3 => "NATIVE_DUMMY",
            _ => throw new InvalidOperationException("Unexpected dispatch")
        };
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { FinishReason = ChatFinishReason.Stop };
    }
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default)
    { Interlocked.Increment(ref Streams); throw new InvalidOperationException("Unexpected streaming"); }
    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    public void Dispose() => Interlocked.Increment(ref Disposals);
}
