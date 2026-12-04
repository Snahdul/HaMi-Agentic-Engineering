using HaMi.Agentic.Agents;
using HaMi.Agentic.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OllamaSharp;

if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0]))
{
    Console.Error.WriteLine("Usage: HaMi.Agentic.Console <installed Ollama model> (Knowledge / Assistance text-only input on stdin)");
    return 2;
}

using var shutdown = new CancellationTokenSource(TimeSpan.FromMinutes(5));
ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; shutdown.Cancel(); };
Console.CancelKeyPress += cancel;
try
{
    using var http = new HttpClient(new HttpClientHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false
    })
    {
        BaseAddress = new Uri("http://127.0.0.1:11434"),
        Timeout = Timeout.InfiniteTimeSpan
    };
    using IChatClient client = new ChatClientBuilder(new OllamaApiClient(http, args[0]))
        .ConfigureOptions(options =>
        {
            options.Temperature = 0;
            if (args[0] == "granite4.2:8b")
                options.Reasoning = new() { Effort = ReasoningEffort.None };
        })
        .Use(async (messages, options, inner, cancellationToken) =>
        {
            var response = await inner.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
            if (response is not null)
            {
                var stage = options?.ResponseFormat is ChatResponseFormatJson ? "routing" : "execution";
                var shape = string.Join(";", response.Messages.Select(message =>
                    $"{message.Role}:{string.Join(",", message.Contents.Select(content => content.GetType().Name))}"));
                if (stage == "routing") Console.Error.WriteLine($"ROUTING_PROPOSAL {response.Text}");
                Console.Error.WriteLine($"MODEL_RESPONSE stage={stage} maxOutputTokens={options?.MaxOutputTokens} finishReason={response.FinishReason} outputTokens={response.Usage?.OutputTokenCount} messages={response.Messages.Count} shape={shape}");
            }
            return response!;
        }, null)
        .Build();

    var services = new ServiceCollection();
    services.AddSingleton<IChatClient>(client);
    services.AddSingleton<IntentRecognition>();
    services.AddSingleton<AgentRouting>();
    services.AddSingleton<AgenticApplication>();
    services.AddSingleton<AgentExecution>();
    services.AddSingleton<AgenticProcessing>();
    services.AddKnowledgeAgent();
    services.AddAssistanceAgent();
    using var provider = services.BuildServiceProvider();
    var knowledge = provider.GetRequiredKeyedService<AIAgent>(KnowledgeAgentRegistration.Key);

    var assistance = provider.GetRequiredKeyedService<AIAgent>(AssistanceAgentRegistration.Key);
    AIAgent[] authorized = [knowledge, assistance];

    // Only the two controlled text-only instances are authorized.
    var result = await provider.GetRequiredService<AgenticProcessing>().ProcessAsync(
        Console.In, 1000, authorized, authorized, shutdown.Token);
    return result switch
    {
        AgentExecutionCompleted completed => PrintAnswer(completed.Text),
        InvalidInput x => Report(x), ReadFailed x => Report(x), InputLimitExceeded x => Report(x),
        InputCancelled x => Report(x), MissingInput x => Report(x), BlankInput x => Report(x),
        NoAgentsConfigured x => Report(x), InvalidAgentCandidates x => Report(x),
        InvalidIntentPrompt x => Report(x), InvalidIntentResponse x => Report(x),
        IntentRecognitionFailed x => Report(x), IntentRecognitionCancelled x => Report(x),
        AgentExecutionNotAuthorized x => Report(x), InvalidAgentExecutionResponse x => Report(x),
        AgentExecutionFailed x => Report(x), AgentExecutionCancelled x => Report(x)
    };
}
finally
{
    Console.CancelKeyPress -= cancel;
}

static int PrintAnswer(string text)
{
    Console.WriteLine(text);
    return 0;
}

static int Report(object result)
{
    Console.Error.WriteLine(result.GetType().Name);
    return 1;
}
