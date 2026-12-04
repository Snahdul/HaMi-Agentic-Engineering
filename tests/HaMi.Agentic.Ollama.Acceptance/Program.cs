using HaMi.Agentic.Acceptance;
using HaMi.Agentic.Ollama.Acceptance;
using Microsoft.Extensions.AI;
using OllamaSharp;
using System.Text.Json;

if (args is ["--verify-knowledge-composition"])
    return await KnowledgeCompositionVerification.RunAsync();

if (args is ["--verify-ollama-wire"])
    return await OllamaWireVerification.VerifyAsync();

var executeKnowledge = args.Length > 0 && args[0] == "--execute-knowledge";
if (executeKnowledge)
    args = args[1..];
var maximumCase = executeKnowledge ? 2 : 10;

if (args.Length is < 1 or > 3 ||
    args[0] is not ("llama3.2:latest" or "granite4.1:8b" or "granite4.2:8b" or "phi4:latest") ||
    (args.Length >= 2 && (!int.TryParse(args[1], out _) || int.Parse(args[1]) is < 1 or > 3600)) ||
    (args.Length == 3 && (!int.TryParse(args[2], out _) || (int.Parse(args[2]) < 1 || int.Parse(args[2]) > maximumCase))))
{
    Console.Error.WriteLine($"Usage: [--execute-knowledge] <installed-model> [timeout-seconds: 1..3600] [case: 1..{maximumCase}]");
    return 2;
}

var timeout = TimeSpan.FromSeconds(args.Length >= 2 ? int.Parse(args[1]) : 300);
using var shutdown = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};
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
            options.MaxOutputTokens ??= 256;
            if (args[0] == "granite4.2:8b")
            {
                options.Reasoning = new() { Effort = ReasoningEffort.None };
            }
        })
        .Use(async (messages, options, inner, cancellationToken) =>
        {
            Console.WriteLine("DIAGNOSTIC_REQUEST " + JsonSerializer.Serialize(new
            {
                messages = messages.Select(message => new { role = message.Role.ToString(), message.Text }),
                options?.Instructions,
                options?.Temperature,
                options?.MaxOutputTokens,
                reasoningEffort = options?.Reasoning?.Effort?.ToString(),
                schema = (options?.ResponseFormat as ChatResponseFormatJson)?.Schema
            }));
            var response = await inner.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
            Console.WriteLine("DIAGNOSTIC_RESPONSE " + JsonSerializer.Serialize(new
            {
                finishReason = response.FinishReason?.ToString(),
                inputTokens = response.Usage?.InputTokenCount,
                outputTokens = response.Usage?.OutputTokenCount,
                totalTokens = response.Usage?.TotalTokenCount,
                messages = response.Messages.Select(message => new
                {
                    role = message.Role.ToString(),
                    contents = message.Contents.Select(content => new
                    {
                        type = content.GetType().Name,
                        text = content is TextContent text ? text.Text : null
                    })
                })
            }));
            return response;
        }, null)
        .Build();
    Console.WriteLine($"Model={args[0]}; timeout={timeout.TotalSeconds}s per case; temperature=0; routingMaxOutputTokens=256; knowledgeMaxOutputTokens=512");
    int? caseNumber = args.Length == 3 ? int.Parse(args[2]) : null;
    return executeKnowledge
        ? await KnowledgeAcceptanceRunner.RunAsync(client, timeout, shutdown.Token, caseNumber)
        : await AcceptanceRunner.RunAsync(client, timeout, shutdown.Token, caseNumber);
}
finally
{
    Console.CancelKeyPress -= cancel;
}
