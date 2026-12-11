using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Text.Json;

return await AgenticApplicationHost.RunOfflineAsync(args);

/// <summary>Runs a single request through the trusted application host.</summary>
public static class AgenticApplicationHost
{
    /// <summary>Runs one request with an explicitly admitted client and caller token.</summary>
    /// <remarks>The caller retains ownership of its client and cancellation source.
    /// The host owns its linked source, lifecycle and successfully composed instances.
    /// A terminal processing result is not reinterpreted during normal shutdown.</remarks>
    public static Task<int> RunAsync(string[] args, IChatClient client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(client);
        return RunCoreAsync(args, client, cancellationToken);
    }

    internal static Task<int> RunOfflineAsync(string[] args) =>
        RunCoreAsync(args, null, CancellationToken.None);

    private static async Task<int> RunCoreAsync(string[] args, IChatClient? providedClient,
        CancellationToken callerToken)
    {
        try
        {
            IHost host;
            string directory;
            // Classify pre-host cancellation before any normal host shutdown can signal
            // ApplicationStopping. No caller-owned client or source is disposed here.
            try
            {
                callerToken.ThrowIfCancellationRequested();
                // Host configuration is trusted application configuration, never the user's intent.
                var builder = Host.CreateApplicationBuilder(args);
                var configuration = builder.Configuration;
                if (configuration["DefinitionsDirectory"] is not { } configuredDirectory ||
                    string.IsNullOrWhiteSpace(configuredDirectory))
                {
                    Console.Error.WriteLine("Configure DefinitionsDirectory (an existing directory, possibly empty).");
                    return 2;
                }
                directory = configuredDirectory;

                // Caller-selected and scripted clients are mutually exclusive.
                // No provider or credentials are selected by the host.
                if (providedClient is not null)
                {
                    if (configuration["OfflineResponses"] is not null)
                        return 2;
                    builder.Services.AddSingleton<IChatClient>(providedClient);
                }
                else if (configuration["OfflineResponses"] is { } responsesFile)
                {
                    var responses = JsonSerializer.Deserialize<ScriptedResponse[]>(
                        await File.ReadAllTextAsync(responsesFile, callerToken));
                    if (responses is null || responses.Any(r => r is null || r.Response is null))
                    {
                        Console.Error.WriteLine("Invalid offline response script.");
                        return 2;
                    }
                    builder.Services.AddSingleton<IChatClient>(_ => new OfflineChatClient(responses));
                }
                callerToken.ThrowIfCancellationRequested();
                builder.Services.AddSingleton<IIntentRecognition, MafIntentRecognition>();
                builder.Services.AddSingleton<ICapabilityMatcher, MafCapabilityMatcher>();
                builder.Services.AddSingleton<AgentRouting>();
                host = builder.Build();
            }
            catch (OperationCanceledException) when (callerToken.IsCancellationRequested)
            {
                return 130;
            }

            using (host)
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken,
                host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping))
            {
                var token = linked.Token;
                var startAttempted = false;
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (host.Services.GetService<IChatClient>() is not { } client)
                    {
                        Console.Error.WriteLine("No authorized IChatClient binding. Configure OfflineResponses for the offline example.");
                        return 2;
                    }
                    startAttempted = true;
                    await host.StartAsync(token);
                    return await RunRequestAsync(host, client, directory, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    // This classification precedes the normal shutdown signal.
                    return 130;
                }
                finally
                {
                    // The native host owns its shutdown budget. Never pass the
                    // already cancelled request token to shutdown.
                    if (startAttempted)
                        await host.StopAsync(CancellationToken.None);
                }
            }
        }
        catch (Exception error)
        {
            // Includes independent stop/dispose faults, even if a request token
            // is now cancelled. Normal shutdown is not evidence of request abort.
            Console.Error.WriteLine($"HOST_FAILED={error.GetType().Name}");
            return 2;
        }
    }

    private static async Task<int> RunRequestAsync(IHost host, IChatClient client, string directory, CancellationToken token)
    {
        var configuration = host.Services.GetRequiredService<IConfiguration>();
        var modules = configuration.GetSection("TrustedModulePaths").GetChildren().Select(x => x.Value ?? "").ToArray();
        var allowed = configuration.GetSection("AllowedCapabilities").GetChildren()
            .Select(x => x.Value ?? "").ToHashSet(StringComparer.Ordinal);
        var offline = client as OfflineChatClient;
        var before = offline?.Calls;
        var composition = await MafAgentComposition.ComposeAsync<string>(directory, modules, host.Services, client,
            message => string.IsNullOrWhiteSpace(message.Text) ? null : message.Text, token);
        Console.WriteLine("COMPOSITION=" + (composition switch
        {
            AgentCompositionCompleted<string> => "AgentCompositionCompleted",
            AgentCompositionFailed => "AgentCompositionFailed",
            AgentCompositionCancelled => "AgentCompositionCancelled",
            null => "InvalidResult"
        }));
        if (offline is not null)
            Console.WriteLine($"COMPOSITION_CALLS={offline.Calls - before}");
        if (composition.Value is not AgentCompositionCompleted<string> snapshot)
            return composition.Value is AgentCompositionCancelled ? 130 : 2;

        var executors = snapshot.Executors;
        try
        {
            Console.WriteLine("OFFER=" + string.Join(",", executors.Select(e => e.Capability.Id).Order(StringComparer.Ordinal)));
            if (!configuration.GetValue<bool>("ListOnly"))
            {
                var processing = new AgentProcessing<string>(host.Services.GetRequiredService<IIntentRecognition>(),
                    host.Services.GetRequiredService<AgentRouting>(), executors,
                    // Explicit allowlist and exact executor binding. Default: deny.
                    (route, executor) => allowed.Contains(route.Capability.Id) &&
                        executors.Any(e => ReferenceEquals(e, executor) && ReferenceEquals(e.Capability, route.Capability)), []);
                var result = await processing.ProcessAsync(configuration["Input"], token);
                var status = result switch
                {
                    InputMissing => "InputMissing", BlankInput => "BlankInput", IntentUnclear => "IntentUnclear",
                    IntentRecognitionFailed => "IntentRecognitionFailed", RouteSelectionRequired => "RouteSelectionRequired",
                    NoSuitableRoute => "NoSuitableRoute", RoutingFailed => "RoutingFailed", ExecutionDenied => "ExecutionDenied",
                    ExecutionAuthorizationFailed => "ExecutionAuthorizationFailed", ExecutionCompleted<string> => "ExecutionCompleted",
                    ExecutionFailed => "ExecutionFailed", ProcessingCancelled => "ProcessingCancelled",
                    ProcessingCoordinationFailed => "ProcessingCoordinationFailed", null => "InvalidResult"
                };
                Console.WriteLine("RESULT=" + status);
                if (result.Value is ExecutionCompleted<string> completed)
                    Console.WriteLine("OUTPUT=" + completed.Output);
                if (offline is not null)
                    Console.WriteLine($"MODEL_FIXTURE_CALLS={offline.Calls}");
                if (result.Value is ProcessingCancelled) return 130;
                if (result.Value is not (ExecutionCompleted<string> or NoSuitableRoute or ExecutionDenied or
                    RouteSelectionRequired or InputMissing or BlankInput or IntentUnclear)) return 1;
            }
            else if (offline is not null)
                Console.WriteLine($"MODEL_FIXTURE_CALLS={offline.Calls}");

            return offline is not null && (offline.HasPendingResponses || offline.UnexpectedRequest || before != 0) ? 1 : 0;
        }
        finally
        {
            // Composition cleans up failures; this host owns successfully composed instances.
            // Dispose all owned instances even if one fails. A cleanup fault is
            // technical evidence, never a new cancellation decision for this request.
            List<Exception> failures = [];
            foreach (var executor in executors.Reverse())
            {
                try
                {
                    if (executor is IAsyncDisposable asyncDisposable)
                        await asyncDisposable.DisposeAsync();
                    else if (executor is IDisposable disposable)
                        disposable.Dispose();
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine($"EXECUTOR_DISPOSAL_FAILED={error.GetType().Name}");
                    failures.Add(error);
                }
            }
            if (failures.Count != 0)
                throw new AggregateException("Executor cleanup failed.", failures);
        }
    }
}
